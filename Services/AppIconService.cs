using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VajraPulse.Services;

/// <summary>
/// Resolves shell icons for launch slots. Works for executable paths, shortcuts,
/// and packaged apps addressed through their AppUserModelId.
/// </summary>
public sealed class AppIconService
{
    private const int IconPixelSize = 32;
    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? GetIcon(AppLaunchSlotSettings? slot)
    {
        if (slot == null) return null;
        string? parsingName = slot.TargetKind switch
        {
            AppLaunchTargetKind.AppUserModelId => string.IsNullOrWhiteSpace(slot.AppUserModelId)
                ? null
                : @"shell:AppsFolder\" + slot.AppUserModelId,
            _ => string.IsNullOrWhiteSpace(slot.TargetPath) ? null : slot.TargetPath
        };
        if (parsingName == null) return null;

        string key = $"{slot.TargetKind}|{parsingName}";
        if (_cache.TryGetValue(key, out ImageSource? cached)) return cached;

        ImageSource? icon = Load(parsingName);
        _cache[key] = icon;
        return icon;
    }

    private static ImageSource? Load(string parsingName)
    {
        IntPtr bitmap = IntPtr.Zero;
        try
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out IShellItemImageFactory factory);
            try
            {
                factory.GetImage(new NativeSize { Width = IconPixelSize, Height = IconPixelSize },
                    ShellItemImageFlags.IconOnly | ShellItemImageFlags.BiggerSizeOk, out bitmap);
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }

            if (bitmap == IntPtr.Zero) return null;
            BitmapSource source = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is COMException or FileNotFoundException or DirectoryNotFoundException
            or ArgumentException or UnauthorizedAccessException or NotSupportedException or InvalidCastException)
        {
            return null;
        }
        finally
        {
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string path,
        IntPtr bindContext,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory shellItem);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Width;
        public int Height;
    }

    [Flags]
    private enum ShellItemImageFlags
    {
        BiggerSizeOk = 0x1,
        IconOnly = 0x4
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, ShellItemImageFlags flags, out IntPtr bitmap);
    }
}
