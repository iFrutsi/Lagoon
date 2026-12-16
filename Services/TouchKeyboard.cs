using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace NotchApp.Services;

/// <summary>
/// Tells a window when Windows' touch keyboard slides up or down, and where its top edge is.
/// Windows calls us (IFrameworkInputPane): nothing is polled, and a card only sets this up once you
/// start typing in it, and drops it when it closes.
/// </summary>
sealed class TouchKeyboard : IDisposable
{
    readonly IFrameworkInputPane? _pane;
    readonly int _cookie;
    readonly Handler? _handler; // held so the callback object lives as long as the subscription

    /// <summary>Top edge of the keyboard in screen pixels when it shows, null when it hides.
    /// Raised on the window's own thread.</summary>
    public event Action<int?>? Changed;

    public TouchKeyboard(IntPtr hwnd, Dispatcher ui)
    {
        try
        {
            _pane = (IFrameworkInputPane)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("D5120AA3-46BA-44C5-822D-CA8092C1FC72"))!)!;
            _handler = new Handler(top => ui.BeginInvoke(() => Changed?.Invoke(top)));
            int hr = _pane.AdviseWithHWND(hwnd, _handler, out _cookie);
            if (hr != 0)
            {
                Log.Write($"touch keyboard: can't listen (0x{hr:X})");
                Marshal.ReleaseComObject(_pane);
                _pane = null;
            }
        }
        catch (Exception ex)
        {
            Log.Write("touch keyboard: " + ex.Message);
            _pane = null;
        }
    }

    public void Dispose()
    {
        if (_pane == null) return;
        try { _pane.Unadvise(_cookie); Marshal.ReleaseComObject(_pane); } catch { }
    }

    [ComVisible(true)]
    sealed class Handler(Action<int?> changed) : IFrameworkInputPaneHandler
    {
        public int Showing(ref RECT r, bool ensureInView) { changed(r.bottom > r.top ? r.top : null); return 0; }
        public int Hiding(bool ensureInView) { changed(null); return 0; }
    }

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int left, top, right, bottom; }

    [ComImport, Guid("5752238B-24F0-495A-82F1-2FD593056796"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFrameworkInputPane
    {
        [PreserveSig] int Advise([MarshalAs(UnmanagedType.IUnknown)] object window, IFrameworkInputPaneHandler handler, out int cookie);
        [PreserveSig] int AdviseWithHWND(IntPtr hwnd, IFrameworkInputPaneHandler handler, out int cookie);
        [PreserveSig] int Unadvise(int cookie);
        [PreserveSig] int Location(out RECT r);
    }

    [ComImport, Guid("226C537B-1E76-4D9E-A760-33DB29922F18"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFrameworkInputPaneHandler
    {
        [PreserveSig] int Showing(ref RECT r, [MarshalAs(UnmanagedType.Bool)] bool ensureInView);
        [PreserveSig] int Hiding([MarshalAs(UnmanagedType.Bool)] bool ensureInView);
    }
}
