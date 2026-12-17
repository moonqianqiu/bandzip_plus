using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shapes;
using BandizipPlus.Services;

namespace BandizipPlus;

public partial class MainWindow : Window
{
    private enum StatusKind
    {
        Success,
        Caution,
        Critical,
    }

    private const int WmSettingChange = 0x001A;

    private readonly SettingsStore _settingsStore = new();
    private readonly SecretStore _secretStore = new();
    private readonly HelloVault _vault = new();
    private readonly MasterPasswordCache _cache;
    private readonly AppSettings _settings;
    private readonly bool _watcherRunning;
    private bool _loading = true;

    public bool AllowClose { get; set; }

    internal MainWindow(MasterPasswordCache cache, bool watcherRunning)
    {
        _cache = cache;
        _watcherRunning = watcherRunning;
        InitializeComponent();

        _settings = _settingsStore.Load();
        CacheBox.Text = _settings.CacheMinutes.ToString(CultureInfo.InvariantCulture);
        LogLimitBox.Text = _settings.LogMaxKB.ToString(CultureInfo.InvariantCulture);
        SelectTheme(_settings.ThemeMode);
        SelectLogLevel(_settings.LogLevel);

        _loading = false;
        RefreshStatus();
        ShowPage(showPasswordPage: true);
        SourceInitialized += (_, _) =>
        {
            ThemeManager.ApplyWindowChrome(this, _settings.ThemeMode);
            if (PresentationSource.FromVisual(this) is HwndSource source)
            {
                source.AddHook(WndProc);
            }
        };
        Closing += MainWindow_Closing;
        Deactivated += (_, _) => CommitPendingSettings();
    }

    private void CommitPendingSettings()
    {
        CommitCacheBox();
        CommitLogLimitBox();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // 跟随系统外观时，系统切换深/浅色后同步原生标题栏
        if (msg == WmSettingChange && _settings.ThemeMode == ThemeManager.System)
        {
            ThemeManager.ApplyWindowChrome(this, _settings.ThemeMode);
        }

        return IntPtr.Zero;
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        CommitPendingSettings();
        if (!AllowClose)
        {
            e.Cancel = true;
            PasswordBox1.Clear();
            PasswordBox2.Clear();
            Hide();
        }
    }

    private void NavPassword_Checked(object sender, RoutedEventArgs e)
    {
        if (PasswordPage == null || SettingsPage == null)
        {
            return;
        }

        ShowPage(showPasswordPage: true);
    }

    private void NavSettings_Checked(object sender, RoutedEventArgs e)
    {
        if (PasswordPage == null || SettingsPage == null)
        {
            return;
        }

        ShowPage(showPasswordPage: false);
    }

    private void ShowPage(bool showPasswordPage)
    {
        PasswordPage.Visibility = showPasswordPage ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = showPasswordPage ? Visibility.Collapsed : Visibility.Visible;
        NavPassword.IsChecked = showPasswordPage;
        NavSettings.IsChecked = !showPasswordPage;
    }

    private void SelectTheme(string? mode)
    {
        var normalized = ThemeManager.Normalize(mode);
        foreach (var item in ThemeCombo.Items)
        {
            if (item is ComboBoxItem comboItem
                && string.Equals(comboItem.Tag as string, normalized, StringComparison.Ordinal))
            {
                ThemeCombo.SelectedItem = comboItem;
                return;
            }
        }

        ThemeCombo.SelectedIndex = 0;
    }

    private void SelectLogLevel(string? level)
    {
        var normalized = Logger.ParseLevel(level).ToString();
        foreach (var item in LogLevelCombo.Items)
        {
            if (item is ComboBoxItem comboItem
                && string.Equals(comboItem.Tag as string, normalized, StringComparison.Ordinal))
            {
                LogLevelCombo.SelectedItem = comboItem;
                return;
            }
        }

        LogLevelCombo.SelectedIndex = 1;
    }

