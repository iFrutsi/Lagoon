using System.Runtime.InteropServices;

namespace NotchApp.Services;

/// <summary>Settings > Device: what kind of PC this is. Decides which touch features load at all.</summary>
public enum DeviceMode
{
    /// <summary>Touchscreen found: 360; none: PC.</summary>
    Auto = 0,
    /// <summary>Mouse and keyboard only: no touch input stack, gestures, touch keyboard or tablet mode.</summary>
    Pc = 1,
    /// <summary>Touchscreen laptop that doesn't fold: touch gestures and the touch keyboard, no tablet mode.</summary>
    Touch = 2,
    /// <summary>2-in-1 that folds into tent/tablet: everything, including tablet mode.</summary>
    Convertible = 3,
}

/// <summary>
/// The device mode chosen at startup (a change takes effect when Lagoon restarts: the touch input
/// stack can only be left out before the first window is made). PC mode saves the most: WPF's
/// stylus/touch support (its own input thread and pen libraries) is never loaded.
/// </summary>
public static class Device
{
    static readonly bool TouchHardware = GetSystemMetrics(95 /*SM_MAXIMUMTOUCHES*/) > 0;

    public static DeviceMode Mode { get; private set; } = DeviceMode.Auto;

    /// <summary>Auto resolved to what it means on this PC.</summary>
    public static DeviceMode Effective => Mode != DeviceMode.Auto ? Mode : TouchHardware ? DeviceMode.Convertible : DeviceMode.Pc;

    /// <summary>Touch features on (gestures, touch keyboard), and there's a touchscreen to use them.</summary>
    public static bool TouchOn => Effective != DeviceMode.Pc && TouchHardware;

    /// <summary>Tablet / tent posture handling on.</summary>
    public static bool TabletOn => Effective == DeviceMode.Convertible && TouchHardware;

    /// <summary>Once, at startup, before any window exists.</summary>
    public static void Init(DeviceMode mode)
    {
        Mode = mode;
        // no touch: don't load WPF's stylus/touch support (it must be switched off before the first window)
        if (!TouchOn) AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", true);
        Log.Write($"device: {mode} -> {Effective} (touchscreen {TouchHardware})");
    }

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
}
