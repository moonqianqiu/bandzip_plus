using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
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

    private readonly SettingsStore _settingsStore = new();
    private readonly SecretStore _secretStore = new();
    private readonly HelloVault _vault = new();
    private readonly AppSettings _settings;
    private bool _loading = true;

    public bool AllowClose { get; set; }

    public MainWindow()
    {
        InitializeComponent();

        _settings = _settingsStore.Load();
        CacheBox.Text = _settings.CacheMinutes.ToString(CultureInfo.InvariantCulture);
        LogLimitBox.Text = _settings.LogMaxKB.ToString(CultureInfo.InvariantCulture);
        SelectTheme(_settings.ThemeMode);
        SelectLogLevel(_settings.LogLevel);

        _loading = false;
        RefreshStatus();
        ShowPage(showPasswordPage: true);
        SourceInitialized += (_, _) => ThemeManager.ApplyWindowChrome(this, _settings.ThemeMode);
        Closing += MainWindow_Closing;
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!AllowClose)
        {
            e.Cancel = true;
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

        SetDot(SideMonitorDot, StatusKind.Success);
        SideMonitorText.Text = "后台监听中";

        if (_secretStore.Exists)
        {
            SetDot(SavedDot, StatusKind.Success);
            SavedStatusText.Text = "已保存，受 Windows Hello 保护";
            SetDot(SideSavedDot, StatusKind.Success);
            SideSavedText.Text = "主密码已保存";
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

        if (TryFindResource(key) is Brush brush)
        {
            dot.Fill = brush;
        }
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
            MessageBox.Show(this, "还没有保存主密码。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var plain = await Task.Run(() => _vault.Decrypt(cipher, hwnd));
            var password = Encoding.UTF8.GetString(plain);
            Array.Clear(plain, 0, plain.Length);

            var status = PassmanFormat.ValidateMasterPassword(password, out _);
            if (status == PassmanCheckStatus.WrongPassword)
            {
                MessageBox.Show(
                    this,
                    "Windows Hello 验证成功，但保存的主密码已与 Bandizip 当前主密码不匹配，请重新录入。",
                    "BandizipPlus",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(this, "Windows Hello 验证成功，保存的主密码有效。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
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
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            this,
            "确定删除已保存的主密码及 Windows Hello 密钥吗？",
            "BandizipPlus",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            _secretStore.Delete();
            _vault.DeleteKey();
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

    private void CacheBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        if (int.TryParse(CacheBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes)
            && minutes >= 0
            && minutes <= 24 * 60)
        {
            _settings.CacheMinutes = minutes;
            _settingsStore.Save(_settings);
        }
    }

    private void LogLimitBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        if (int.TryParse(LogLimitBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var maxKb)
            && (maxKb == 0 || (maxKb >= 64 && maxKb <= 10240)))
        {
            _settings.LogMaxKB = maxKb;
            Logger.SetMaxSizeKB(maxKb);
            _settingsStore.Save(_settings);
        }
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
        _settingsStore.Save(_settings);
    }

    private void AutoStartButton_Click(object sender, RoutedEventArgs e)
    {
        var enable = !AutoStartManager.IsEnabled();
        try
        {
            AutoStartManager.SetEnabled(enable);
            _settings.AutoStart = enable;
            _settingsStore.Save(_settings);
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
        _settingsStore.Save(_settings);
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