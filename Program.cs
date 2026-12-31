using System.Diagnostics;
using System.Text.Json;
namespace GoblinsOnYourWindows;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 1 && args[0] == "--selftest") return SelfTest.Run(args[1]);
        ApplicationConfiguration.Initialize();
        using var once = new Mutex(true, "GoblinsOnYourWindows", out bool first);
        if (!first) return 0;

        var w = new World(new Random());
        void Area()
        {
            // Start from the main monitor and add each one that sits beside those already in use.
            // Monitors stacked above or below are left out: the dungeon is one long strip.
            Floor Make(Screen s) => new(s.Bounds.Left, s.WorkingArea.Top, s.Bounds.Right, s.WorkingArea.Bottom, Native.Scale(s.Bounds)) { Covered = Native.FullscreenApp(s.Bounds) };
            var main = Make(Screen.PrimaryScreen); var use = new List<Floor> { main };
            var rest = Screen.AllScreens.Where(s => !s.Primary).ToList();
            for (Screen s; (s = rest.FirstOrDefault(s => s.Bounds.Right == use[0].L || s.Bounds.Left == use[^1].R)) != null; rest.Remove(s))
                if (s.Bounds.Right == use[0].L) use.Insert(0, Make(s)); else use.Add(Make(s));
            w.SetFloors(use, main);
        }
        Area(); w.SetPlats(Native.Windows(w.Floors)); w.Reset();
        if (args.Contains("--livetest")) return LiveTest.Run(w);
        // Developer aid: --draw out.png  -> a sample scene with pretend windows, drawn without showing anything
        if (args.Length > 1 && args[0] == "--draw")
        {
            int L = w.Main.R - 1500, G = w.Main.Ground;
            w.SetPlats(new() { [1] = new Plat { Id = 1, L = L, T = G - 420, R = L + 700, B = G, Segs = { (L, L + 700) } } });
            w.Gold = 900; w.NextWave = 23; foreach (var k in new[] { Kind.Turret, Kind.Barracks, Kind.Burrow, Kind.Bomb, Kind.Spikes }) w.Buy(k);
            w.Step(.01); w.Wave = 7; int n = 0;
            foreach (var k in new[] { Kind.Knight, Kind.Thief, Kind.Archer, Kind.Cleric, Kind.Boss })
            { var e = w.SpawnHero(k, 60, 0); e.Chute = false; e.X = L + 80 + 130 * n++; e.Y = G - 422; e.On = IntPtr.Zero; e.FallFrom = e.Y; }
            foreach (var e in w.Ents) if (e.K == Kind.Spikes) { e.X = L + 600; e.Y = G - 422; e.On = IntPtr.Zero; }
            for (int i = 0; i < 20; i++) w.Step(.03);
            w.Offer = new() { Perk.Heart, Perk.Falls, Perk.Crossbows };
            using var panel = new Hud(w); panel.Fit(); _ = panel.Handle; Snap(w, panel, args[1], "drawn"); return 0;
        }
        var hud = new Hud(w); var views = new Dictionary<Ent, SpriteWindow>();
        var clock = Stopwatch.StartNew(); double last = 0, hudT = 0, areaT = 0; bool hidden = false;

        var cost = new double[4]; int ticks = 0; double mark = 0;
        void Lap(int i) { double n = clock.Elapsed.TotalMilliseconds; if (i >= 0) cost[i] += n - mark; mark = n; }
        // Progress is kept next to the program where possible. Developer snapshots never touch it.
        bool dev = args.Contains("--snap"); string file = SaveFile(AppContext.BaseDirectory); var sounds = new Sounds();
        if (!dev && File.Exists(file))
            try { var s = JsonSerializer.Deserialize<World.Save>(File.ReadAllText(file)); w.Load(s); sounds.Muted = s.Muted; }
            catch (Exception) { File.Copy(file, file + ".broken", true); w.Reset(); }
        void Save()
        {
            if (dev) return;
            var s = w.ToSave(); s.Muted = sounds.Muted;
            try { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(s)); File.Move(file + ".tmp", file, true); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
        if (dev) sounds.Muted = true;
        w.Sound = sounds.Play; hud.Muted = sounds.Muted;
        hud.ToggleMute = () => { hud.Muted = sounds.Muted = !sounds.Muted; Save(); };
        double saveT = 10;

        // Developer aid: --snap out.png seconds  -> draws only the game (not your desktop) to a file, then quits
        int si = Array.IndexOf(args, "--snap");

        if (si >= 0) { w.Gold = 500; w.Buy(Kind.Turret); w.Buy(Kind.Barracks); w.Buy(Kind.Burrow); w.Buy(Kind.Bomb); w.Buy(Kind.Spikes); for (int i = 0; i < 8; i++) w.StartWave(); w.Offer = new() { Perk.Picks, Perk.Falls, Perk.Heart }; }
        var timer = new System.Windows.Forms.Timer { Interval = 15 };
        timer.Tick += (_, _) =>
        {
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(.05, now - last); last = now;
            if (now > areaT) { areaT = now + .3; Area(); }
            bool full = w.FloorAt(w.Heart.X).Covered;   // the heart's monitor is busy: pause until it's free
            if (now > saveT) { saveT = now + 10; Save(); }
            if (full != hidden)
            {
                hidden = full;
                if (full) { foreach (var v in views.Values) v.DestroyHandle(); views.Clear(); }
            }
            bool showHud = !hidden && !w.FloorAt(hud.Left + hud.Width / 2).Covered;
            if (hud.Visible != showHud) hud.Visible = showHud;
            if (hidden) return;
            ticks++; Lap(-1);
            w.SetPlats(Native.Windows(w.Floors), dt); Lap(0);
            w.Step(dt); Lap(1);
            if (ticks % 2 == 0) return;   // rules run at 60 Hz, drawing at 30 Hz
            foreach (var d in views.Keys.Where(k => k.Dead).ToList()) { views[d].DestroyHandle(); views.Remove(d); }
            SpriteWindow.Trim();
            SpriteWindow.BeginMoves(w.Ents.Count);
            foreach (var e in w.Ents)
            {
                if (e.Dead) continue;
                if (w.FloorAt(e.X).Covered && !e.Dragged) { if (views.Remove(e, out var gone)) gone.DestroyHandle(); continue; }
                if (!views.TryGetValue(e, out var v)) views[e] = v = new SpriteWindow(e, w);
                v.Sync();
            }
            SpriteWindow.EndMoves();
            Lap(2);
            if (now > hudT) { hudT = now + .2; hud.Fit(); hud.Invalidate(); }
            if (si >= 0 && now > double.Parse(args[si + 2]) - .3) foreach (var b in w.Ents) if (b.K == Kind.Bomb && b.Life <= 0) b.Life = .1;
            if (si >= 0 && now > double.Parse(args[si + 2])) { Snap(w, hud, args[si + 1], $"ticks/s={ticks / now:F0} ms per tick: windows={cost[0] / ticks:F2} rules={cost[1] / ticks:F2} sprites={cost[2] / ticks:F2}"); Application.Exit(); }
        };
        if (dev) { w.Step(.001); int n = 0; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Level = 2 * n++; }
        hud.Show(); timer.Start();
        hud.FormClosed += (_, _) => Application.Exit();
        Application.Run();
        Save();
        return 0;
    }

    // Next to the program, or in the user's app data if that folder is read-only (such as Program Files).
    public static string SaveFile(string dir)
    {
        try { using (File.Create(Path.Combine(dir, "save.json.check"), 1, FileOptions.DeleteOnClose)) { } }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GoblinsOnYourWindows");
        }
        return Path.Combine(dir, "save.json");
    }

    static void Snap(World w, Hud hud, string path, string timing)
    {
        int top = w.Floors.Min(f => f.T);
        using var b = new Bitmap(w.Right - w.Left, w.Floors.Max(f => f.Ground) - top); using var g = Graphics.FromImage(b);
        foreach (var f in w.Floors) g.FillRectangle(f == w.Main ? Brushes.SteelBlue : Brushes.SlateGray, f.L - w.Left, f.T - top, f.R - f.L, f.Ground - f.T);
        foreach (var p in w.Plats.Values) foreach (var s in p.Segs) g.FillRectangle(Brushes.White, s.A - w.Left, p.T - top, s.B - s.A, 6);
        foreach (var e in w.Ents) { var (_, i) = Sprites.For(e, w.FloorAt(e.X).S); g.DrawImageUnscaled(i, (int)(e.X - i.Width / 2 - w.Left), (int)(e.Y - i.Height - top)); }
        using var h = new Bitmap(hud.Width, hud.Height); hud.DrawToBitmap(h, new Rectangle(Point.Empty, hud.Size)); g.DrawImageUnscaled(h, hud.Left - w.Left, hud.Top - top);
        b.Save(path);
        File.WriteAllText(path + ".txt", $"cpu={Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds:F1}s ents={w.Ents.Count} plats={w.Plats.Count} gold={w.Gold} wave={w.Wave}\n{timing}");
    }
}
