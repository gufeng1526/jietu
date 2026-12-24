using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace Jietu;

internal static class WindowPicker
{
    private delegate bool Visit(IntPtr hwnd, IntPtr param);
    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(Visit visit, IntPtr param);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] internal static extern int DwmFlush();

    // 在遮罩出现前按前后顺序记录窗口，匹配已经定格的画面。
    internal static List<Rect> Snapshot(System.Drawing.Rectangle screen)
    {
        var windows = new List<Rect>();
        var name = new StringBuilder(128);
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || GetWindowThreadProcessId(hwnd, out var pid) == 0 ||
                pid == Environment.ProcessId || !GetWindowRect(hwnd, out var r) ||
                r.Right <= r.Left || r.Bottom <= r.Top ||
                (DwmGetWindowAttribute(hwnd, 14, out var cloaked, sizeof(int)) == 0 && cloaked != 0)) return true;
            if (GetClassName(hwnd, name, name.Capacity) == 0 ||
                name.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "tooltips_class32") return true;
            var visible = Rect.Intersect(new Rect(r.Left - screen.Left, r.Top - screen.Top,
                r.Right - r.Left, r.Bottom - r.Top), new Rect(0, 0, screen.Width, screen.Height));
            if (visible.Width >= 3 && visible.Height >= 3) windows.Add(visible);
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    internal static Rect Hit(IEnumerable<Rect> windows, Point point, Size view, Size pixels)
    {
        double sx = view.Width / pixels.Width, sy = view.Height / pixels.Height;
        foreach (var window in windows)
        {
            var rect = Rect.Intersect(new Rect(window.X * sx, window.Y * sy,
                window.Width * sx, window.Height * sy), new Rect(view));
            if (rect.Width >= 3 && rect.Height >= 3 && rect.Contains(point)) return rect;
        }
        return Rect.Empty;
    }
}
