using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace LiteCapture
{
    // 윈도우 기능 호출 모음
    static class Native
    {
        public static readonly bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int L, T, R, B; public Rectangle ToRect() { return Rectangle.FromLTRB(L, T, R, B); } }
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT { public int dx, dy; public int mouseData; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct INPUT { public uint type; public MOUSEINPUT mi; }

        delegate bool EnumProc(IntPtr h, IntPtr l);

        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();

        // 모니터마다 배율이 달라도 실제 픽셀 그대로 캡처되도록
        public static void InitDpi()
        {
            if (!IsWindows) return;
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }   // 모니터별 인식 v2 (윈도우 10 1703부터)
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-3))) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }

        public static float ScaleOf(IntPtr h)
        {
            if (IsWindows)
                try { int d = GetDpiForWindow(h); if (d > 0) return d / 96f; } catch { }
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return Math.Max(1f, g.DpiX / 96f); } catch { return 1f; }
        }

        // 모든 모니터를 합친 화면 (왼쪽·위쪽 모니터는 음수 좌표)
        public static Rectangle VirtualScreen
        {
            get
            {
                if (IsWindows) return new Rectangle(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
                return System.Windows.Forms.SystemInformation.VirtualScreen;
            }
        }

        public static void WaitPaint() { try { if (IsWindows) DwmFlush(); } catch { } }

        public static bool KeyDown(int vk) { return IsWindows && (GetAsyncKeyState(vk) & 0x8000) != 0; }

        public static bool Wheel(int delta)
        {
            INPUT[] a = new INPUT[1];
            a[0].type = 0;
            a[0].mi.mouseData = delta;
            a[0].mi.dwFlags = 0x0800;   // MOUSEEVENTF_WHEEL
            return SendInput(1, a, Marshal.SizeOf(typeof(INPUT))) == 1;
        }

        public static IntPtr RootAt(Point p)
        {
            POINT q; q.X = p.X; q.Y = p.Y;
            return GetAncestor(WindowFromPoint(q), 2);
        }

        public class Win { public IntPtr H; public Rectangle R; }

        // 지금 보이는 창 목록 (위에 있는 창부터). 이 앱의 창은 뺌
        public static List<Win> TopWindows()
        {
            List<Win> list = new List<Win>();
            if (!IsWindows) return list;
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                try
                {
                    if (!IsWindowVisible(h) || IsIconic(h)) return true;
                    uint pid; GetWindowThreadProcessId(h, out pid);
                    if (pid == me) return true;
                    int cloaked;
                    if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;   // 다른 데스크톱·숨은 앱
                    if ((GetWindowLong(h, -20) & 0x20) != 0) return true;                                // 클릭이 통과하는 덮개 창
                    RECT r;
                    if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) GetWindowRect(h, out r);
                    Rectangle q = r.ToRect();
                    if (q.Width < 24 || q.Height < 24) return true;
                    Win w = new Win(); w.H = h; w.R = q;
                    list.Add(w);
                }
                catch { }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        // 창 안에서 그 위치를 담은 가장 작은 내용 창 (웹페이지·문서 본문 영역)
        public static Rectangle ContentAt(Win top, Point p, int minW, int minH)
        {
            Rectangle best = top.R;
            long area = long.MaxValue;
            EnumProc f = delegate (IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                Rectangle c = ClientOnScreen(h);
                if (c.Width < minW || c.Height < minH || !c.Contains(p)) return true;
                c.Intersect(top.R);
                long a = (long)c.Width * c.Height;
                if (a < area) { area = a; best = c; }
                return true;
            };
            f(top.H, IntPtr.Zero);
            EnumChildWindows(top.H, f, IntPtr.Zero);
            return best;
        }

        static Rectangle ClientOnScreen(IntPtr h)
        {
            RECT r; POINT o; o.X = 0; o.Y = 0;
            if (!GetClientRect(h, out r) || !ClientToScreen(h, ref o)) return Rectangle.Empty;
            return new Rectangle(o.X, o.Y, r.R, r.B);
        }
    }
}
