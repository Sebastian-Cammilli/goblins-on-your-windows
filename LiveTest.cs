using System.Reflection;
using System.Runtime.InteropServices;
namespace GoblinsOnYourWindows;

// Sends clicks straight to the game's own windows (your mouse is not touched): GoblinsOnYourWindows.exe --livetest
static class LiveTest
{
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, int m, IntPtr w, IntPtr l);

    public static int Run(World w)
    {
        int bad = 0; var log = new List<string>();
        void Check(string n, bool ok) { log.Add((ok ? "PASS " : "FAIL ") + n); if (!ok) bad++; }
        w.SetPlats(new()); w.NextWave = 1e9; w.Step(.001);

        var gob = w.Ents.First(e => e.K == Kind.Goblin); var v = new SpriteWindow(gob, w); v.Sync();
        var at = new Point((int)gob.X, (int)gob.Y - 20); SpriteWindow.Mouse = () => at;
        SendMessageW(v.Handle, 0x201, 1, 0);
        Check("clicking a goblin picks it up", gob.Dragged);
        double x = gob.X, y = gob.Y;
        for (int i = 0; i < 6; i++) { Thread.Sleep(16); at.Offset(20, -30); SendMessageW(v.Handle, 0x200, 1, 0); }
        Check("goblin follows the mouse", Math.Abs(gob.X - x - 120) < 2 && Math.Abs(gob.Y - y + 180) < 2);
        SendMessageW(v.Handle, 0x202, 0, 0);
        Check("letting go throws it", !gob.Dragged && gob.VX > 0 && gob.VY < 0);
        for (int i = 0; i < 200; i++) w.Step(.03);
        Check("thrown goblin lands", gob.On == World.Ground); v.DestroyHandle();

        var hud = new Hud(w); hud.Show(); hud.Refresh();
        void Click(string id)
        {
            hud.Refresh();
            var hits = (List<(string id, RectangleF r)>)typeof(Hud).GetField("hits", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(hud);
            var r = hits.First(h => h.id == id).r; int l = (int)(r.X + r.Width / 2) | (int)(r.Y + r.Height / 2) << 16;
            SendMessageW(hud.Handle, 0x201, 1, l); SendMessageW(hud.Handle, 0x202, 0, l);
        }
        int low = hud.Bottom, tall = hud.Height; w.Offer = new() { Perk.Picks, Perk.Feet, Perk.Skin }; hud.Fit();
        Check("rewards open upwards", hud.Bottom == low && hud.Height > tall);
        Click("pause"); Check("other buttons still work beside rewards", w.Paused); Click("pause");
        Click("perk1"); Check("reward button takes that reward", w.Perks[(int)Perk.Feet] == 1 && w.Offer.Count == 0 && hud.Height == tall && hud.Bottom == low);
        bool muted = false; hud.ToggleMute = () => muted = !muted;
        foreach (var (k, name) in new[] { (Kind.Goblin, "Goblin"), (Kind.Turret, "Crossbow"), (Kind.Burrow, "Burrow"), (Kind.Barracks, "Barracks"), (Kind.Bomb, "Bomb"), (Kind.Spikes, "Spikes") })
        {
            w.Gold = 1000; int n = w.Count(k), cost = w.Cost(k); Click(name);
            Check($"{name} button buys one", w.Count(k) == n + 1 && w.Gold == 1000 - cost);
        }
        w.Step(.001); var bomb = w.Ents.First(e => e.K == Kind.Bomb); var bv = new SpriteWindow(bomb, w); bv.Sync();
        at = new Point((int)bomb.X, (int)bomb.Y); SendMessageW(bv.Handle, 0x201, 1, 0); SendMessageW(bv.Handle, 0x202, 0, 0);
        Check("just clicking a bomb doesn't light it", bomb.Life <= 0);
        SendMessageW(bv.Handle, 0x201, 1, 0); at.Offset(60, -60); SendMessageW(bv.Handle, 0x200, 1, 0); SendMessageW(bv.Handle, 0x202, 0, 0);
        Check("throwing a bomb lights it", bomb.Life > 0); bv.DestroyHandle();
        Click("auto"); Check("heroes-when-called button", w.Peaceful); Click("auto");
        Click("pause"); Check("pause button", w.Paused); Click("pause"); Check("play button", !w.Paused);
        int full = hud.Height; Click("small"); Check("shrink button", hud.Height < full); Click("small"); Check("expand button", hud.Height == full);
        Click("mute"); Check("sound button", muted);
        int wave = w.Wave; Click("wave"); Check("call-now button", w.Wave == wave + 1);
        w.Over = true; Click("again"); Check("play-again button", !w.Over && w.Wave == 0);
        foreach (var f in w.Floors.Append(w.Main))
        {
            hud.Location = new Point((f.L + f.R) / 2, (f.T + f.Ground) / 2); Application.DoEvents();
            Check($"panel is the right size at {f.S * 100:F0}% scaling", hud.ClientSize.Width == (int)(290 * (float)f.S));
        }
        hud.Hide();

        // Near-invisible windows, so nothing flashes on screen
        var screen = Screen.PrimaryScreen.Bounds;
        using (var f = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Opacity = .01, ShowInTaskbar = false })
        { f.Bounds = screen; f.Show(); f.Bounds = screen; Check("full-screen app is detected", Native.Covers(f.Handle, screen));
            // Pretend other windows are in front, without really switching away from what the user is doing
            using var other = new Form { StartPosition = FormStartPosition.Manual, Opacity = .01, ShowInTaskbar = false, Size = new Size(300, 200) };
            var front = f.Handle; Native.Front = () => front; Native.Me = -1;
            Check("game gives way to a full-screen app", Native.FullscreenApp(screen));
            var side = Screen.AllScreens.FirstOrDefault(s => !s.Primary);
            if (side != null)
            {
                other.Location = new Point(side.Bounds.X + 200, side.Bounds.Y + 200); other.Show(); front = other.Handle;
                Check("still gives way while you use the other monitor", Native.FullscreenApp(screen) && !Native.FullscreenApp(side.Bounds));
            }
            other.Location = new Point(screen.X + 200, screen.Y + 200); other.Show(); front = other.Handle;
            Check("comes back when you switch window on that monitor", !Native.FullscreenApp(screen));
            front = f.Handle; Native.FullscreenApp(screen); front = IntPtr.Zero; f.Hide();
            Check("comes back when the full-screen app closes", !Native.FullscreenApp(screen)); }
        using (var f = new Form { StartPosition = FormStartPosition.Manual, Location = screen.Location, Opacity = .01, ShowInTaskbar = false })
        { f.Show(); f.WindowState = FormWindowState.Maximized; Check("maximized window is not treated as full-screen", !Native.Covers(f.Handle, screen)); }

        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "livetest.txt"), log);
        return bad;
    }
}
