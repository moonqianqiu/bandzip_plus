using System.Text;
using Microsoft.Win32;

namespace BandizipPlus.Services;

/// <summary>把「检测到对话框」→「Hello 解密（或缓存命中）」→「填写并确认」串起来。</summary>
internal sealed class UnlockCoordinator
{
    private readonly HelloVault _vault = new();
    private readonly SecretStore _store = new();
    private readonly MasterPasswordCache _cache = new();
    private readonly SettingsStore _settingsStore;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public UnlockCoordinator(SettingsStore settingsStore)
    {
        _settingsStore = settingsStore;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock
            or SessionSwitchReason.SessionLogoff
            or SessionSwitchReason.ConsoleDisconnect)
        {
            _cache.Clear();
        }
    }

    public async Task HandleDialogAsync(IntPtr dialogHwnd)
    {
        if (!await _gate.WaitAsync(0))
        {
            Logger.Debug("Unlock already in progress, skipped");
            return;
        }

        try
        {
            if (!_store.Exists)
            {
                Logger.Warn("No saved master password, skipped");
                return;
            }

            var settings = _settingsStore.Load();
            string? password = null;

            if (settings.CacheMinutes > 0 && _cache.TryGet(out var cached))
            {
                password = cached;
                Logger.Debug("Using cached master password");
            }

            if (password == null)
            {
                var cipher = _store.Load();
                if (cipher == null)
                {
                    Logger.Warn("secret.bin missing or corrupted");
                    return;
                }

                byte[] plain;
                try
                {
                    plain = await Task.Run(() => _vault.Decrypt(cipher, dialogHwnd));
                }
                catch (HelloUserCancelledException)
                {
                    Logger.Info("Windows Hello cancelled by user");
                    return;
                }
                catch (Exception ex)
                {
                    Logger.Error("Windows Hello decrypt failed: " + ex.Message);
                    return;
                }

                password = Encoding.UTF8.GetString(plain);
                Array.Clear(plain, 0, plain.Length);
                Logger.Info("Windows Hello verification succeeded");

                var status = PassmanFormat.ValidateMasterPassword(password, out _);
                if (status is PassmanCheckStatus.WrongPassword or PassmanCheckStatus.UnsupportedVersion)
                {
                    Logger.Warn($"Saved master password is no longer valid ({status}); please re-enroll in settings");
                    return;
                }

                if (settings.CacheMinutes > 0)
                {
                    _cache.Set(password, TimeSpan.FromMinutes(settings.CacheMinutes));
                }
            }

            if (!NativeMethods_IsWindow(dialogHwnd) || !BandizipDialog.IsMasterPasswordDialog(dialogHwnd))
            {
                Logger.Warn("Dialog disappeared before filling");
                return;
            }

            var ok = BandizipDialog.FillAndConfirm(dialogHwnd, password);
            if (ok)
            {
                Logger.Info("Master password filled and confirm clicked");
            }
            else
            {
                Logger.Warn("Failed to fill master password");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool NativeMethods_IsWindow(IntPtr hwnd) => Native.NativeMethods.IsWindow(hwnd);
}