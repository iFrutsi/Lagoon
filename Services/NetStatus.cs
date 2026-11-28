using System.Runtime.InteropServices;
using Windows.Networking.Connectivity;

namespace NotchApp.Services;

public enum NetKind { None, Wifi, WifiNoInternet, Ethernet, EthernetNoInternet }

/// <summary>
/// What the dock's network icon shows: Wi-Fi bars (0-4), Ethernet, or no internet.
/// Event-driven, nothing polls: Windows' Wi-Fi service tells us when the signal quality changes or
/// we connect / disconnect (WlanRegisterNotification), and NetworkStatusChanged covers internet
/// coming and going. Each event just re-reads the state once (after a short settle).
/// </summary>
public sealed class NetStatus : IDisposable
{
    public NetKind Kind { get; private set; } = NetKind.None;
    public int Bars { get; private set; } // 1-4 when on Wi-Fi
    public string? Name { get; private set; }
    public event Action? Changed;

    IntPtr _wlan;
    WlanCallback? _callback; // kept alive while registered
    readonly Timer _settle;
    bool _disposed;

    public NetStatus()
    {
        _settle = new Timer(_ => Read());
        try
        {
            if (WlanOpenHandle(2, IntPtr.Zero, out _, out _wlan) == 0)
            {
                _callback = (_, _) => Poke();
                if (WlanRegisterNotification(_wlan, 0x08 /*ACM*/ | 0x10 /*MSM*/, false, _callback, IntPtr.Zero, IntPtr.Zero, out _) != 0)
                    _callback = null;
            }
            else _wlan = IntPtr.Zero; // no Wi-Fi adapter / service off: Ethernet + internet events still work
        }
        catch { _wlan = IntPtr.Zero; }
        NetworkInformation.NetworkStatusChanged += OnStatusChanged;
        Poke();
    }

    void OnStatusChanged(object? sender) => Poke();

    /// <summary>Events come in bursts (connecting fires several): read once they settle, and once
    /// more a few seconds later (Windows finishes connecting / checking the internet after the burst).</summary>
    void Poke()
    {
        if (_disposed) return;
        _again = true;
        _settle.Change(600, Timeout.Infinite);
    }

    /// <summary>Read again now (the dock came up): catches anything an event missed.</summary>
    public void Refresh() { if (!_disposed) _settle.Change(50, Timeout.Infinite); }

    bool _again, _shown;
    readonly object _readLock = new();

    void Read()
    {
        if (_disposed) return;
        bool changed;
        lock (_readLock)
        {
            var (kind, bars, name) = Compute(_wlan);
            changed = !_shown || kind != Kind || bars != Bars || name != Name; // the first read always shows
            Log.Write($"net: {kind} bars={bars}{(changed ? " (changed)" : "")}");
            Kind = kind; Bars = bars; Name = name;
            _shown = true;
        }
        if (changed) Changed?.Invoke();
        if (_again) { _again = false; _settle.Change(3000, Timeout.Infinite); }
    }

    static (NetKind, int, string?) Compute(IntPtr wlan)
    {
        try
        {
            var p = NetworkInformation.GetInternetConnectionProfile();
            bool internet = p?.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
            // connected but no internet: the internet profile may be missing, so look at every profile
            if (p == null || !internet)
                p = NetworkInformation.GetConnectionProfiles()
                        .Where(c => c.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None)
                        .OrderByDescending(c => c.IsWlanConnectionProfile)
                        .FirstOrDefault() ?? p;
            if (p == null || p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.None) return (NetKind.None, 0, null);
            internet = p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
            if (p.IsWlanConnectionProfile)
            {
                // the signal straight from the Wi-Fi adapter (Windows' own bar count can lag behind);
                // that one is only the fallback
                int bars;
                if (SignalQuality(wlan) is int q) bars = q >= 75 ? 4 : q >= 50 ? 3 : q >= 25 ? 2 : 1;
                else { int raw = p.GetSignalBars() ?? 4; bars = raw >= 4 ? 4 : Math.Max(1, raw); }
                var ssid = p.WlanConnectionProfileDetails?.GetConnectedSsid();
                return (internet ? NetKind.Wifi : NetKind.WifiNoInternet, bars, string.IsNullOrWhiteSpace(ssid) ? p.ProfileName : ssid);
            }
            return (internet ? NetKind.Ethernet : NetKind.EthernetNoInternet, 0, p.ProfileName);
        }
        catch { return (NetKind.None, 0, null); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NetworkInformation.NetworkStatusChanged -= OnStatusChanged;
        if (_wlan != IntPtr.Zero)
        {
            try { WlanRegisterNotification(_wlan, 0, false, null, IntPtr.Zero, IntPtr.Zero, out _); } catch { }
            try { WlanCloseHandle(_wlan, IntPtr.Zero); } catch { }
            _wlan = IntPtr.Zero;
        }
        _settle.Dispose();
    }

    /// <summary>Signal quality 0-100 of the connected Wi-Fi adapter, or null.</summary>
    static int? SignalQuality(IntPtr wlan)
    {
        if (wlan == IntPtr.Zero) return null;
        IntPtr list = IntPtr.Zero;
        try
        {
            if (WlanEnumInterfaces(wlan, IntPtr.Zero, out list) != 0) return null;
            // WLAN_INTERFACE_INFO_LIST: count, index, then items of GUID(16) + name WCHAR[256] + state(4)
            int count = Marshal.ReadInt32(list);
            for (int i = 0; i < count; i++)
            {
                var item = list + 8 + i * 532;
                if (Marshal.ReadInt32(item, 16 + 512) != 1 /*wlan_interface_state_connected*/) continue;
                var guid = Marshal.PtrToStructure<Guid>(item);
                if (WlanQueryInterface(wlan, ref guid, 7 /*current_connection*/, IntPtr.Zero, out _, out var data, out _) != 0) continue;
                try
                {
                    // WLAN_CONNECTION_ATTRIBUTES: state, mode, profile WCHAR[256], then the association
                    // attributes: SSID(36), BSS type(4), BSSID(6)+pad(2), PHY type(4), PHY index(4), quality
                    return Math.Clamp(Marshal.ReadInt32(data, 576), 0, 100);
                }
                finally { WlanFreeMemory(data); }
            }
        }
        catch { }
        finally { if (list != IntPtr.Zero) WlanFreeMemory(list); }
        return null;
    }

    [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr handle, ref Guid iface, int opcode, IntPtr reserved,
        out int dataSize, out IntPtr data, out int valueType);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);

    delegate void WlanCallback(IntPtr data, IntPtr context);
    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiated, out IntPtr handle);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);
    [DllImport("wlanapi.dll")] static extern int WlanRegisterNotification(IntPtr handle, uint source, bool ignoreDuplicate,
        WlanCallback? callback, IntPtr context, IntPtr reserved, out uint previous);
}