    private void RefreshStatus()
    {
        if (HelloVault.IsAvailable(out var reason))
        {
            SetDot(HelloDot, StatusKind.Success);
            HelloStatusText.Text = "可用";
        }
        else
        {
            SetDot(HelloDot, StatusKind.Critical);
            var shortReason = reason.Contains("尚未设置 Windows Hello", StringComparison.Ordinal)
                ? "未设置 PIN / 指纹 / 人脸"
                : reason.TrimEnd('。');
            HelloStatusText.Text = "不可用（" + shortReason + "）";
        }

        if (_watcherRunning)
        {
            SetDot(SideMonitorDot, StatusKind.Success);
            SideMonitorText.Text = "后台监听中";
        }
        else
        {
            SetDot(SideMonitorDot, StatusKind.Critical);
            SideMonitorText.Text = "后台监听未启动";
        }

        if (_secretStore.Load() != null)
        {
            SetDot(SavedDot, StatusKind.Success);
            SavedStatusText.Text = "已保存，受 Windows Hello 保护";
            SetDot(SideSavedDot, StatusKind.Success);
            SideSavedText.Text = "主密码已保存";
        }
        else if (_secretStore.Exists)
        {
            SetDot(SavedDot, StatusKind.Critical);
            SavedStatusText.Text = "已保存的文件损坏，请重新录入";
            SetDot(SideSavedDot, StatusKind.Critical);
            SideSavedText.Text = "主密码文件异常";
        }
        else
        {
            SetDot(SavedDot, StatusKind.Caution);
            SavedStatusText.Text = "未保存";
            SetDot(SideSavedDot, StatusKind.Caution);
            SideSavedText.Text = "主密码未保存";
        }

        var raw = PassmanFormat.ReadRegistryData();
        if (string.IsNullOrEmpty(raw))
        {
            SetDot(DataDot, StatusKind.Caution);
            DataStatusText.Text = "未检测到数据，请先在 Bandizip 中设置";
        }
        else if (PassmanFormat.TryParse(raw, out _, out _, out var error))
        {
            SetDot(DataDot, StatusKind.Success);
            DataStatusText.Text = "已识别（格式 v1）";
        }
        else
        {
            SetDot(DataDot, StatusKind.Critical);
            DataStatusText.Text = error;
        }

        var autoStart = AutoStartManager.IsEnabled();
        AutoStartButton.Content = autoStart ? "移除开机自启" : "设置开机自启";
        AutoStartStateText.Text = autoStart ? "当前：已开启" : "当前：未开启";

        DataDirText.Text = AppPaths.BaseDir;
    }

