using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace BandizipPlus.Services;

internal sealed class HelloUnavailableException : Exception
{
    public HelloUnavailableException(string message) : base(message) { }
}

internal sealed class HelloUserCancelledException : Exception
{
    public HelloUserCancelledException() : base("用户取消了 Windows Hello 验证。") { }
}

internal sealed class HelloVaultException : Exception
{
    public int Status { get; }

    public HelloVaultException(string message, int status) : base(message)
    {
        Status = status;
    }
}

/// <summary>
/// 使用 CNG 的 "Microsoft Passport Key Storage Provider"（Windows Hello / NGC）保护主密码：
/// 在该 KSP 中创建一把 RSA-2048 的持久化密钥（要求每次使用都必须做 Hello 手势），
/// 用 NCryptEncrypt 加密主密码，解锁时 NCryptDecrypt 会由系统弹出 Windows Hello。
/// </summary>
internal sealed class HelloVault
{
    private const string ProviderName = "Microsoft Passport Key Storage Provider";
    private const string PropWindowHandle = "HWND Handle";
    private const string PropUseContext = "Use Context";
    private const string PropLength = "Length";
    private const string PropKeyUsage = "Key Usage";
    private const string PropNgcCacheType = "NgcCacheType";
    private const string PropNgcCacheTypeLegacy = "NgcCacheTypeProperty";
    private const string PropPinCacheGestureRequired = "PinCacheIsGestureRequired";

    private const int AllowDecryptFlag = 0x00000001;
    private const int AllowSigningFlag = 0x00000002;
    private const int AllowKeyImportFlag = 0x00000008;
    private const int NgcCacheAuthMandatory = 0x00000001;
    private const int PadPkcs1Flag = 0x00000002;
    private const int OpenKeySilent = 0x00000040;

    private const int NteUserCancelled = unchecked((int)0x80090036);
    private const int NteNoKey = unchecked((int)0x8009000D);
    private const int ErrorCancelled = unchecked((int)0x800704C7);

    private static string KeyName
    {
        get
        {
            var sid = GetCurrentUserSid();
            if (string.IsNullOrEmpty(sid))
            {
                throw new HelloVaultException("无法获取当前用户的 SID。", 0);
            }

            return sid + "//BandizipPlus//MasterPassword";
        }
    }

