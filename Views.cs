using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace GoblinsOnYourWindows;

// Each creature is its own tiny transparent window, so the rest of the desktop stays clickable.
class SpriteWindow : NativeWindow
{
    static readonly Dictionary<string, IntPtr> handles = new();
    static readonly IntPtr mem = Native.CreateCompatibleDC(IntPtr.Zero);
    readonly Ent e; readonly World w; string shown; Point last; Point grab; Point prev; long prevT; double vx, vy;

    public static Func<Point> Mouse = () => Cursor.Position;   // replaced by the self-test

    public SpriteWindow(Ent e, World w)
    {
        this.e = e; this.w = w;
        bool grabbable = e.Grabbable;
        // LAYERED | TOOLWINDOW | TOPMOST | NOACTIVATE, plus TRANSPARENT (click-through) for everything you can't pick up
        CreateHandle(new CreateParams { Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x80 | 0x8 | 0x8000000 | (grabbable ? 0 : 0x20), Width = 1, Height = 1 });
        Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40);
    }

    static IntPtr batch;
    public static void BeginMoves(int n) => batch = Native.BeginDeferWindowPos(n);
    public static void EndMoves() { if (batch != IntPtr.Zero) Native.EndDeferWindowPos(batch); batch = IntPtr.Zero; }

    // Windows allows a program only so many pictures; start over long before that limit.
    public static void Trim()
    {
        if (Sprites.Cached < 2500) return;
        foreach (var h in handles.Values) Native.DeleteObject(h);
        handles.Clear(); Sprites.Clear();
    }

    public void Sync()
    {
        var (key, bmp) = Sprites.For(e, w.FloorAt(e.X).S);
        var at = new Point((int)Math.Round(e.X - bmp.Width / 2.0 + (e.Lunge > 0 ? e.Face * 6 * w.FloorAt(e.X).S : 0)), (int)Math.Round(e.Y - bmp.Height));
        if (key == shown && at == last) return;
        if (key == shown)   // just moved: join the batch if one is open
        {
            const uint flags = 0x1 | 0x4 | 0x8 | 0x10 | 0x200 | 0x400;
            if (batch != IntPtr.Zero) batch = Native.DeferWindowPos(batch, Handle, IntPtr.Zero, at.X, at.Y, 0, 0, flags);
            else Native.SetWindowPos(Handle, IntPtr.Zero, at.X, at.Y, 0, 0, flags);
            last = at; return;
        }
        if (!handles.TryGetValue(key, out var hb)) handles[key] = hb = bmp.GetHbitmap(Color.FromArgb(0));
        var old = Native.SelectObject(mem, hb);
        var p = new Native.POINT { X = at.X, Y = at.Y }; var sp = new Native.POINT(); var size = bmp.Size;
        var bl = new Native.BLEND { Alpha = 255, Format = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref p, ref size, mem, ref sp, 0, ref bl, 2);
        Native.SelectObject(mem, old);
        shown = key; last = at;
    }

    bool moved;
    void Drop(bool fling)
    {
        if (!e.Dragged) return;
        e.Dragged = false; e.FallFrom = e.Y;
        if (e.K == Kind.Bomb && moved) w.Light(e);
        double max = 1200 * w.FloorAt(e.X).S;
        bool fresh = Environment.TickCount64 - prevT < 80;
        e.VX = fling && fresh ? Math.Clamp(vx, -max, max) : 0; e.VY = fling && fresh ? Math.Clamp(vy, -max, max) : 0;
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x21: m.Result = 3; return;               // never take focus from the user's app
            case 0x201:
                var c = Mouse(); grab = new Point((int)e.X - c.X, (int)e.Y - c.Y); prev = c; prevT = Environment.TickCount64; vx = vy = 0;
                moved = false; e.Dragged = true; if (e.K == Kind.Bomb) e.Life = 0; e.On = e.ClimbTo = e.Ignore = IntPtr.Zero; e.RopeDown = false; e.Work = 0;
                Native.SetCapture(Handle); return;
            case 0x200 when e.Dragged:
                var q = Mouse(); moved |= Math.Abs(q.X + grab.X - e.X) + Math.Abs(q.Y + grab.Y - e.Y) > 12; long t = Environment.TickCount64;
                if (t - prevT >= 12) { vx = (q.X - prev.X) * 1000.0 / (t - prevT); vy = (q.Y - prev.Y) * 1000.0 / (t - prevT); prev = q; prevT = t; }
                e.X = Math.Clamp(q.X + grab.X, w.Left, w.Right); e.Y = Math.Min(q.Y + grab.Y, w.GroundAt(e.X) - 1);
                Sync(); return;
            case 0x202: Drop(e.K is Kind.Goblin or Kind.Bomb); Native.ReleaseCapture(); return;
            case 0x215: Drop(false); break;                // capture lost
        }
        base.WndProc(ref m);
    }
}

class Hud : Form
{
    readonly World w; float s; bool small; Point grab; bool moving; string hover;
    readonly List<(string id, RectangleF r)> hits = new();
    static readonly string[] Tips = { "Minimize a window to drop heroes off it!", "Shake a window sideways to throw heroes off!", "Thieves carry gold. Beat them to get it back!", "Pick up goblins and throw them into a fight!", "Goblins that beat heroes gain levels!" };
    static readonly (Kind k, string name, string tip)[] Shop = {
        (Kind.Goblin, "Goblin", "Mines gold and fights heroes"),
        (Kind.Turret, "Crossbow", "Shoots heroes. Drag it onto a window!"),
        (Kind.Burrow, "Burrow", "Room for 3 more goblins"),
        (Kind.Barracks, "Barracks", "Goblins hit harder (+2)"),
        (Kind.Bomb, "Bomb", "Drag or throw it at heroes. Boom!") };

