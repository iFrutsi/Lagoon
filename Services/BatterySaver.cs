using System.Runtime.InteropServices;

namespace NotchApp.Services;

/// <summary>
/// Windows battery saver (energy saver) on/off for the Control Center tile.
/// Windows turns it on by itself when the charge drops to a threshold ("Charge level", e.g. 30%).
/// Switching it on now = raising that threshold to 100%; switching it off = putting the original
/// threshold back (remembered in settings, so your automatic 20% keeps working). Reading the state
/// is one cheap kernel call; nothing runs in the background.
/// </summary>
public static class BatterySaver
{
    static readonly Guid Sub = new("de830923-a562-41af-a086-e3a2c6bad2da");      // SUB_ENERGYSAVER
    static readonly Guid Threshold = new("e69653ca-cf7f-4f05-aa73-cb833fa90ad4"); // ESBATTTHRESHOLD (%)

    /// <summary>null = this PC has no battery.
    /// On when Lagoon switched it on (it remembered your own level), or Windows reports it on. Newer
    /// Windows 11 ("energy saver") no longer reports it through the old flag, so Lagoon's own record
    /// is what makes the tile show On and switch it back off.</summary>
    public static bool? IsOn(AppSettings settings)
    {
        if (!GetSystemPowerStatus(out var s) || s.BatteryFlag == 128 /*no battery*/) return null;
        return Forced(settings) switch { "on" => true, "off" => false, _ => s.SystemStatusFlag == 1 };
    }

    /// <summary>What Lagoon forced: "on", "off" (below the automatic level), or null (Windows decides).
    /// Older builds only kept the remembered levels, which always meant "on".</summary>
    static string? Forced(AppSettings s) => s.SaverForced ?? (s.SaverThresholdRestoreTo != null ? "on" : null);

    public static bool PluggedIn => GetSystemPowerStatus(out var s) && s.ACLineStatus == 1;

    /// <summary>
    /// On: the automatic level goes to 100%, so Windows switches saver on now.
    /// Off: the automatic level goes back to yours - unless the battery is already below it (Windows
    /// turned saver on by itself, and would keep it on). Then the automatic level is set to "never" until
    /// you plug in (or quit Lagoon), when your own level is put back.
    /// </summary>
    public static void Set(bool on, AppSettings settings)
    {
        try
        {
            if (!ActiveScheme(out var scheme)) return;
            var sub = Sub; var set = Threshold;
            if (settings.SaverThresholdRestoreTo == null) // remember the user's own levels once
            {
                PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out uint dc);
                PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out uint ac);
                settings.SaverThresholdRestoreTo = (int)dc;
                settings.SaverThresholdRestoreToAC = (int)ac;
            }
            int ownDc = settings.SaverThresholdRestoreTo ?? 20, ownAc = settings.SaverThresholdRestoreToAC ?? 0;
            GetSystemPowerStatus(out var st);
            if (on)
            {
                PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, 100);
                PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, 100);
                settings.SaverForced = "on";
            }
            else if (st.ACLineStatus != 1 && st.BatteryLifePercent <= ownDc)
            {
                // below your automatic level: Windows would switch it straight back on
                PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, 0 /*never*/);
                PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, (uint)ownAc);
                settings.SaverForced = "off";
            }
            else
            {
                PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, (uint)ownDc);
                PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, (uint)ownAc);
                settings.SaverThresholdRestoreTo = settings.SaverThresholdRestoreToAC = null;
                settings.SaverForced = null;
            }
            settings.Save();
            PowerSetActiveScheme(IntPtr.Zero, ref scheme); // apply now
            Log.Write($"battery saver: {(on ? "on" : "off")} -> forced={settings.SaverForced ?? "none"} (battery {st.BatteryLifePercent}%, your level {ownDc}%)");
        }
        catch (Exception ex) { Log.Write("battery saver: " + ex.Message); }
    }

    /// <summary>Plugged in, or Lagoon quitting: a saver Lagoon forced off goes back to your own
    /// automatic level (forced on stays on: that's your choice until you switch it off).</summary>
    public static void ReleaseForcedOff(AppSettings settings)
    {
        if (Forced(settings) != "off") return;
        try
        {
            if (!ActiveScheme(out var scheme)) return;
            var sub = Sub; var set = Threshold;
            PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, (uint)(settings.SaverThresholdRestoreTo ?? 20));
            PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, (uint)(settings.SaverThresholdRestoreToAC ?? 0));
            PowerSetActiveScheme(IntPtr.Zero, ref scheme);
            settings.SaverThresholdRestoreTo = settings.SaverThresholdRestoreToAC = null;
            settings.SaverForced = null;
            settings.Save();
            Log.Write("battery saver: your automatic level is back");
        }
        catch { }
    }

    static bool ActiveScheme(out Guid scheme)
    {
        scheme = default;
        if (PowerGetActiveScheme(IntPtr.Zero, out var p) != 0) return false;
        scheme = Marshal.PtrToStructure<Guid>(p);
        LocalFree(p);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr h);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
}
