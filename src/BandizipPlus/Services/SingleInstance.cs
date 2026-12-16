using System.IO.Pipes;

namespace BandizipPlus.Services;

/// <summary>单实例：第二次启动通过命名管道通知已有实例显示设置窗口。</summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\BandizipPlus.SingleInstance";
    private const string PipeName = "BandizipPlus.Pipe";

    private Mutex? _mutex;
    private bool _ownsMutex;

    public event Action? ShowSettingsRequested;

    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        _ownsMutex = createdNew;

        if (createdNew)
        {
            StartPipeServer();
        }
        else
        {
            SendShowCommand();
        }

        return createdNew;
    }

    private void StartPipeServer()
    {
        Task.Run(async () =>
        {
            while (true)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync().ConfigureAwait(false);
                    using var reader = new StreamReader(server);
                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (string.Equals(line, "show", StringComparison.OrdinalIgnoreCase))
                    {
                        ShowSettingsRequested?.Invoke();
                    }
                }
                catch
                {
                    await Task.Delay(300).ConfigureAwait(false);
                }
            }
        });
    }

    private static void SendShowCommand()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1500);
            using var writer = new StreamWriter(client);
            writer.WriteLine("show");
            writer.Flush();
        }
        catch
        {
            // 已有实例可能正在退出，忽略
        }
    }

    public void Dispose()
    {
        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch
            {
                // 忽略
            }
        }

        _mutex?.Dispose();
    }
}