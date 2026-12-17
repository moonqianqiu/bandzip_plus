using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private void NavPassword_Checked(object sender, RoutedEventArgs e) => OnNavChecked(showPasswordPage: true);

    private void NavSettings_Checked(object sender, RoutedEventArgs e) => OnNavChecked(showPasswordPage: false);

    private void OnNavChecked(bool showPasswordPage)
    {
        if (PasswordPage == null || SettingsPage == null)
        {
            return;
        }

        ShowPage(showPasswordPage);
    }

    private void ShowPage(bool showPasswordPage)
    {
        PasswordPage.Visibility = showPasswordPage ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = showPasswordPage ? Visibility.Collapsed : Visibility.Visible;
        NavPassword.IsChecked = showPasswordPage;
        NavSettings.IsChecked = !showPasswordPage;
    }

    private void SelectTheme(string? mode) =>
        SelectComboByTag(ThemeCombo, ThemeManager.Normalize(mode), fallbackIndex: 0);

    private void SelectLogLevel(string? level) =>
        SelectComboByTag(LogLevelCombo, Logger.ParseLevel(level).ToString(), fallbackIndex: 1);

    private static void SelectComboByTag(ComboBox combo, string tag, int fallbackIndex)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem comboItem
                && string.Equals(comboItem.Tag as string, tag, StringComparison.Ordinal))
            {
                combo.SelectedItem = comboItem;
                return;
            }
        }

        combo.SelectedIndex = fallbackIndex;
    }

    private void RefreshStatus()
    {
        if (HelloVault.IsAvailable(out var reason))
        {
            SetStatus(HelloDot, HelloStatusText, StatusKind.Success, "可用");
        }
        else
        {
            var shortReason = reason.Contains("尚未设置 Windows Hello", StringComparison.Ordinal)
                ? "未设置 PIN / 指纹 / 人脸"
                : reason.TrimEnd('。');
            SetStatus(HelloDot, HelloStatusText, StatusKind.Critical, "不可用（" + shortReason + "）");
        }

        if (_watcherRunning)
        {
            SetStatus(SideMonitorDot, SideMonitorText, StatusKind.Success, "后台监听中");
        }
        else
        {
            SetStatus(SideMonitorDot, SideMonitorText, StatusKind.Critical, "后台监听未启动");
        }

        if (_secretStore.Load() != null)
        {
            SetSavedStatus(StatusKind.Success, "已保存，受 Windows Hello 保护", "主密码已保存");
        }
        else if (_secretStore.Exists)
        {
            SetSavedStatus(StatusKind.Critical, "已保存的文件损坏，请重新录入", "主密码文件异常");
        }
        else
        {
            SetSavedStatus(StatusKind.Caution, "未保存", "主密码未保存");
        }

        var raw = PassmanFormat.ReadRegistryData();
        if (string.IsNullOrEmpty(raw))
        {
            SetStatus(DataDot, DataStatusText, StatusKind.Caution, "未检测到数据，请先在 Bandizip 中设置");
        }
        else if (PassmanFormat.TryParse(raw, out _, out _, out var error))
        {
            SetStatus(DataDot, DataStatusText, StatusKind.Success, "已识别（格式 v1）");
        }
        else
        {
            SetStatus(DataDot, DataStatusText, StatusKind.Critical, error);
        }

        var autoStart = AutoStartManager.IsEnabled();
        AutoStartButton.Content = autoStart ? "移除开机自启" : "设置开机自启";
        AutoStartStateText.Text = autoStart ? "当前：已开启" : "当前：未开启";

        DataDirText.Text = AppPaths.BaseDir;
    }

    private void SetStatus(Ellipse dot, TextBlock textBlock, StatusKind kind, string text)
    {
        SetDot(dot, kind);
        textBlock.Text = text;
    }

    private void SetSavedStatus(StatusKind kind, string text, string sideText)
    {
        SetDot(SavedDot, kind);
        SavedStatusText.Text = text;
        SetDot(SideSavedDot, kind);
        SideSavedText.Text = sideText;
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
            ShowInfo("请输入 Bandizip 的主密码。");
            return;
        }

        if (!string.Equals(password, confirm, StringComparison.Ordinal))
        {
            ShowWarning("两次输入的主密码不一致。");
            return;
        }

        if (!HelloVault.IsAvailable(out var reason))
        {
            ShowWarning("Windows Hello 不可用：" + reason);
            return;
        }

        var status = PassmanFormat.ValidateMasterPassword(password, out var error);
        switch (status)
        {
            case PassmanCheckStatus.NoData:
                ShowWarning("未找到 Bandizip 密码管理器数据，请先在 Bandizip 中设置主密码并保存至少一条密码。");
                return;

            case PassmanCheckStatus.UnsupportedVersion:
                ShowWarning("无法识别 Bandizip 密码管理器数据格式：" + error);
                return;

            case PassmanCheckStatus.WrongPassword:
                ShowWarning("主密码校验不通过：与 Bandizip 保存的校验值不一致。");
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
            ShowInfo("主密码已保存，并已用 Windows Hello 保护。");
        }
        catch (Exception ex)
        {
            Logger.Error("Save master password failed: " + ex.Message);
            ShowError("保存失败：" + ex.Message);
        }
    }

    private async void TestButton_Click(object sender, RoutedEventArgs e)
    {
        var cipher = _secretStore.Load();
        if (cipher == null)
        {
            ShowInfo(_secretStore.Exists
                ? "保存的主密码文件已损坏，请重新录入。"
                : "还没有保存主密码。");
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
                    ShowInfo("Windows Hello 验证成功，保存的主密码有效。");
                    break;

                case PassmanCheckStatus.WrongPassword:
                    ShowWarning("Windows Hello 验证成功，但保存的主密码已与 Bandizip 当前主密码不匹配，请重新录入。");
                    break;

                case PassmanCheckStatus.NoData:
                    ShowWarning("Windows Hello 验证成功，但未找到 Bandizip 密码管理器数据，无法校验保存的主密码。");
                    break;

                case PassmanCheckStatus.UnsupportedVersion:
                    ShowWarning("Windows Hello 验证成功，但无法识别 Bandizip 密码管理器数据格式：" + error);
                    break;
            }
        }
        catch (HelloUserCancelledException)
        {
            ShowInfo("已取消 Windows Hello 验证。");
        }
        catch (Exception ex)
        {
            Logger.Error("Test unlock failed: " + ex.Message);
            ShowError("解锁失败：" + ex.Message);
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
            ShowInfo("已删除已保存的主密码。");
        }
        catch (Exception ex)
        {
            Logger.Error("Delete secret failed: " + ex.Message);
            ShowError("删除失败：" + ex.Message);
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

    private void NumberBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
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
            ShowError("设置开机自启失败：" + ex.Message);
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

    private void ShowInfo(string message) =>
        MessageBox.Show(this, message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);

    private void ShowWarning(string message) =>
        MessageBox.Show(this, message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Error);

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