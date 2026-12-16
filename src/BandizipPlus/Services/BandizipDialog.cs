using System.Diagnostics;
using System.Text;
using BandizipPlus.Native;

namespace BandizipPlus.Services;

/// <summary>
/// Bandizip 主密码对话框的识别与填充。
/// 逆向结果（Build 94496）：对话框为 MFC 标准 #32770 窗口，属于 Bandizip.exe 进程，
/// 主密码输入框控件 ID 为 0x5ba，确认按钮为 IDOK(1)。
/// </summary>
internal static class BandizipDialog
{
    public const int EditControlId = 0x5ba;
    private const int IdOk = 1;

    public static bool IsMasterPasswordDialog(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero || !NativeMethods.IsWindow(hWnd) || !NativeMethods.IsWindowVisible(hWnd))
        {
            return false;
        }

        if (!IsDialogClass(hWnd))
        {
            return false;
        }

        if (!IsBandizipProcess(hWnd))
        {
            return false;
        }

        return FindEdit(hWnd) != IntPtr.Zero;
    }

    public static bool IsDialogClass(IntPtr hWnd)
    {
        var sb = new StringBuilder(32);
        NativeMethods.GetClassName(hWnd, sb, sb.Capacity);
        return sb.ToString() == "#32770";
    }

    public static bool IsBandizipProcess(IntPtr hWnd)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hWnd, out var pid);
            if (pid == 0)
            {
                return false;
            }

            using var process = Process.GetProcessById((int)pid);
            return string.Equals(process.ProcessName, "Bandizip", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool FillAndConfirm(IntPtr hDlg, string password)
    {
        if (!NativeMethods.IsWindow(hDlg))
        {
            return false;
        }

        var hEdit = FindEdit(hDlg);
        var hOk = FindOkButton(hDlg);
        if (hEdit == IntPtr.Zero || hOk == IntPtr.Zero)
        {
            return false;
        }

        var result = NativeMethods.SendMessage(hEdit, NativeMethods.WmSetText, IntPtr.Zero, password);
        if (result == IntPtr.Zero)
        {
            return false;
        }

        // BM_CLICK 走消息队列，等一下再点，给 Bandizip 处理控件文本变更的机会
        NativeMethods.PostMessage(hOk, NativeMethods.BmClick, IntPtr.Zero, IntPtr.Zero);
        return true;
    }

    private static IntPtr FindEdit(IntPtr hDlg)
    {
        var h = NativeMethods.GetDlgItem(hDlg, EditControlId);
        if (h != IntPtr.Zero)
        {
            return h;
        }

        var found = IntPtr.Zero;
        NativeMethods.EnumChildWindows(hDlg, (child, _) =>
        {
            if (NativeMethods.GetDlgCtrlID(child) == EditControlId)
            {
                found = child;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    private static IntPtr FindOkButton(IntPtr hDlg)
    {
        var h = NativeMethods.GetDlgItem(hDlg, IdOk);
        if (h != IntPtr.Zero)
        {
            return h;
        }

        var found = IntPtr.Zero;
        NativeMethods.EnumChildWindows(hDlg, (child, _) =>
        {
            var cls = new StringBuilder(32);
            NativeMethods.GetClassName(child, cls, cls.Capacity);
            if (!cls.ToString().Equals("Button", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var text = new StringBuilder(64);
            NativeMethods.GetWindowText(child, text, text.Capacity);
            var normalized = text.ToString().Replace("&", string.Empty).Trim();
            if (normalized == "确定" || normalized.Equals("OK", StringComparison.OrdinalIgnoreCase))
            {
                found = child;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }
}