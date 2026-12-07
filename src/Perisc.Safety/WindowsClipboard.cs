using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety;

/// <summary>
/// Windows 剪贴板的最小封装（平台特定实现）。
/// 直接 P/Invoke user32.dll 而不是引用 WPF/WinForms，是为了让本库保持 net8.0（不绑定 UI 框架）。
/// 非 Windows 上这些入口不存在，调用会抛 <see cref="DllNotFoundException"/>，由 SRT 转成 Internal 返回。
/// </summary>
internal static class WindowsClipboard
{
    private const uint CfUnicodeText = 13;

    public static bool ContainsText()
    {
        if (!Native.OpenClipboard(IntPtr.Zero))
        {
            return false;
        }
        try
        {
            return Native.IsClipboardFormatAvailable(CfUnicodeText);
        }
        finally
        {
            Native.CloseClipboard();
        }
    }

    public static string? GetText()
    {
        if (!Native.OpenClipboard(IntPtr.Zero))
        {
            return null;
        }
        try
        {
            var handle = Native.GetClipboardData(CfUnicodeText);
            if (handle == IntPtr.Zero)
            {
                return null;
            }
            var pointer = Native.GlobalLock(handle);
            if (pointer == IntPtr.Zero)
            {
                return null;
            }
            try
            {
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                Native.GlobalUnlock(handle);
            }
        }
        finally
        {
            Native.CloseClipboard();
        }
    }

    public static void SetText(string text)
    {
        if (!Native.OpenClipboard(IntPtr.Zero))
        {
            throw new InvalidOperationException("无法打开剪贴板。");
        }
        try
        {
            Native.EmptyClipboard();
            var bytes = Encoding.Unicode.GetBytes(text + "\0");
            var handle = Native.GlobalAlloc(Native.GmemMoveable, (nuint)bytes.Length);
            if (handle == IntPtr.Zero)
            {
                throw new InvalidOperationException("剪贴板内存分配失败。");
            }
            var pointer = Native.GlobalLock(handle);
            if (pointer == IntPtr.Zero)
            {
                Native.GlobalFree(handle);
                throw new InvalidOperationException("无法锁定剪贴板内存。");
            }
            try
            {
                Marshal.Copy(bytes, 0, pointer, bytes.Length);
            }
            finally
            {
                Native.GlobalUnlock(handle);
            }
            if (Native.SetClipboardData(CfUnicodeText, handle) == IntPtr.Zero)
            {
                Native.GlobalFree(handle);
                throw new InvalidOperationException("写入剪贴板失败。");
            }
        }
        finally
        {
            Native.CloseClipboard();
        }
    }

    private static class Native
    {
        public const uint GmemMoveable = 0x0002;

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll")]
        public static extern IntPtr GetClipboardData(uint format);

        [DllImport("user32.dll")]
        public static extern IntPtr SetClipboardData(uint format, IntPtr hMem);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GlobalAlloc(uint flags, nuint bytes);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GlobalFree(IntPtr hMem);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalUnlock(IntPtr hMem);
    }
}
