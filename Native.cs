using System.Runtime.InteropServices;
using System.Text;
namespace GoblinsOnYourWindows;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int r, int n);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, int f);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int t, out uint x, out uint y);
    public static double Scale(Rectangle screen) =>
        GetDpiForMonitor(MonitorFromPoint(new POINT { X = screen.X + screen.Width / 2, Y = screen.Y + screen.Height / 2 }, 2), 0, out uint x, out _) == 0 ? x / 96.0 : 1;
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT p, ref Size s, IntPtr src, ref POINT sp, int key, ref BLEND b, int flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] public static extern IntPtr BeginDeferWindowPos(int n);
    [DllImport("user32.dll")] public static extern IntPtr DeferWindowPos(IntPtr batch, IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] public static extern bool EndDeferWindowPos(IntPtr batch);
    [DllImport("user32.dll")] public static extern IntPtr SetCapture(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();

    const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;

    static string ClassOf(IntPtr h) { var s = new StringBuilder(64); GetClassNameW(h, s, 64); return s.ToString(); }
    static bool Shell(IntPtr h) => ClassOf(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

    // Reads only window positions, never titles or contents.
    // The full scan is slow, so between scans only check whether a known window moved.
    static readonly List<(IntPtr h, RECT r)> seen = new();
    static Dictionary<IntPtr, Plat> lastScan; static long scanAt; static IntPtr lastFront;
    public static Dictionary<IntPtr, Plat> Windows(List<Floor> floors)
    {
        var front = GetForegroundWindow();
        bool stale = lastScan == null || Environment.TickCount64 - scanAt > 200 || front != lastFront;
        for (int i = 0; i < seen.Count && !stale; i++)
            stale = !IsWindowVisible(seen[i].h) || IsIconic(seen[i].h) || DwmGetWindowAttribute(seen[i].h, 9, out RECT r, 16) != 0 || !r.Equals(seen[i].r);
        if (!stale) return lastScan;
        scanAt = Environment.TickCount64; lastFront = front;
        return lastScan = ReadWindows(floors);
    }

    public static Dictionary<IntPtr, Plat> ReadWindows(List<Floor> floors)
    {
        seen.Clear(); var above = new List<RECT>(); var res = new Dictionary<IntPtr, Plat>(); uint me = (uint)Environment.ProcessId;
        EnumWindows((h, _) =>   // front to back
        {
            if (!IsWindowVisible(h) || IsIconic(h) || GetWindowTextLengthW(h) == 0) return true;
            GetWindowThreadProcessId(h, out var pid); if (pid == me) return true;
            long ex = GetWindowLongPtrW(h, -20).ToInt64();
            if ((ex & (WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0) return true;
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (Shell(h) || DwmGetWindowAttribute(h, 9, out RECT r, 16) != 0) return true;
            double s = (floors.FirstOrDefault(f => (r.L + r.R) / 2 < f.R) ?? floors[^1]).S;
            if (r.R - r.L < 120 * s || r.B - r.T < 40 * s) return true;
            // The parts of the top edge that are on some monitor, joined where monitors touch
            var segs = new List<(int A, int B)>();
            foreach (var f in floors)
            {
                int a = Math.Max(r.L, f.L), b = Math.Min(r.R, f.R);
                if (f.Covered || b <= a || r.T <= f.T + 50 * f.S || r.T >= f.Ground - 40 * f.S) continue;
                if (segs.Count > 0 && segs[^1].B == a) segs[^1] = (segs[^1].A, b); else segs.Add((a, b));
            }
            if (!IsZoomed(h) && segs.Count > 0)
            {
                foreach (var o in above)
                    if (o.T < r.T && o.B > r.T)
                        segs = segs.SelectMany(q => new[] { (A: q.A, B: Math.Min(q.B, o.L)), (A: Math.Max(q.A, o.R), B: q.B) }).Where(q => q.B > q.A).ToList();
                segs.RemoveAll(q => q.B - q.A < 30 * s);
                res[h] = new Plat { Id = h, L = r.L, T = r.T, R = r.R, B = r.B, Segs = segs };
            }
            above.Add(r); seen.Add((h, r));
            return true;
        }, IntPtr.Zero);
        return res;
    }

    // Is a full-screen game or video on this monitor? It stays counted while you click around on
    // another monitor, until it closes or you switch to a different window on the same monitor.
    static readonly Dictionary<Rectangle, IntPtr> filling = new();
    public static Func<IntPtr> Front = GetForegroundWindow; public static int Me = Environment.ProcessId;   // replaced by the live test
    public static bool FullscreenApp(Rectangle screen)
    {
        var h = Front();
        GetWindowThreadProcessId(h, out var pid);
        if (pid != Me && Covers(h, screen)) { filling[screen] = h; return true; }
        if (!filling.TryGetValue(screen, out var old)) return false;
        bool replaced = pid != Me && h != old && !Shell(h) && DwmGetWindowAttribute(h, 9, out RECT r, 16) == 0
            && screen.Contains((r.L + r.R) / 2, (r.T + r.B) / 2);
        if (!replaced && IsWindowVisible(old) && !IsIconic(old) && Covers(old, screen)) return true;
        filling.Remove(screen); return false;
    }
    // True for full-screen windows, false for ordinary maximized ones.
    public static bool Covers(IntPtr h, Rectangle screen)
    {
        if (h == IntPtr.Zero || IsZoomed(h) || Shell(h)) return false;
        return DwmGetWindowAttribute(h, 9, out RECT r, 16) == 0 && r.L <= screen.Left && r.T <= screen.Top && r.R >= screen.Right && r.B >= screen.Bottom;
    }
}
