using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TeenGuard.App.Services;

public static class ApplicationIconService
{
    [DllImport(
        "shell32.dll",
        CharSet = CharSet.Unicode,
        ExactSpelling = true)]
    private static extern uint ExtractIconExW(
        string fileName,
        int iconIndex,
        out IntPtr largeIcon,
        out IntPtr smallIcon,
        uint iconCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(
        IntPtr icon);

    public static ImageSource? GetIcon(string filePath)
    {
        IntPtr largeIcon = IntPtr.Zero;
        IntPtr smallIcon = IntPtr.Zero;

        try
        {
            uint count = ExtractIconExW(
                filePath,
                0,
                out largeIcon,
                out smallIcon,
                1);

            if (count == 0 || count == uint.MaxValue)
                return null;

            IntPtr handle = largeIcon != IntPtr.Zero
                ? largeIcon
                : smallIcon;

            if (handle == IntPtr.Zero)
                return null;

            BitmapSource image =
                Imaging.CreateBitmapSourceFromHIcon(
                    handle,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());

            image.Freeze();

            return image;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (largeIcon != IntPtr.Zero)
                DestroyIcon(largeIcon);

            if (smallIcon != IntPtr.Zero &&
                smallIcon != largeIcon)
            {
                DestroyIcon(smallIcon);
            }
        }
    }
}