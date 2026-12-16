using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using BandizipPlus.Services;

namespace BandizipPlus;

public partial class MainWindow : Window
{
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
        AutoStartCheck.IsChecked = AutoStartManager.IsEnabled();

        _loading = false;
        RefreshStatus();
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

    private void RefreshStatus()
    {
        var lines = new List<string>();

        if (HelloVault.IsAvailable(out var reason))
        {
            lines.Add("Windows Hello：可用");
        }
        else
        {
            lines.Add("Windows Hello：不可用（" + reason + "）");
        }

        lines.Add(_secretStore.Exists ? "主密码：已保存（由 Windows Hello 保护）" : "主密码：未保存");

        var raw = PassmanFormat.ReadRegistryData();
        if (string.IsNullOrEmpty(raw))
        {
            lines.Add("Bandizip 密码管理器：未检测到数据（请先在 Bandizip 中设置主密码）");
        }
        else if (PassmanFormat.TryParse(raw, out _, out _, out var error))
        {
            lines.Add("Bandizip 密码管理器：已识别（数据格式版本 1）");
        }
        else
        {
            lines.Add("Bandizip 密码管理器：" + error);
        }

        lines.Add(AutoStartManager.IsEnabled() ? "开机自启：已开启" : "开机自启：未开启");

        StatusText.Text = string.Join(Environment.NewLine, lines);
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
                    @"没有在注册表中找到 Bandizip 密码管理器数据（HKCU\Software\Bandizip\passman）。请先在 Bandizip 中设置主密码并保存至少一条密码。",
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
            PasswordBox1.Clear();
            PasswordBox2.Clear();
            RefreshStatus();
            MessageBox.Show(this, "主密码已保存，并已用 Windows Hello 保护。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Logger.Log("Save master password failed: " + ex.Message);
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
            Logger.Log("Test unlock failed: " + ex.Message);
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
            RefreshStatus();
            MessageBox.Show(this, "已删除已保存的主密码。", "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            Logger.Log("Delete secret failed: " + ex.Message);
            MessageBox.Show(this, "删除失败：" + ex.Message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CacheBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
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

    private void AutoStartCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var enabled = AutoStartCheck.IsChecked == true;
        try
        {
            AutoStartManager.SetEnabled(enabled);
            _settings.AutoStart = enabled;
            _settingsStore.Save(_settings);
            RefreshStatus();
        }
        catch (Exception ex)
        {
            Logger.Log("Set auto start failed: " + ex.Message);
            MessageBox.Show(this, "设置开机自启失败：" + ex.Message, "BandizipPlus", MessageBoxButton.OK, MessageBoxImage.Error);

            _loading = true;
            AutoStartCheck.IsChecked = AutoStartManager.IsEnabled();
            _loading = false;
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