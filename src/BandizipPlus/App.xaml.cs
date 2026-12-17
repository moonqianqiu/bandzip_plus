using System.Windows;
using BandizipPlus.Services;

namespace BandizipPlus;

public partial class App : Application
{
    private SingleInstance? _singleInstance;
    private UnlockCoordinator? _coordinator;
    private MasterPasswordCache? _cache;
    private BandizipWatcher? _watcher;
    private MainWindow? _window;
    private bool _background;
    private bool _watcherRunning;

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
        var settings = settingsStore.Load();
        ThemeManager.Apply(settings.ThemeMode);
        Logger.SetMaxSizeKB(settings.LogMaxKB);
        Logger.SetMinLevel(Logger.ParseLevel(settings.LogLevel));

        _cache = new MasterPasswordCache();
        _coordinator = new UnlockCoordinator(settingsStore, _cache);
        _watcher = new BandizipWatcher(_coordinator);
        _watcherRunning = _watcher.Start();

        Logger.Info($"BandizipPlus starting (background={_background})");
        if (HelloVault.IsAvailable(out var helloReason))
        {
            Logger.Info("Windows Hello available");
        }
        else
        {
            Logger.Warn("Windows Hello unavailable: " + helloReason);
        }

        var raw = PassmanFormat.ReadRegistryData();
        if (string.IsNullOrEmpty(raw))
        {
            Logger.Warn("Bandizip passman data not found");
        }
        else
        {
            Logger.Info("Bandizip passman data found");
            Logger.Debug($"Bandizip passman data length={raw.Length}");
        }

        if (!_background)
        {
            ShowSettingsWindow();
        }
    }

    public void ShowSettingsWindow()
    {
        if (_window == null)
        {
            _window = new MainWindow(_cache!, _watcherRunning);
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
        _coordinator?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}