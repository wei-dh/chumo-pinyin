using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

// Apply a backdrop to our own HWND only. Older Windows versions may ignore
// accent policies. WPF still renders an independent tint and opaque text.
internal static class DesktopGlass
{
    [StructLayout(LayoutKind.Sequential)]
    struct Accent { public int State, Flags, Gradient, Animation; }
    [StructLayout(LayoutKind.Sequential)]
    struct Data { public int Attribute; public IntPtr Pointer; public int Size; }

    [DllImport("user32.dll")]
    static extern int SetWindowCompositionAttribute(IntPtr window, ref Data data);
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int width, int height);
    [DllImport("user32.dll")]
    static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    public static void NoActivate(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);
        HwndSource.FromHwnd(hwnd).AddHook(KeepEditorActive);
    }

    static IntPtr KeepEditorActive(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message == 0x0021) // WM_MOUSEACTIVATE
        {
            handled = true;
            return new IntPtr(3); // MA_NOACTIVATE: deliver the click without taking focus
        }
        return IntPtr.Zero;
    }

    public static void Position(Window window, Point caret)
    {
        // WPF does not attach a hidden Window to its visual tree until Show.
        // Use its native presentation source for the first placement.
        var handle = new WindowInteropHelper(window).EnsureHandle();
        var scale = HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
        var area = Forms.Screen.FromPoint(new System.Drawing.Point((int)caret.X, (int)caret.Y)).WorkingArea;
        window.Left = caret.X * scale.M11;
        window.Top = caret.Y * scale.M22 + 5;
        if (!window.IsVisible) window.Show();
        window.UpdateLayout();
        window.Left = Math.Max(area.Left * scale.M11, Math.Min(caret.X * scale.M11 - 9,
            area.Right * scale.M11 - window.ActualWidth));
        double below = caret.Y * scale.M22 + 5;
        window.Top = below + window.ActualHeight <= area.Bottom * scale.M22
            ? below : Math.Max(area.Top * scale.M22, below - window.ActualHeight - 36);
    }

    public static void Apply(Window window, int effect, bool dark)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var accent = new Accent {
            State = effect == 2 ? 4 : effect == 1 ? 3 : 0,
            Gradient = effect == 2 ? (dark ? 0x40271C18 : 0x40FFFFFF) : 0
        };
        var data = new Data { Attribute = 19, Size = Marshal.SizeOf(typeof(Accent)) };
        data.Pointer = Marshal.AllocHGlobal(data.Size);
        try
        {
            Marshal.StructureToPtr(accent, data.Pointer, false);
            if (SetWindowCompositionAttribute(hwnd, ref data) == 0 && effect == 2)
                Apply(window, 1, dark);
        }
        catch (EntryPointNotFoundException) { }
        finally { Marshal.FreeHGlobal(data.Pointer); }
    }

    public static void Round(Window window)
    {
        var source = PresentationSource.FromVisual(window);
        if (source == null || window.ActualHeight < 1) return;
        Matrix scale = source.CompositionTarget.TransformToDevice;
        int width = (int)Math.Round(window.ActualWidth * scale.M11);
        int height = (int)Math.Round(window.ActualHeight * scale.M22);
        int diameter = (int)Math.Round(28 * scale.M11);
        var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter);
        // Windows owns a region after a successful SetWindowRgn.
        if (region != IntPtr.Zero && SetWindowRgn(new WindowInteropHelper(window).Handle, region, true) == 0)
            DeleteObject(region);
    }

    public static void KeepVisible(Window window)
    {
        var area = Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).WorkingArea;
        var scale = PresentationSource.FromVisual(window).CompositionTarget.TransformFromDevice;
        window.Left = Math.Max(area.Left * scale.M11, Math.Min(window.Left, area.Right * scale.M11 - window.ActualWidth));
        window.Top = Math.Max(area.Top * scale.M22, Math.Min(window.Top, area.Bottom * scale.M22 - window.ActualHeight));
    }
}
