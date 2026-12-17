using Windows.Devices.Radios;

namespace NotchApp.Services;

/// <summary>Wi-Fi and Bluetooth radio switches.</summary>
public sealed class RadioService
{
    Radio? _wifi, _bluetooth;
    bool _asked;
    DateTime _lastLook;

    /// <summary>Both radios found. If one is missing it may just not have been ready yet (Lagoon
    /// started while the PC was waking and the Bluetooth adapter was still restarting), so the next
    /// Control Center opening looks again.</summary>
    public bool Complete => _wifi != null && _bluetooth != null;

    public async Task InitAsync()
    {
        // a PC that really has no Bluetooth/Wi-Fi: don't re-list the radios on every quick re-open
        if (DateTime.UtcNow - _lastLook < TimeSpan.FromSeconds(3)) return;
        _lastLook = DateTime.UtcNow;
        try
        {
            if (!_asked) { await Radio.RequestAccessAsync(); _asked = true; }
            Radio? wifi = null, bt = null;
            foreach (var r in await Radio.GetRadiosAsync())
            {
                if (r.Kind == RadioKind.WiFi) wifi ??= r;
                else if (r.Kind == RadioKind.Bluetooth) bt ??= r;
            }
            // fresh objects: an adapter that restarted (after sleep) shows up as a new radio
            _wifi = wifi ?? _wifi;
            _bluetooth = bt ?? _bluetooth;
            Log.Write($"radios: Wi-Fi {(wifi != null ? "found" : "missing")}, Bluetooth {(bt != null ? "found" : "missing")}");
        }
        catch (Exception ex) { Log.Write("radios: " + ex.Message); }
    }

    public bool? WifiOn => _wifi == null ? null : _wifi.State == RadioState.On;
    public bool? BluetoothOn => _bluetooth == null ? null : _bluetooth.State == RadioState.On;

    public async Task SetAsync(RadioKind kind, bool on)
    {
        var radio = kind == RadioKind.WiFi ? _wifi : _bluetooth;
        if (radio == null) return;
        try { await radio.SetStateAsync(on ? RadioState.On : RadioState.Off); }
        catch { }
    }
}
