namespace BandizipPlus.Services;

/// <summary>
/// 加密后的主密码文件：
///   4 字节魔数 "BZP1" + little-endian int32 长度 + 密文（NCryptEncrypt 的结果）
/// </summary>
internal sealed class SecretStore
{
    private static readonly byte[] Magic = "BZP1"u8.ToArray();

    public bool Exists => File.Exists(AppPaths.SecretFile);

    public void Save(byte[] cipherBytes)
    {
        Directory.CreateDirectory(AppPaths.BaseDir);
        var tempPath = AppPaths.SecretFile + ".tmp";
        try
        {
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(fs))
            {
                writer.Write(Magic);
                writer.Write(cipherBytes.Length);
                writer.Write(cipherBytes);
                writer.Flush();
                fs.Flush(flushToDisk: true);
            }

            File.Move(tempPath, AppPaths.SecretFile, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(tempPath);
            }
            catch
            {
                // 清理临时文件失败不覆盖原始异常
            }

            throw;
        }
    }

    public byte[]? Load()
    {
        if (!Exists)
        {
            return null;
        }

        try
        {
            using var fs = new FileStream(AppPaths.SecretFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(fs);

            var magic = reader.ReadBytes(Magic.Length);
            if (magic.Length != Magic.Length || !magic.AsSpan().SequenceEqual(Magic))
            {
                return null;
            }

            var length = reader.ReadInt32();
            if (length <= 0 || length > 1024 * 1024)
            {
                return null;
            }

            var data = reader.ReadBytes(length);
            return data.Length == length ? data : null;
        }
        catch
        {
            return null;
        }
    }

    public void Delete()
    {
        if (Exists)
        {
            File.Delete(AppPaths.SecretFile);
        }
    }
}