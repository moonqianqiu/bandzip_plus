namespace BandizipPlus.Services;

/// <summary>内存中的主密码短期缓存，超时即失效；锁屏/注销时外部会调用 Clear。</summary>
internal sealed class MasterPasswordCache
{
    private readonly object _gate = new();
    private string? _password;
    private DateTime _expiresUtc;

    public void Set(string password, TimeSpan ttl)
    {
        if (ttl <= TimeSpan.Zero)
        {
            Clear();
            return;
        }

        lock (_gate)
        {
            _password = password;
            _expiresUtc = DateTime.UtcNow + ttl;
        }
    }

    public bool TryGet(out string? password)
    {
        lock (_gate)
        {
            if (_password != null && DateTime.UtcNow < _expiresUtc)
            {
                password = _password;
                return true;
            }

            _password = null;
            password = null;
            return false;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _password = null;
            _expiresUtc = DateTime.MinValue;
        }
    }
}