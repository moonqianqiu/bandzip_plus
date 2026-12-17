using System.Text;
using Microsoft.Win32;

namespace BandizipPlus.Services;

/// <summary>把「检测到对话框」→「Hello 解密（或缓存命中）」→「填写并确认」串起来。</summary>
internal sealed class UnlockCoordinator : IDisposable
{
    private readonly HelloVault _vault = new();
    private readonly SecretStore _store = new();
    private readonly MasterPasswordCache _cache;
    private readonly SettingsStore _settingsStore;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public UnlockCoordinator(SettingsStore settingsStore, MasterPasswordCache cache)
    {
        _settingsStore = settingsStore;
        _cache = cache;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (ShouldClearCache(e.Reason))
        {
            _cache.Clear();
        }
    }

    internal static bool ShouldClearCache(SessionSwitchReason reason)
    {
        return reason is SessionSwitchReason.SessionLock
            or SessionSwitchReason.SessionLogoff
            or SessionSwitchReason.ConsoleDisconnect
            or SessionSwitchReason.RemoteDisconnect;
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
            if (settings.CacheMinutes <= 0)
            {
                _cache.Clear();
            }

            string? password = null;

            if (settings.CacheMinutes > 0 && _cache.TryGet(out var cached) && cached != null)
            {
                var cacheStatus = PassmanFormat.ValidateMasterPassword(cached, out _);
                if (cacheStatus is PassmanCheckStatus.WrongPassword or PassmanCheckStatus.UnsupportedVersion)
                {
                    _cache.Clear();
                    Logger.Warn($"Cached master password is no longer valid ({cacheStatus}); cache cleared");
                    return;
                }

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

                // 等待 Hello 期间用户可能已在设置里更换或删除主密码，旧密文解出的密码不能再填入
                var currentCipher = _store.Load();
                if (currentCipher == null || !currentCipher.AsSpan().SequenceEqual(cipher))
                {
                    Array.Clear(plain, 0, plain.Length);
                    Logger.Warn("Saved master password changed during unlock, skipped");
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

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _gate.Dispose();
    }

    private static bool NativeMethods_IsWindow(IntPtr hwnd) => Native.NativeMethods.IsWindow(hwnd);
}