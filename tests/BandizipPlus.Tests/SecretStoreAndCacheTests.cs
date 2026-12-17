using BandizipPlus.Services;

namespace BandizipPlus.Tests;

internal static class SecretStoreAndCacheTests
{
    public static void Test_SecretStore_RoundTrip()
    {
        var store = new SecretStore();
        File.Delete(AppPaths.SecretFile);
        try
        {
            Assert.False(store.Exists);
            Assert.Equal<byte[]?>(null, store.Load());

            var cipher = new byte[] { 1, 2, 3, 4, 5, 6, 7 };
            store.Save(cipher);
            Assert.True(store.Exists);
            var loaded = store.Load();
            Assert.NotNull(loaded);
            Assert.Equal(cipher.Length, loaded!.Length);
            for (var i = 0; i < cipher.Length; i++)
            {
                Assert.Equal(cipher[i], loaded[i]);
            }
        }
        finally
        {
            File.Delete(AppPaths.SecretFile);
        }
    }

    public static void Test_SecretStore_RejectsCorruptedFiles()
    {
        var store = new SecretStore();
        try
        {
            File.WriteAllBytes(AppPaths.SecretFile, Array.Empty<byte>());
            Assert.Equal<byte[]?>(null, store.Load());

            File.WriteAllBytes(AppPaths.SecretFile, new byte[] { (byte)'B', (byte)'Z', (byte)'P', (byte)'2', 1, 0, 0, 0, 9 });
            Assert.Equal<byte[]?>(null, store.Load());

            // 声明长度 1MB+1 必须被拒绝
            using (var fs = File.Create(AppPaths.SecretFile))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write("BZP1"u8.ToArray());
                bw.Write(1024 * 1024 + 1);
            }

            Assert.Equal<byte[]?>(null, store.Load());

            // 声明长度超过实际数据
            using (var fs = File.Create(AppPaths.SecretFile))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write("BZP1"u8.ToArray());
                bw.Write(100);
                bw.Write(new byte[10]);
            }

            Assert.Equal<byte[]?>(null, store.Load());
        }
        finally
        {
            File.Delete(AppPaths.SecretFile);
        }
    }

    public static void Test_MasterPasswordCache_BasicBehavior()
    {
        var cache = new MasterPasswordCache();
        Assert.False(cache.TryGet(out _));

        cache.Set("secret", TimeSpan.FromMinutes(1));
        Assert.True(cache.TryGet(out var value));
        Assert.Equal("secret", value);

        cache.Clear();
        Assert.False(cache.TryGet(out _));

        cache.Set("secret", TimeSpan.Zero);
        Assert.False(cache.TryGet(out _));

        cache.Set("secret", TimeSpan.FromMilliseconds(40));
        Thread.Sleep(90);
        Assert.False(cache.TryGet(out _), "expired entry must not be returned");
        cache.Clear();
    }
}