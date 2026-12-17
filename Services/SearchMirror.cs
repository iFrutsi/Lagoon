using System.Windows.Automation;

namespace NotchApp.Services;

/// <summary>
/// While Windows Search is open, reports what's typed in its box, so the dock's search bar can show it
/// (Search is Windows' own panel; the dock's bar only opens it). Only used with the search-bar style.
/// Event-driven through UI Automation: Windows tells us when the box's text changes. The only waiting
/// is finding the box as the panel opens (up to ~1 s). Everything runs off the UI thread, since UI
/// Automation calls wait on the Search process.
/// </summary>
public static class SearchMirror
{
    static readonly object _lock = new();
    static AutomationElement? _box;
    static AutomationPropertyChangedEventHandler? _onValue;
    static AutomationEventHandler? _onText;
    static int _gen; // each Start/Stop bumps it: a slow search for the box that's no longer wanted gives up

    /// <summary>Search opened in this window: follow its box. <paramref name="changed"/> runs on a worker thread.</summary>
    public static void Start(IntPtr searchWindow, Action<string> changed)
    {
        int gen = Interlocked.Increment(ref _gen);
        Task.Run(async () =>
        {
            Detach();
            AutomationElement? box = null;
            // the panel builds its box as it animates in: look a few times
            for (int i = 0; i < 10 && box == null && gen == Volatile.Read(ref _gen); i++)
            {
                try
                {
                    box = AutomationElement.FromHandle(searchWindow).FindFirst(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                }
                catch { }
                if (box == null) await Task.Delay(100);
            }
            if (box == null || gen != Volatile.Read(ref _gen)) { if (box == null) Log.Write("search mirror: no text box found"); return; }

            void Report()
            {
                if (gen != Volatile.Read(ref _gen)) return;
                try { changed(box.TryGetCurrentPattern(ValuePattern.Pattern, out var p) ? ((ValuePattern)p).Current.Value ?? "" : ""); }
                catch { }
            }
            lock (_lock)
            {
                if (gen != Volatile.Read(ref _gen)) return;
                _box = box;
                _onValue = (_, _) => Report();
                _onText = (_, _) => Report();
                try { Automation.AddAutomationPropertyChangedEventHandler(box, TreeScope.Element, _onValue, ValuePattern.ValueProperty); } catch { }
                try { Automation.AddAutomationEventHandler(TextPattern.TextChangedEvent, box, TreeScope.Element, _onText); } catch { }
            }
            Report(); // what's there already (Start hands its typing over to Search)
        });
    }

    /// <summary>Search closed: stop following it.</summary>
    public static void Stop()
    {
        Interlocked.Increment(ref _gen);
        Task.Run(Detach);
    }

    static void Detach()
    {
        AutomationElement? box; AutomationPropertyChangedEventHandler? onValue; AutomationEventHandler? onText;
        lock (_lock)
        {
            box = _box; onValue = _onValue; onText = _onText;
            _box = null; _onValue = null; _onText = null;
        }
        if (box == null) return;
        try { if (onValue != null) Automation.RemoveAutomationPropertyChangedEventHandler(box, onValue); } catch { }
        try { if (onText != null) Automation.RemoveAutomationEventHandler(TextPattern.TextChangedEvent, box, onText); } catch { }
    }
}
