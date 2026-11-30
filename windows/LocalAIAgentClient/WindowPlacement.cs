using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LocalAIAgentClient
{
    internal sealed partial class WindowPlacement
    {
        private static string FilePath => Path.Combine(DesktopApp.Root, "window.json");

        [StructLayout(LayoutKind.Sequential)]
        private struct Placement
        {
            public int length, flags, show;
            public System.Drawing.Point min, max;
            public int left, top, right, bottom;
        }

        [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr hwnd, ref Placement placement);
        [DllImport("user32.dll")] private static extern bool SetWindowPlacement(IntPtr hwnd, ref Placement placement);
        private const int Normal = 1, Minimized = 2, Maximized = 3, RestoreToMaximized = 2;

        internal static WindowPlacement Capture(IntPtr hwnd)
        {
            var p = new Placement { length = Marshal.SizeOf(typeof(Placement)) };
            if (!GetWindowPlacement(hwnd, ref p)) return null;
            return new WindowPlacement { left = p.left, top = p.top, right = p.right, bottom = p.bottom,
                maximized = p.show == Maximized || (p.show == Minimized && (p.flags & RestoreToMaximized) != 0) };
        }

        internal void Save() => ClientState.Save(FilePath, this);

        internal static void Restore(IntPtr hwnd)
        {
            var saved = ClientState.Read<WindowPlacement>(FilePath);
            if (saved == null) return;
            foreach (var screen in Screen.AllScreens) {
                if (!saved.CaptionReachable(screen.Bounds, screen.WorkingArea)) continue;
                var p = new Placement { length = Marshal.SizeOf(typeof(Placement)), left = saved.left, top = saved.top,
                    right = saved.right, bottom = saved.bottom, show = saved.maximized ? Maximized : Normal };
                SetWindowPlacement(hwnd, ref p);
                return;
            }
        }
    }
}
