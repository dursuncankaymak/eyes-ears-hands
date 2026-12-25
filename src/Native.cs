using System.Runtime.InteropServices;
using System.Text;
namespace Eeh;

record Window(IntPtr Handle, string Title, string Program, int X, int Y, int W, int H, bool Minimized);

static unsafe class Native
{
    public struct RECT { public int L, T, R, B; }
    public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] public struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public MOUSEINPUT mi;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }
    delegate bool EnumP(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(EnumP p, IntPtr l);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    public static string ClassOf(IntPtr h) { var s = new StringBuilder(200); GetClassName(h, s, 200); return s.ToString(); }
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("user32")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int cb);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern short VkKeyScan(char c);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, void* v, int n);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern IntPtr CreateDIBSection(IntPtr dc, int* bmi, uint u, out byte* bits, IntPtr s, uint o);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr o);

    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint n);
    [DllImport("user32")] static extern uint MapVirtualKey(uint k, uint kind);
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr m, int kind, out uint x, out uint y);

    /// Old programs that know nothing about display scaling draw themselves small and Windows enlarges them. Below 1, we must enlarge the picture too.
    static double Scale(IntPtr h)
    {
        uint d = GetDpiForWindow(h); if (d == 0 || GetDpiForMonitor(MonitorFromWindow(h, 2), 0, out var m, out _) != 0 || m == 0) return 1;
        return d < m ? d / (double)m : 1;
    }

    public static List<Window> Windows()
    {
        var l = new List<Window>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            int cloaked = 0; DwmGetWindowAttribute(h, 14, &cloaked, 4); // DWMWA_CLOAKED
            if (cloaked != 0) return true;
            var s = new StringBuilder(300); GetWindowText(h, s, 300);
            if (s.Length == 0) return true;
            var r = Rect(h);
            if (r.R - r.L < 2 || r.B - r.T < 2) return true;
            GetWindowThreadProcessId(h, out var pid);
            string name = ""; try { using var s2 = System.Diagnostics.Process.GetProcessById((int)pid); name = s2.ProcessName; } catch { }
            l.Add(new(h, s.ToString(), name, r.L, r.T, r.R - r.L, r.B - r.T, IsIconic(h)));
            return true;
        }, 0);
        return l;
    }

    public static RECT Rect(IntPtr h)
    {
        RECT r; if (DwmGetWindowAttribute(h, 9, &r, sizeof(RECT)) != 0) GetWindowRect(h, out r); // frame without the shadow
        return r;
    }

    /// BGRA picture of the screen. With a window, the window draws itself, even when something covers it.
    public static Shot Capture(int x, int y, int w, int h, IntPtr window = 0)
    {
        var screen = GetDC(0); var dc = CreateCompatibleDC(screen);
        RECT outer = default; int gw = w, gh = h, kx = 0, ky = 0;
        if (window != 0) { GetWindowRect(window, out outer); gw = outer.R - outer.L; gh = outer.B - outer.T; kx = x - outer.L; ky = y - outer.T; }
        int* bmi = stackalloc int[10]; new Span<int>(bmi, 10).Clear();
        bmi[0] = 40; bmi[1] = gw; bmi[2] = -gh; bmi[3] = 1 | (32 << 16);
        var bmp = CreateDIBSection(dc, bmi, 0, out var bits, 0, 0);
        if (bmp == 0) { DeleteDC(dc); ReleaseDC(0, screen); throw L.X("Could not capture the screen"); }
        var old = SelectObject(dc, bmp);
        try
        {
            if (window != 0)
            {
                if (!PrintWindow(window, dc, 2)) throw L.X("The window refused to draw itself (it may be elevated or protected), try --screen");
                double o = Scale(window);
                if (o < 1)
                {
                    int kw = Math.Max(1, (int)(gw * o)), kh = Math.Max(1, (int)(gh * o));
                    var small = System.Windows.Media.Imaging.BitmapSource.Create(kw, kh, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, (IntPtr)bits, gw * gh * 4, gw * 4);
                    var large = new System.Windows.Media.Imaging.TransformedBitmap(small, new System.Windows.Media.ScaleTransform(gw / (double)kw, gh / (double)kh));
                    int bw = Math.Min(gw, large.PixelWidth), bh = Math.Min(gh, large.PixelHeight); var row = new byte[bw * bh * 4];
                    large.CopyPixels(new System.Windows.Int32Rect(0, 0, bw, bh), row, bw * 4, 0);
                    for (int i = 0; i < bh; i++) row.AsSpan(i * bw * 4, bw * 4).CopyTo(new Span<byte>(bits + i * gw * 4, bw * 4));
                }
            }
            else BitBlt(dc, 0, 0, w, h, screen, x, y, 0x00CC0020);
            var p = new byte[w * h * 4];
            for (int i = 0; i < h; i++)
            {
                int sy = i + ky; if (sy < 0 || sy >= gh) continue;
                int n = Math.Min(w, gw - kx); if (n <= 0 || kx < 0) break;
                new Span<byte>(bits + (sy * gw + kx) * 4, n * 4).CopyTo(p.AsSpan(i * w * 4));
            }
            for (int i = 3; i < p.Length; i += 4) p[i] = 255;
            return new(p, w, h, x, y);
        }
        finally { SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); ReleaseDC(0, screen); }
    }

    static void Send(params INPUT[] i)
    {
        if (SendInput((uint)i.Length, i, sizeof(INPUT)) != i.Length) throw L.X("Windows rejected the input (elevated window or lock screen?)");
    }
    static INPUT Mouse(uint f, uint d = 0) => new() { type = 0, mi = new() { flags = f, data = d } };
    static INPUT Key(ushort vk, ushort scan, uint f) => new() { type = 1, ki = new() { vk = vk, scan = scan, flags = f } };

    /// Windows only lets the program that sent the last input change the front window: a mouse move that goes nowhere is enough
    public static bool BringToFront(IntPtr h)
    {
        for (int i = 0; i < 3; i++)
        {
            Send(Mouse(1)); SetForegroundWindow(h); Thread.Sleep(120);
            var front = GetForegroundWindow(); if (front == h || front != 0 && GetWindow(front, 4) == h) return true; // 4: owner, e.g. the program's own "Save as" dialog
        }
        return false;
    }

    public static void Click(int x, int y, string button, int times)
    {
        SetCursorPos(x, y); Thread.Sleep(30);
        uint a = button == "right" ? 8u : button == "middle" ? 0x20u : 2u;
        for (int i = 0; i < times; i++) { Send(Mouse(a)); Thread.Sleep(25); Send(Mouse(a * 2)); Thread.Sleep(60); }
    }
    public static void Drag(int x, int y, int x2, int y2)
    {
        SetCursorPos(x, y); Thread.Sleep(40); Send(Mouse(2));
        try { for (int i = 1; i <= 15; i++) { SetCursorPos(x + (x2 - x) * i / 15, y + (y2 - y) * i / 15); Thread.Sleep(12); } }
        finally { Send(Mouse(4)); }
    }
    public static void Scroll(int steps) => Send(Mouse(0x800, unchecked((uint)(steps * 120))));
    public static void Type(string s)
    {
        foreach (var c in s)
        {
            if (c == '\n') { Send(Key(13, 0, 0), Key(13, 0, 2)); continue; }
            Send(Key(0, c, 4), Key(0, c, 6)); Thread.Sleep(4);
        }
    }

    static readonly Dictionary<string, ushort> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 17, ["shift"] = 16, ["alt"] = 18, ["win"] = 91, ["enter"] = 13, ["esc"] = 27, ["tab"] = 9, ["bosluk"] = 32, ["space"] = 32,
        ["sil"] = 46, ["delete"] = 46, ["geri"] = 8, ["backspace"] = 8, ["yukari"] = 38, ["up"] = 38, ["asagi"] = 40, ["down"] = 40, ["sol"] = 37, ["left"] = 37,
        ["sag"] = 39, ["right"] = 39, ["home"] = 36, ["end"] = 35, ["pgup"] = 33, ["pgdn"] = 34,
    };
    public static List<ushort> ParseKeys(string s)
    {
        var l = new List<ushort>();
        s = s.Trim(); if (s == "+" || s.EndsWith("++")) s = s[..^1] + "plus"; // the plus key itself
        foreach (var p in s.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(p => p == "plus" ? "+" : p))
        {
            if (Names.TryGetValue(p, out var vk)) l.Add(vk);
            else if (p.Length is 2 or 3 && p[0] is 'f' or 'F' && int.TryParse(p[1..], out var f) && f is >= 1 and <= 24) l.Add((ushort)(111 + f));
            else if (p.Length == 1 && VkKeyScan(p[0] is >= 'A' and <= 'Z' ? (char)(p[0] + 32) : p[0]) is var k && k != -1)
            {
                if ((k & 0x100) != 0) l.Add(16); if ((k & 0x600) == 0x600) { l.Add(17); l.Add(18); } // characters that need Shift or AltGr
                l.Add((ushort)(k & 0xff));
            }
            else throw L.X("Unknown key: {0}", p);
        }
        if (l.Count == 0) throw L.X("No key given");
        return l;
    }
    public static void Press(List<ushort> l)
    {
        static uint Extended(ushort v) => v is >= 33 and <= 46 or 91 ? 1u : 0u;
        // Games poll the keyboard once a frame: a hardware scan code and a short hold are required
        static ushort Scan(ushort v) => (ushort)MapVirtualKey(v, 0);
        try { Send([.. l.Select(v => Key(v, Scan(v), Extended(v)))]); Thread.Sleep(45); }
        finally { Send([.. l.AsEnumerable().Reverse().Select(v => Key(v, Scan(v), 2 | Extended(v)))]); }
    }
}