    private static string GetCurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? string.Empty;
    }

    public static bool IsAvailable(out string reason)
    {
        reason = string.Empty;
        try
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10))
            {
                reason = "需要 Windows 10 或更高版本。";
                return false;
            }

            var sid = GetCurrentUserSid();
            if (sid.Length == 0)
            {
                reason = "无法获取当前用户 SID。";
                return false;
            }

            var status = NgcGetDefaultDecryptionKeyName(sid, 0, 0, out var localKey);
            if (status < 0 || string.IsNullOrEmpty(localKey))
            {
                reason = "本机尚未设置 Windows Hello（PIN / 指纹 / 人脸）。";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            return false;
        }
    }

    public byte[] Encrypt(byte[] plaintext)
    {
        IntPtr provider = IntPtr.Zero;
        IntPtr key = IntPtr.Zero;
        try
        {
            Check(NCryptOpenStorageProvider(out provider, ProviderName, 0), "NCryptOpenStorageProvider");

            var status = NCryptOpenKey(provider, out key, KeyName, 0, OpenKeySilent);
            if (status < 0)
            {
                key = IntPtr.Zero;
                key = CreateKey(provider);
            }
            else if (!VerifyKeyIntegrity(key))
            {
                NCryptFreeObject(key);
                key = IntPtr.Zero;
                DeleteKeyInternal(provider);
                key = CreateKey(provider);
            }

            Check(
                NCryptEncrypt(key, plaintext, plaintext.Length, IntPtr.Zero, null, 0, out var needed, PadPkcs1Flag),
                "NCryptEncrypt(size)");

            var buffer = new byte[needed];
            Check(
                NCryptEncrypt(key, plaintext, plaintext.Length, IntPtr.Zero, buffer, buffer.Length, out var written, PadPkcs1Flag),
                "NCryptEncrypt");

            if (written != buffer.Length)
            {
                Array.Resize(ref buffer, written);
            }

            return buffer;
        }
        finally
        {
            if (key != IntPtr.Zero)
            {
                NCryptFreeObject(key);
            }

            if (provider != IntPtr.Zero)
            {
                NCryptFreeObject(provider);
            }
        }
    }

    public byte[] Decrypt(byte[] ciphertext, IntPtr uiWindow)
    {
        IntPtr provider = IntPtr.Zero;
        IntPtr key = IntPtr.Zero;
        try
        {
            Check(NCryptOpenStorageProvider(out provider, ProviderName, 0), "NCryptOpenStorageProvider");

            var status = NCryptOpenKey(provider, out key, KeyName, 0, 0);
            if (status < 0)
            {
                throw new HelloVaultException("找不到 Windows Hello 密钥，请在设置中重新录入主密码。", status);
            }

            if (!VerifyKeyIntegrity(key))
            {
                throw new HelloVaultException("Windows Hello 密钥完整性校验失败，请在设置中删除并重新录入主密码。", 0);
            }

            if (uiWindow != IntPtr.Zero)
            {
                // 绑定父窗口只是提升体验，失败可忽略
                var bytes = IntPtr.Size == 8
                    ? BitConverter.GetBytes(uiWindow.ToInt64())
                    : BitConverter.GetBytes(uiWindow.ToInt32());
                var propStatus = NCryptSetProperty(key, PropWindowHandle, bytes, bytes.Length, 0);
                if (propStatus < 0)
                {
                    Logger.Debug($"SetProperty(HWND Handle) failed (0x{propStatus:X8})");
                }
            }

            // 提示文本与手势要求仅用于改善体验/收紧策略，失败时记录调试日志但不中断解锁
            var context = Encoding.Unicode.GetBytes("解锁 Bandizip 密码管理器\0");
            var contextStatus = NCryptSetProperty(key, PropUseContext, context, context.Length, 0);
            if (contextStatus < 0)
            {
                Logger.Debug($"SetProperty(Use Context) failed (0x{contextStatus:X8})");
            }

            var gesture = BitConverter.GetBytes(1);
            var gestureStatus = NCryptSetProperty(key, PropPinCacheGestureRequired, gesture, gesture.Length, 0);
            if (gestureStatus < 0)
            {
                Logger.Debug($"SetProperty(PinCacheIsGestureRequired) failed (0x{gestureStatus:X8})");
            }

            var buffer = new byte[Math.Max(ciphertext.Length * 2, 512)];
            status = NCryptDecrypt(key, ciphertext, ciphertext.Length, IntPtr.Zero, buffer, buffer.Length, out var written, PadPkcs1Flag);
            if (status < 0)
            {
                if (status == NteUserCancelled || status == ErrorCancelled)
                {
                    throw new HelloUserCancelledException();
                }

                if (status == NteNoKey)
                {
                    throw new HelloVaultException("Windows Hello 密钥不存在，请在设置中重新录入主密码。", status);
                }

                throw new HelloVaultException($"Windows Hello 解密失败 (0x{status:X8})。", status);
            }

            if (written != buffer.Length)
            {
                Array.Resize(ref buffer, written);
            }

            return buffer;
        }
        finally
        {
            if (key != IntPtr.Zero)
            {
                NCryptFreeObject(key);
            }

            if (provider != IntPtr.Zero)
            {
                NCryptFreeObject(provider);
            }
        }
    }

    public void DeleteKey()
    {
        IntPtr provider = IntPtr.Zero;
        try
        {
            var status = NCryptOpenStorageProvider(out provider, ProviderName, 0);
            if (status < 0)
            {
                Logger.Warn($"DeleteKey: open provider failed (0x{status:X8})");
                return;
            }

            var deleteStatus = DeleteKeyInternal(provider);
            if (deleteStatus < 0 && deleteStatus != NteNoKey)
            {
                Logger.Warn($"DeleteKey: delete key failed (0x{deleteStatus:X8})");
            }
        }
        finally
        {
            if (provider != IntPtr.Zero)
            {
                NCryptFreeObject(provider);
            }
        }
    }

    private static int DeleteKeyInternal(IntPtr provider)
    {
        var status = NCryptOpenKey(provider, out var key, KeyName, 0, 0);
        if (status < 0)
        {
            return status;
        }

        // NCryptDeleteKey 成功后会自行释放句柄，失败时再手动释放
        status = NCryptDeleteKey(key, 0);
        if (status < 0)
        {
            NCryptFreeObject(key);
        }

        return status;
    }

    private static IntPtr CreateKey(IntPtr provider)
    {
        Check(NCryptCreatePersistedKey(provider, out var key, "RSA", KeyName, 0, 0), "NCryptCreatePersistedKey");
        try
        {
            SetUInt32(key, PropLength, 2048);
            SetUInt32(key, PropKeyUsage, AllowDecryptFlag | AllowSigningFlag);

            try
            {
                SetUInt32(key, PropNgcCacheType, NgcCacheAuthMandatory);
            }
            catch (HelloVaultException)
            {
                SetUInt32(key, PropNgcCacheTypeLegacy, NgcCacheAuthMandatory);
            }

            Check(NCryptFinalizeKey(key, 0), "NCryptFinalizeKey");

            if (!VerifyKeyIntegrity(key))
            {
                throw new HelloVaultException("创建 Windows Hello 密钥后完整性校验失败。", 0);
            }

            return key;
        }
        catch
        {
            NCryptFreeObject(key);
            throw;
        }
    }

    private static bool VerifyKeyIntegrity(IntPtr key)
    {
        try
        {
            var usage = GetUInt32(key, PropKeyUsage);
            if ((usage & AllowKeyImportFlag) != 0)
            {
                return false;
            }

            uint cacheType;
            try
            {
                cacheType = GetUInt32(key, PropNgcCacheType);
            }
            catch (HelloVaultException)
            {
                cacheType = GetUInt32(key, PropNgcCacheTypeLegacy);
            }

            return cacheType == NgcCacheAuthMandatory;
        }
        catch
        {
            return false;
        }
    }

    private static void SetUInt32(IntPtr key, string property, int value)
    {
        var bytes = BitConverter.GetBytes(value);
        Check(NCryptSetProperty(key, property, bytes, bytes.Length, 0), "NCryptSetProperty(" + property + ")");
    }

    private static uint GetUInt32(IntPtr key, string property)
    {
        var buffer = new byte[4];
        Check(NCryptGetProperty(key, property, buffer, buffer.Length, out _, 0), "NCryptGetProperty(" + property + ")");
        return BitConverter.ToUInt32(buffer, 0);
    }

    private static void Check(int status, string operation)
    {
        if (status < 0)
        {
            throw new HelloVaultException($"{operation} 失败 (0x{status:X8})。", status);
        }
    }

    [DllImport("cryptngc.dll", CharSet = CharSet.Unicode)]
    private static extern int NgcGetDefaultDecryptionKeyName(
        string pszSid,
        int dwReserved1,
        int dwReserved2,
        [MarshalAs(UnmanagedType.LPWStr)] out string? ppszKeyName);

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptOpenStorageProvider(out IntPtr phProvider, string pszProviderName, int dwFlags);

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptOpenKey(IntPtr hProvider, out IntPtr phKey, string pszKeyName, int dwLegacyKeySpec, int dwFlags);

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptCreatePersistedKey(
        IntPtr hProvider,
        out IntPtr phKey,
        string pszAlgId,
        string pszKeyName,
        int dwLegacyKeySpec,
        int dwFlags);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptFinalizeKey(IntPtr hKey, int dwFlags);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptDeleteKey(IntPtr hKey, int dwFlags);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptFreeObject(IntPtr hObject);

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptSetProperty(IntPtr hObject, string pszProperty, byte[] pbInput, int cbInput, int dwFlags);

    [DllImport("ncrypt.dll", CharSet = CharSet.Unicode)]
    private static extern int NCryptGetProperty(
        IntPtr hObject,
        string pszProperty,
        [Out] byte[] pbOutput,
        int cbOutput,
        out int pcbResult,
        int dwFlags);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptEncrypt(
        IntPtr hKey,
        byte[] pbInput,
        int cbInput,
        IntPtr pPaddingInfo,
        [Out] byte[]? pbOutput,
        int cbOutput,
        out int pcbResult,
        int dwFlags);

    [DllImport("ncrypt.dll")]
    private static extern int NCryptDecrypt(
        IntPtr hKey,
        byte[] pbInput,
        int cbInput,
        IntPtr pPaddingInfo,
        [Out] byte[] pbOutput,
        int cbOutput,
        out int pcbResult,
        int dwFlags);
}