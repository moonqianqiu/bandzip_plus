using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace BandizipPlus.Services;

internal enum PassmanCheckStatus
{
    Ok,
    NoData,
    UnsupportedVersion,
    WrongPassword,
}

/// <summary>
/// Bandizip 密码管理器注册表数据格式（Bandizip Build 94496 逆向结果）：
///   "1" + 8 位十六进制 CRC32 + 十六进制密文
/// 其中 CRC32 与密文密钥都基于 keyMaterial：
///   主密码非空时 = UTF8(主密码)；
///   主密码为空时退化为固定短语 UTF8("the truth is over there")。
/// 详见 docs/reverse-engineering.md。
/// </summary>
internal static class PassmanFormat
{
    public const string FixedPhrase = "the truth is over there";
    public const string RegistrySubKey = @"Software\Bandizip\passman";
    public const string RegistryValueName = "data";
    private const char CurrentVersion = '1';

    public static string? ReadRegistryData()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RegistrySubKey);
            return key?.GetValue(RegistryValueName) as string;
        }
        catch (Exception ex)
        {
            Logger.Warn("Failed to read Bandizip passman data: " + ex.Message);
            return null;
        }
    }

    public static PassmanCheckStatus ValidateMasterPassword(string masterPassword, out string error)
    {
        error = string.Empty;

        var raw = ReadRegistryData();
        if (string.IsNullOrEmpty(raw))
        {
            return PassmanCheckStatus.NoData;
        }

        if (!TryParse(raw, out var storedCrc, out _, out error))
        {
            return PassmanCheckStatus.UnsupportedVersion;
        }

        var actual = ComputeKeyChecksum(masterPassword);
        if (actual != storedCrc)
        {
            Logger.Warn("Master password mismatch");
            Logger.Debug(
                $"Master password mismatch details: stored=0x{storedCrc:x8}, computed=0x{actual:x8}, " +
                $"chars={masterPassword.Length}, utf8Bytes={Encoding.UTF8.GetByteCount(masterPassword)}");
            return PassmanCheckStatus.WrongPassword;
        }

        Logger.Info("Master password verified");
        Logger.Debug($"Master password verified details: checksum=0x{actual:x8}, chars={masterPassword.Length}");
        return PassmanCheckStatus.Ok;
    }

    public static uint ComputeKeyChecksum(string masterPassword)
    {
        var keyMaterial = string.IsNullOrEmpty(masterPassword) ? FixedPhrase : masterPassword;
        return Crc32.Compute(Encoding.UTF8.GetBytes(keyMaterial));
    }

    public static bool TryParse(string raw, out uint storedCrc, out byte[] cipherBytes, out string error)
    {
        storedCrc = 0;
        cipherBytes = Array.Empty<byte>();
        error = string.Empty;

        if (raw.Length < 9 || raw[0] != CurrentVersion)
        {
            error = "不支持的 Bandizip 密码管理器数据版本。";
            return false;
        }

        if (!uint.TryParse(raw.AsSpan(1, 8), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out storedCrc))
        {
            error = "校验字段不是有效的十六进制。";
            return false;
        }

        var hex = raw.AsSpan(9);
        if (hex.Length == 0 || hex.Length % 16 != 0)
        {
            error = "密文字段长度不合法。";
            return false;
        }

        try
        {
            cipherBytes = Convert.FromHexString(hex);
        }
        catch (FormatException)
        {
            error = "密文字段不是有效的十六进制。";
            return false;
        }

        if (cipherBytes.Length == 0 || cipherBytes.Length % 8 != 0)
        {
            error = "密文字段长度不合法。";
            cipherBytes = Array.Empty<byte>();
            return false;
        }

        return true;
    }
}

internal static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        const uint poly = 0xEDB88320;
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? (c >> 1) ^ poly : c >> 1;
            }

            table[i] = c;
        }

        return table;
    }

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }
}