    public Action ToggleMute = () => { }; public bool Muted;

    public Hud(World w)
    {
        this.w = w; s = (float)w.Main.S; Text = "Goblins on Your Windows"; FormBorderStyle = FormBorderStyle.None; AutoScaleMode = AutoScaleMode.None;
        TopMost = true; ShowInTaskbar = true; DoubleBuffered = true; StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(32, 28, 40);
        Resizes(); Location = new Point(w.Main.R - Width - (int)(16 * s), w.Main.Ground - Height - (int)(90 * s));
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x8000000; return c; } }
    // Dragged onto a monitor with different scaling: redraw at that size, keeping hold of the same spot.
    protected override void OnDpiChanged(DpiChangedEventArgs a)
    {
        a.Cancel = true; float k = a.DeviceDpiNew / 96f / s; s = a.DeviceDpiNew / 96f;
        grab = new Point((int)(grab.X * k), (int)(grab.Y * k)); Resizes(); Invalidate();
    }
    void Resizes() => ClientSize = new Size((int)(290 * s), (int)((small ? 34 : 234) * s));

    protected override void OnPaint(PaintEventArgs a)
    {
        var g = a.Graphics; hits.Clear(); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        using var f = new Font("Segoe UI", 13 * s, FontStyle.Bold, GraphicsUnit.Pixel); using var fs = new Font("Segoe UI", 11.5f * s, GraphicsUnit.Pixel);
        using var btn = new SolidBrush(Color.FromArgb(66, 56, 86)); using var hot = new SolidBrush(Color.FromArgb(98, 80, 130)); using var dim = new SolidBrush(Color.FromArgb(46, 42, 54));
        using var mid = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        void Button(string id, string label, float x, float y, float bw, float bh, bool on = true)
        {
            var r = new RectangleF(x * s, y * s, bw * s, bh * s);
            g.FillRectangle(!on ? dim : hover == id ? hot : btn, r);
            g.DrawString(label, fs, on ? Brushes.White : Brushes.Gray, r, mid);
            hits.Add((id, r));
        }
        g.DrawString($"Gold {w.Gold}", f, Brushes.Gold, 10 * s, 8 * s);
        g.DrawString($"Wave {w.Wave}", f, Brushes.White, 100 * s, 8 * s);
        Button("pause", w.Paused ? "Play" : "Pause", 172, 6, 50, 22);
        Button("small", small ? "+" : "–", 226, 6, 26, 22); Button("quit", "✕", 256, 6, 26, 22);
        if (small) return;
        g.DrawString("Heart", fs, Brushes.White, 10 * s, 38 * s);
        Button("mute", Muted ? "Sound off" : "Sound on", 212, 34, 70, 20);
        g.FillRectangle(Brushes.Black, 50 * s, 41 * s, 152 * s, 10 * s);
        g.FillRectangle(Brushes.Crimson, 50 * s, 41 * s, (float)(152 * s * w.Heart.Hp / w.Heart.MaxHp), 10 * s);
        if (w.Over)
        {
            g.DrawString($"The heart has fallen!\nWave {w.Wave}, {w.Kills} heroes beaten, best wave {w.Best}", f, Brushes.White, new RectangleF(10 * s, 62 * s, 270 * s, 60 * s), mid);
            Button("again", "Play again", 80, 132, 130, 32); return;
        }
        g.DrawString($"Goblins {w.Count(Kind.Goblin)}/{w.Cap}", fs, Brushes.White, 10 * s, 58 * s);
        g.DrawString(w.Peaceful ? "All peaceful" : $"Heroes in {Math.Ceiling(w.NextWave)}s", fs, Brushes.White, 100 * s, 58 * s);
        Button("wave", "Call now", 212, 57, 70, 20);
        for (int i = 0; i < Shop.Length; i++)
            Button(Shop[i].name, $"{Shop[i].name}  {w.Cost(Shop[i].k)}g", 10 + i % 2 * 138, 86 + i / 2 * 38, 134, 34, w.CanBuy(Shop[i].k));
        Button("auto", w.Peaceful ? "Heroes: when called" : "Heroes: automatic", 148, 162, 134, 34);
        var tip = hover == "auto" ? "Choose if heroes come by themselves" : Shop.FirstOrDefault(x => x.name == hover).tip ?? Tips.ElementAtOrDefault((int)(Environment.TickCount64 / 7000 % (Tips.Length + 1))) ?? $"Best wave so far: {w.Best}";
        g.DrawString(tip, fs, Brushes.Silver, 10 * s, 208 * s);
    }
    string At(Point p) => hits.FirstOrDefault(h => h.r.Contains(p)).id;
    protected override void OnMouseDown(MouseEventArgs a)
    {
        var id = At(a.Location);
        if (id == null) { moving = true; grab = a.Location; return; }
        switch (id)
        {
            case "quit": Application.Exit(); return;
            case "pause": w.Paused = !w.Paused; break;
            case "small": int bottom = Bottom; small = !small; Resizes(); Top = bottom - Height; break;
            case "auto": w.Peaceful = !w.Peaceful; break;
            case "mute": ToggleMute(); break;
            case "again": w.Reset(); break;
            case "wave": w.StartWave(); break;
            default: w.Buy(Shop.First(x => x.name == id).k); break;
        }
        Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs a)
    {
        if (moving) { Location = new Point(Left + a.X - grab.X, Top + a.Y - grab.Y); return; }
        var h = At(a.Location); if (h != hover) { hover = h; Invalidate(); }
    }
    protected override void OnMouseUp(MouseEventArgs a) => moving = false;
    protected override void OnMouseLeave(EventArgs a) { hover = null; Invalidate(); }
}
