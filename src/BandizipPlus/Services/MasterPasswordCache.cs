namespace BandizipPlus.Services;

/// <summary>内存中的主密码短期缓存，超时即失效；锁屏/注销时外部会调用 Clear。</summary>
internal sealed class MasterPasswordCache
{
    private readonly object _gate = new();
    private string? _password;
    private long _expiresTick;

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
            // 使用单调时钟，避免用户修改系统时间后延长免 Hello 缓存
            _expiresTick = Environment.TickCount64 + (long)ttl.TotalMilliseconds;
        }
    }

    public bool TryGet(out string? password)
    {
        lock (_gate)
        {
            if (_password != null && Environment.TickCount64 < _expiresTick)
            {
                password = _password;
                return true;
            }

            Reset();
            password = null;
            return false;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            Reset();
        }
    }

    private void Reset()
    {
        _password = null;
        _expiresTick = 0;
    }
}