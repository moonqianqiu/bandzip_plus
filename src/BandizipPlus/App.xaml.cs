using System.Windows;
using BandizipPlus.Services;

namespace BandizipPlus;

public partial class App : Application
{
    private SingleInstance? _singleInstance;
    private BandizipWatcher? _watcher;
    private MainWindow? _window;
    private bool _background;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _background = e.Args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));

        _singleInstance = new SingleInstance();
        if (!_singleInstance.TryAcquire())
        {
            Shutdown();
            return;
        }

        _singleInstance.ShowSettingsRequested += () => Dispatcher.BeginInvoke(ShowSettingsWindow);

        var settingsStore = new SettingsStore();
        ThemeManager.Apply(settingsStore.Load().ThemeMode);

        var coordinator = new UnlockCoordinator(settingsStore);
        _watcher = new BandizipWatcher(coordinator);
        _watcher.Start();

        Logger.Log($"BandizipPlus starting (background={_background})");
        Logger.Log(HelloVault.IsAvailable(out var helloReason)
            ? "Windows Hello available"
            : "Windows Hello unavailable: " + helloReason);
        var raw = PassmanFormat.ReadRegistryData();
        Logger.Log(string.IsNullOrEmpty(raw)
            ? "Bandizip passman data not found"
            : $"Bandizip passman data found (length={raw.Length})");

        if (!_background)
        {
            ShowSettingsWindow();
        }
    }

    public void ShowSettingsWindow()
    {
        if (_window == null)
        {
            _window = new MainWindow();
        }

        if (!_window.IsVisible)
        {
            _window.Show();
        }

        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
        _window.Focus();
    }

    public void ExitApplication()
    {
        if (_window != null)
        {
            _window.AllowClose = true;
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _watcher?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}