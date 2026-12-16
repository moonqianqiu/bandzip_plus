using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

#pragma warning disable WPF0001 // ThemeMode 仍是 .NET 10 WPF Fluent 主题的实验性 API

namespace BandizipPlus.Services;

internal static class ThemeManager
{
    public const string System = "System";
    public const string Light = "Light";
    public const string Dark = "Dark";

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static string Normalize(string? value)
    {
        return value is Light or Dark or System ? value : System;
    }

    public static void Apply(string? value)
    {
        var mode = Normalize(value);
        if (Application.Current == null)
        {
            return;
        }

        Application.Current.ThemeMode = mode switch
        {
            Light => ThemeMode.Light,
            Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
    }

    public static bool IsDarkEffective(string? value)
    {
        var mode = Normalize(value);
        if (mode == Dark)
        {
            return true;
        }

        if (mode == Light)
        {
            return false;
        }

        using var key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int useLightTheme && useLightTheme == 0;
    }

    /// <summary>让原生标题栏跟随当前外观（深色主题下避免白标题栏）。</summary>
    public static void ApplyWindowChrome(Window window, string? value)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var dark = IsDarkEffective(value) ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref dark, sizeof(int));
        }
    }
}