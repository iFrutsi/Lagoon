using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace NotchApp.Services;

/// <summary>
/// Windows' Mobile hotspot (share this PC's internet over Wi-Fi). The Control Center tile in PC mode.
/// Read when Control Center opens, no polling.
/// </summary>
public static class Hotspot
{
    static NetworkOperatorTetheringManager? Manager()
    {
        try
        {
            var profile = NetworkInformation.GetInternetConnectionProfile();
            return profile == null ? null : NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
        }
        catch { return null; } // no internet to share, or no Wi-Fi adapter that can host
    }

    /// <summary>On / off, or null when this PC can't host a hotspot right now.</summary>
    public static bool? On
    {
        get
        {
            try { return Manager() is { } m ? m.TetheringOperationalState == TetheringOperationalState.On : null; }
            catch { return null; }
        }
    }

    /// <summary>Turn it on or off; false if Windows refused (the reason is logged).</summary>
    public static async Task<bool> Set(bool on)
    {
        if (Manager() is not { } m) return false;
        try
        {
            var r = on ? await m.StartTetheringAsync() : await m.StopTetheringAsync();
            if (r.Status != TetheringOperationStatus.Success) Log.Write($"hotspot: {r.Status} {r.AdditionalErrorMessage}");
            return r.Status == TetheringOperationStatus.Success;
        }
        catch (Exception ex) { Log.Write("hotspot: " + ex.Message); return false; }
    }
}

/// <summary>Keep awake: the PC doesn't sleep and the screen stays on while it's on (until Lagoon quits).</summary>
public static class KeepAwake
{
    public static bool On { get; private set; }

    /// <summary>Call on the UI thread (the request lasts as long as the thread that made it).</summary>
    public static void Set(bool on)
    {
        const uint Continuous = 0x80000000, System = 0x1, Display = 0x2;
        SetThreadExecutionState(on ? Continuous | System | Display : Continuous);
        On = on;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
}