    private void SetDot(Ellipse dot, StatusKind kind)
    {
        var key = kind switch
        {
            StatusKind.Success => "SystemFillColorSuccessBrush",
            StatusKind.Caution => "SystemFillColorCautionBrush",
            _ => "SystemFillColorCriticalBrush",
        };

        // 使用动态资源引用，主题切换时圆点颜色自动跟随变化
        dot.SetResourceReference(Shape.FillProperty, key);
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        var password = PasswordBox1.Password;
        var confirm = PasswordBox2.Password;

        if (string.IsNullOrEmpty(password))
        {
            MessageBox.Show(this, "请输入 Bandizip 的主密码。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!string.Equals(password, confirm, StringComparison.Ordinal))
        {
            MessageBox.Show(this, "两次输入的主密码不一致。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!HelloVault.IsAvailable(out var reason))
        {
            MessageBox.Show(this, "Windows Hello 不可用：" + reason, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var status = PassmanFormat.ValidateMasterPassword(password, out var error);
        switch (status)
        {
            case PassmanCheckStatus.NoData:
                MessageBox.Show(
                    this,
                    "未找到 Bandizip 密码管理器数据，请先在 Bandizip 中设置主密码并保存至少一条密码。",
                    "BandizipPlus",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;

            case PassmanCheckStatus.UnsupportedVersion:
                MessageBox.Show(this, "无法识别 Bandizip 密码管理器数据格式：" + error, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;

            case PassmanCheckStatus.WrongPassword:
                MessageBox.Show(this, "主密码校验不通过：与 Bandizip 保存的校验值不一致。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
        }

        try
        {
            var plain = Encoding.UTF8.GetBytes(password);
            byte[] cipher;
            try
            {
                cipher = _vault.Encrypt(plain);
            }
            finally
            {
                Array.Clear(plain, 0, plain.Length);
            }

            _secretStore.Save(cipher);
            _cache.Clear();
            Logger.Info("Master password saved");
            PasswordBox1.Clear();
            PasswordBox2.Clear();
            RefreshStatus();
            MessageBox.Show(this, "主密码已保存，并已用 Windows Hello 保护。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Logger.Error("Save master password failed: " + ex.Message);
            MessageBox.Show(this, "保存失败：" + ex.Message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void TestButton_Click(object sender, RoutedEventArgs e)
    {
        var cipher = _secretStore.Load();
        if (cipher == null)
        {
            var message = _secretStore.Exists
                ? "保存的主密码文件已损坏，请重新录入。"
                : "还没有保存主密码。";
            MessageBox.Show(this, message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var button = sender as Button;
        button?.IsEnabled = false;

        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var plain = await Task.Run(() => _vault.Decrypt(cipher, hwnd));
            var password = Encoding.UTF8.GetString(plain);
            Array.Clear(plain, 0, plain.Length);

            var status = PassmanFormat.ValidateMasterPassword(password, out var error);
            switch (status)
            {
                case PassmanCheckStatus.Ok:
                    MessageBox.Show(this, "Windows Hello 验证成功，保存的主密码有效。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
                    break;

                case PassmanCheckStatus.WrongPassword:
                    MessageBox.Show(
                        this,
                        "Windows Hello 验证成功，但保存的主密码已与 Bandizip 当前主密码不匹配，请重新录入。",
                        "BandizipPlus",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    break;

                case PassmanCheckStatus.NoData:
                    MessageBox.Show(
                        this,
                        "Windows Hello 验证成功，但未找到 Bandizip 密码管理器数据，无法校验保存的主密码。",
                        "BandizipPlus",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    break;

                case PassmanCheckStatus.UnsupportedVersion:
                    MessageBox.Show(
                        this,
                        "Windows Hello 验证成功，但无法识别 Bandizip 密码管理器数据格式：" + error,
                        "BandizipPlus",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    break;
            }
        }
        catch (HelloUserCancelledException)
        {
            MessageBox.Show(this, "已取消 Windows Hello 验证。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Logger.Error("Test unlock failed: " + ex.Message);
            MessageBox.Show(this, "解锁失败：" + ex.Message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (button != null)
            {
                button.IsEnabled = true;
            }
        }
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            this,
            "确定删除已保存的主密码及 Windows Hello 密钥吗？",
            "BandizipPlus",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _secretStore.Delete();
            _vault.DeleteKey();
            _cache.Clear();
            Logger.Info("Saved master password deleted");
            RefreshStatus();
            MessageBox.Show(this, "已删除已保存的主密码。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Logger.Error("Delete secret failed: " + ex.Message);
            MessageBox.Show(this, "删除失败：" + ex.Message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool TrySaveSettings()
    {
        try
        {
            _settingsStore.Save(_settings);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Error("Save settings failed: " + ex.Message);
            return false;
        }
    }

    private void CacheBox_LostFocus(object sender, RoutedEventArgs e) => CommitCacheBox();

    private void LogLimitBox_LostFocus(object sender, RoutedEventArgs e) => CommitLogLimitBox();

    private void NumberBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter)
        {
            return;
        }

        if (ReferenceEquals(sender, CacheBox))
        {
            CommitCacheBox();
        }
        else if (ReferenceEquals(sender, LogLimitBox))
        {
            CommitLogLimitBox();
        }

        e.Handled = true;
    }

    private void CommitCacheBox()
    {
        if (SettingsLimits.TryParseCacheMinutes(CacheBox.Text, out var minutes)
            && minutes != _settings.CacheMinutes)
        {
            _settings.CacheMinutes = minutes;
            _cache.Clear();
            TrySaveSettings();
        }

        NormalizeTextBox(CacheBox, _settings.CacheMinutes);
    }

    private void CommitLogLimitBox()
    {
        if (SettingsLimits.TryParseLogMaxKB(LogLimitBox.Text, out var maxKb)
            && maxKb != _settings.LogMaxKB)
        {
            _settings.LogMaxKB = maxKb;
            Logger.SetMaxSizeKB(maxKb);
            TrySaveSettings();
        }

        NormalizeTextBox(LogLimitBox, _settings.LogMaxKB);
    }

    /// <summary>输入框提交/失焦时把非法或非规范的数字输入还原为当前实际生效的值。</summary>
    private void NormalizeTextBox(TextBox box, int value)
    {
        var canonical = value.ToString(CultureInfo.InvariantCulture);
        if (box.Text == canonical)
        {
            return;
        }

        box.Text = canonical;
    }

    private void LogLevelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var tag = (LogLevelCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        var level = Logger.ParseLevel(tag);
        _settings.LogLevel = level.ToString();
        Logger.SetMinLevel(level);
        TrySaveSettings();
    }

    private void AutoStartButton_Click(object sender, RoutedEventArgs e)
    {
        var enable = !AutoStartManager.IsEnabled();
        try
        {
            AutoStartManager.SetEnabled(enable);
            Logger.Info(enable ? "Auto start enabled" : "Auto start disabled");
            RefreshStatus();
        }
        catch (Exception ex)
        {
            Logger.Error("Set auto start failed: " + ex.Message);
            MessageBox.Show(this, "设置开机自启失败：" + ex.Message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Error);
            RefreshStatus();
        }
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var tag = (ThemeCombo.SelectedItem as ComboBoxItem)?.Tag as string;
        var mode = ThemeManager.Normalize(tag);
        ThemeManager.Apply(mode);
        ThemeManager.ApplyWindowChrome(this, mode);
        _settings.ThemeMode = mode;
        TrySaveSettings();
    }

    private void OpenDataDirButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{AppPaths.BaseDir}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Logger.Error("Open data folder failed: " + ex.Message);
        }
    }

    private void ExitButton_Click(object sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            app.ExitApplication();
        }
        else
        {
            Application.Current.Shutdown();
        }
    }
}