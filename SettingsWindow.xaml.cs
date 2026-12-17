using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using NotchApp.Services;

namespace NotchApp;

/// <summary>Created only while open, then thrown away, so it costs nothing the rest of the time.</summary>
public partial class SettingsWindow : Window
{
    readonly AppSettings _settings;
    readonly Action _applyDock, _applyNotes;
    bool _loading = true;

    public SettingsWindow(AppSettings settings, Action applyDock, Action applyNotes)
    {
        _settings = settings;
        _applyDock = applyDock;
        _applyNotes = applyNotes;
        InitializeComponent();
        NotesSwitch.IsChecked = settings.NotchNotifications;
        DndSwitch.IsChecked = settings.DoNotDisturb;
        DndSwitch.IsEnabled = settings.NotchNotifications;
        DockSwitch.IsChecked = settings.DockEnabled;
        HideTaskbarSwitch.IsChecked = settings.HideTaskbar;
        HideTaskbarSwitch.IsEnabled = settings.DockEnabled;
        (settings.DockSearch switch { DockSearch.Icon => SearchIcon, DockSearch.Bar => SearchBar, _ => SearchOff }).IsChecked = true;
        SearchPicker.IsEnabled = settings.DockEnabled;
        (settings.Device switch { DeviceMode.Pc => DevicePc, DeviceMode.Touch => DeviceTouch, DeviceMode.Convertible => Device360, _ => DeviceAuto })
            .IsChecked = true;
        ShowDeviceHint();

        (settings.Theme == Theme.Glass ? ThemeGlass : ThemeBlack).IsChecked = true;
        StartupSwitch.IsChecked = AppSettings.StartWithWindows;
        WeatherCityBox.Text = settings.WeatherCity;
        foreach (var (city, _) in AppSettings.WorldCities) WorldCityBox.Items.Add(city);
        WorldCityBox.SelectedItem = settings.WorldCity;
        ClaudeSwitch.IsChecked = ClaudeAgents.IsConnected;
        _loading = false;

        // Dark title bar to match.
        SourceInitialized += (_, _) =>
        {
            int on = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
        };
    }

    void Theme_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        var theme = sender == ThemeGlass ? Theme.Glass : Theme.Black;
        _settings.Theme = theme;
        _settings.Save();
        ThemeManager.Apply(theme); // live: the notch changes immediately
    }

    void Startup_Click(object sender, RoutedEventArgs e) => AppSettings.StartWithWindows = StartupSwitch.IsChecked == true;

    void Dock_Click(object sender, RoutedEventArgs e)
    {
        _settings.DockEnabled = DockSwitch.IsChecked == true;
        _settings.HideTaskbar = HideTaskbarSwitch.IsChecked == true;
        HideTaskbarSwitch.IsEnabled = _settings.DockEnabled;
        SearchPicker.IsEnabled = _settings.DockEnabled;
        _settings.Save();
        _applyDock();
    }

    void Device_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.Device = sender == DevicePc ? DeviceMode.Pc : sender == DeviceTouch ? DeviceMode.Touch
            : sender == Device360 ? DeviceMode.Convertible : DeviceMode.Auto;
        _settings.Save();
        ShowDeviceHint();
    }

    void ShowDeviceHint()
    {
        DeviceHint.Text = _settings.Device switch
        {
            DeviceMode.Pc => "Mouse and keyboard. Touch support isn't loaded at all, the lightest option",
            DeviceMode.Touch => "Touchscreen laptop: touch and the touch keyboard, no tablet mode",
            DeviceMode.Convertible => "2-in-1 that folds: touch, the touch keyboard and tablet mode",
            _ => "Lagoon decides: no touchscreen means PC, a touchscreen means 360",
        };
        // what's running now vs. what's picked: a change needs a restart
        DeviceRestart.Visibility = _settings.Device != Device.Mode ? Visibility.Visible : Visibility.Collapsed;
    }

    void Restart_Click(object sender, RoutedEventArgs e) => App.Restart();

    void Search_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.DockSearch = sender == SearchIcon ? DockSearch.Icon : sender == SearchBar ? DockSearch.Bar : DockSearch.Off;
        _settings.Save();
        _applyDock();
    }

    void Notes_Click(object sender, RoutedEventArgs e)
    {
        _settings.NotchNotifications = NotesSwitch.IsChecked == true;
        _settings.DoNotDisturb = DndSwitch.IsChecked == true;
        DndSwitch.IsEnabled = _settings.NotchNotifications;
        _settings.Save();
        _applyNotes();
    }

    void WeatherCity_LostFocus(object sender, RoutedEventArgs e)
    {
        _settings.WeatherCity = WeatherCityBox.Text.Trim();
        _settings.Save();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        WeatherCity_LostFocus(this, new RoutedEventArgs()); // keep what was typed even without leaving the box
        base.OnClosing(e);
    }

    void WorldCity_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading || WorldCityBox.SelectedItem is not string city) return;
        var match = AppSettings.WorldCities.First(c => c.City == city);
        _settings.WorldCity = match.City;
        _settings.WorldZone = match.Zone;
        _settings.Save();
    }

    void Claude_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ClaudeSwitch.IsChecked == true) ClaudeAgents.Connect();
            else ClaudeAgents.Disconnect();
            ClaudeHint.Text = ClaudeSwitch.IsChecked == true
                ? "Connected. New Claude Code sessions show up in the notch (restart open ones to pick it up)."
                : "Disconnected. The notch's hooks were removed from your Claude Code settings.";
        }
        catch (Exception ex)
        {
            ClaudeSwitch.IsChecked = ClaudeAgents.IsConnected;
            ClaudeHint.Text = "Couldn't update Claude Code settings: " + ex.Message;
        }
    }

    void Quit_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
