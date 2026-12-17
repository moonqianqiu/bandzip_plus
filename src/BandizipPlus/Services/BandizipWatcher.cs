using System.Windows;
using BandizipPlus.Native;

namespace BandizipPlus.Services;

/// <summary>
/// 通过 SetWinEventHook 监听窗口创建/显示事件，只处理 Bandizip 的主密码对话框。
/// 不轮询；对应窗口的子控件尚未创建时，只针对该窗口做少量短延迟复查。
/// </summary>
internal sealed class BandizipWatcher : IDisposable
{
    private const int MaxDialogCheckAttempts = 15;
    private const int DialogCheckDelayMs = 80;

    private readonly UnlockCoordinator _coordinator;
    private readonly NativeMethods.WinEventProc _callback;
    private readonly HashSet<IntPtr> _seen = new();
    private IntPtr _hook;

    public BandizipWatcher(UnlockCoordinator coordinator)
    {
        _coordinator = coordinator;
        _callback = OnWinEvent;
    }

    public bool IsRunning => _hook != IntPtr.Zero;

    public bool Start()
    {
        _hook = NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectCreate,
            NativeMethods.EventObjectShow,
            IntPtr.Zero,
            _callback,
            0,
            0,
            NativeMethods.WineEventOutOfContext | NativeMethods.WineEventSkipOwnProcess);

        if (_hook == IntPtr.Zero)
        {
            Logger.Warn("Watcher failed to install WinEvent hook");
            return false;
        }

        Logger.Info("Watcher started");
        Logger.Debug($"Watcher hook=0x{_hook:X}");
        return true;
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero)
        {
            return;
        }

        // 只关心创建/显示，忽略销毁等其它事件
        if (eventType != NativeMethods.EventObjectCreate && eventType != NativeMethods.EventObjectShow)
        {
            return;
        }

        // 先做极轻量的类名和进程过滤，避免给其它程序的对话框排任务
        if (!BandizipDialog.IsDialogClass(hwnd) || !BandizipDialog.IsBandizipProcess(hwnd))
        {
            return;
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null)
        {
            return;
        }

        dispatcher.BeginInvoke(() => _ = CheckDialogAsync(hwnd));
    }

    private async Task CheckDialogAsync(IntPtr hwnd)
    {
        if (_seen.Contains(hwnd))
        {
            return;
        }

        // 窗口事件到达时子控件可能还没建好，只针对这个窗口做短延迟复查（~1.2 秒上限）
        for (var i = 0; i < MaxDialogCheckAttempts; i++)
        {
            if (!NativeMethods.IsWindow(hwnd))
            {
                break;
            }

            if (BandizipDialog.IsMasterPasswordDialog(hwnd))
            {
                _seen.Add(hwnd);
                Logger.Info("Master password dialog detected");
                Logger.Debug($"Master password dialog hwnd=0x{hwnd:X}");
                try
                {
                    await _coordinator.HandleDialogAsync(hwnd);
                }
                catch (Exception ex)
                {
                    Logger.Error("HandleDialogAsync error: " + ex);
                }

                break;
            }

            await Task.Delay(DialogCheckDelayMs);
        }

        // 顺手清理已销毁窗口的记录
        _seen.RemoveWhere(h => !NativeMethods.IsWindow(h));
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            NativeMethods.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }
    }
}