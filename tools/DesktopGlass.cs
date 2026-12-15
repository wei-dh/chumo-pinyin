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
