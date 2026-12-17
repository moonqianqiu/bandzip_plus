using System.Text;
using BandizipPlus.Services;

namespace BandizipPlus.Tests;

internal static class PassmanFormatTests
{
    public static void Test_Crc32_KnownVector()
    {
        Assert.Equal(0xCBF43926u, Crc32.Compute(Encoding.ASCII.GetBytes("123456789")));
        Assert.Equal(0u, Crc32.Compute(ReadOnlySpan<byte>.Empty));
    }

    public static void Test_ComputeKeyChecksum_UsesUtf8Password()
    {
        Assert.Equal(Crc32.Compute(Encoding.UTF8.GetBytes("p@ss-密码")), PassmanFormat.ComputeKeyChecksum("p@ss-密码"));
        Assert.Equal(
            Crc32.Compute(Encoding.UTF8.GetBytes(PassmanFormat.FixedPhrase)),
            PassmanFormat.ComputeKeyChecksum(string.Empty));
    }

    public static void Test_TryParse_AcceptsValidV1Data()
    {
        var raw = "1" + "5643425d" + "0011223344556677";
        Assert.True(PassmanFormat.TryParse(raw, out var crc, out var cipher, out var error), "valid data rejected: " + error);
        Assert.Equal(0x5643425du, crc);
        Assert.Equal(8, cipher.Length);
        Assert.Equal(string.Empty, error);
    }

    public static void Test_TryParse_RejectsUnsupportedVersion()
    {
        Assert.False(PassmanFormat.TryParse("2" + "00000000" + "0011223344556677", out _, out _, out _));
    }

    public static void Test_TryParse_RejectsBadHex()
    {
        Assert.False(PassmanFormat.TryParse("1" + "00000000" + "00112233445566zz", out _, out _, out _));
        Assert.False(PassmanFormat.TryParse("1" + "00000000" + "001122334455667", out _, out _, out _));
    }

    public static void Test_TryParse_RejectsEmptyCiphertext()
    {
        Assert.False(PassmanFormat.TryParse("1" + "00000000", out _, out _, out _), "empty ciphertext must be rejected");
    }

    public static void Test_TryParse_RejectsCiphertextNotMultipleOfBlockSize()
    {
        Assert.False(PassmanFormat.TryParse("1" + "00000000" + "AB", out _, out _, out _), "1-byte ciphertext must be rejected");
        Assert.False(
            PassmanFormat.TryParse("1" + "00000000" + "001122334455667788", out _, out _, out _),
            "9-byte ciphertext must be rejected");
    }

    public static void Test_TryParse_RejectsWhitespaceInChecksum()
    {
        Assert.False(
            PassmanFormat.TryParse("1" + " 1234567" + "0011223344556677", out _, out _, out _),
            "whitespace in checksum must be rejected");
        Assert.False(
            PassmanFormat.TryParse("1" + "1234567 " + "0011223344556677", out _, out _, out _),
            "whitespace in checksum must be rejected");
    }
}