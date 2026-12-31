namespace GoblinsOnYourWindows;

// Runs the rules against pretend windows: GoblinsOnYourWindows.exe --selftest rules|idle|buying|dual (independent, run them together)
static class SelfTest
{
    static Dictionary<IntPtr, Plat> Wins(params (int id, int l, int t, int r)[] a) =>
        a.ToDictionary(x => (IntPtr)x.id, x => new Plat { Id = x.id, L = x.l, T = x.t, R = x.r, B = 900, Segs = { (x.l, x.r) } });

    static World Make(int seed, Dictionary<IntPtr, Plat> p, bool dual = false)
    {
        var w = new World(new Random(seed)); var main = new Floor(0, 0, 1920, 1040, 1);
        w.SetFloors(dual ? new() { new Floor(-2560, 91, 0, 700, 1.5), main } : new() { main }, main);
        w.SetPlats(p); w.Reset(); w.Step(.001); return w;
    }

    public static int Run(string part)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int bad = 0; var log = new List<string>();
        void Check(string n, bool ok) { log.Add((ok ? "PASS " : "FAIL ") + n); if (!ok) bad++; }
        var two = Wins((1, 200, 400, 800), (2, 1100, 600, 1700));

        if (part == "rules") Rules(Check, two); else Balance(Check, log, two, part != "idle", part == "dual", watch);
        log.Add($"INFO {part} took {watch.Elapsed.TotalSeconds:F1}s");
        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, $"selftest-{part}.txt"), log);
        return bad;
    }

    static void Rules(Action<string, bool> Check, Dictionary<IntPtr, Plat> two)
    {
        // Riding, then the window vanishing under a hero
        var w = Make(1, two); w.NextWave = 1e9;
        var h = w.SpawnHero(Kind.Knight, 100, 0); h.X = 500; h.Y = 395; h.On = IntPtr.Zero; h.Chute = false; h.FallFrom = 395;
        for (int i = 0; i < 5; i++) w.Step(.033);
        Check("hero lands on window", h.On == (IntPtr)1 && h.Hp == 100);
        double x = h.X; w.SetPlats(Wins((1, 260, 300, 860), (2, 1100, 600, 1700)));
        Check("hero rides moved window", h.X == x + 60 && h.Y == 300);
        w.SetPlats(Wins((2, 1100, 600, 1700))); for (int i = 0; i < 40; i++) w.Step(.033);
        Check("minimizing window hurts hero", h.On == World.Ground && h.Hp < 60);

        // Heroes left alone climb down safely and reach the heart
        w = Make(2, two); w.NextWave = 1e9; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Dead = true; w.Gold = 100;
        h = w.SpawnHero(Kind.Knight, 100, 0); h.X = 500; h.Y = 390; h.On = IntPtr.Zero; h.Chute = false; h.FallFrom = 390;
        for (int i = 0; i < 1500 && w.Heart.Hp == 100; i++) w.Step(.033);
        Check("hero climbs down unhurt and hits heart", h.Hp == 100 && w.Heart.Hp < 100);

        // Goblins fetch gold from windows
        w = Make(3, two); w.NextWave = 1e9; bool up = false;
        for (int i = 0; i < 3600; i++) { w.Step(.033); up |= w.Ents.Any(e => e.K == Kind.Goblin && e.On == (IntPtr)1 || e.K == Kind.Goblin && e.On == (IntPtr)2); }
        Check($"goblins climb windows and earn gold ({w.Gold} after 2 min)", up && w.Gold > 60);

        // Shaking a window
        w = Make(4, two); w.NextWave = 1e9;
        Ent On1(Kind k) { var e = w.SpawnHero(k, 100, 0); e.X = 500; e.Y = 395; e.On = IntPtr.Zero; e.Chute = false; e.FallFrom = 395; return e; }
        h = On1(Kind.Knight); var boss = On1(Kind.Boss);
        for (int i = 0; i < 5; i++) w.Step(.016);
        for (int i = 1; i <= 10; i++) { w.SetPlats(Wins((1, 200 + 5 * i, 400, 800 + 5 * i), (2, 1100, 600, 1700)), .016); w.Step(.016); }
        Check("moving a window gently keeps heroes on", h.On == (IntPtr)1);
        for (int i = 1; i <= 6; i++) { w.SetPlats(Wins((1, 250 + 50 * i, 400, 850 + 50 * i), (2, 1100, 600, 1700)), .016); w.Step(.016); }
        Check("shaking throws knights but not bosses", h.On != (IntPtr)1 && boss.On == (IntPtr)1);
        for (int i = 0; i < 100; i++) w.Step(.016);
        Check("thrown knight is hurt", h.Hp < 100);

        // Thief takes gold; killing it returns the gold
        w = Make(5, two); w.NextWave = 1e9; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Dead = true;
        w.Gold = 100; h = w.SpawnHero(Kind.Thief, 10, 0); h.Chute = false; h.X = w.Heart.X + 100; h.Y = w.GroundAt(h.X); h.On = World.Ground;
        for (int i = 0; i < 200 && h.Carry == 0; i++) w.Step(.033);
        Check("thief steals gold", h.Carry == 10 && w.Gold == 90);
        var tur = w.Buy(Kind.Turret); int left = w.Gold;
        for (int i = 0; i < 300 && !h.Dead; i++) w.Step(.033);
        Check("beating the thief returns it", w.Kills == 1 && w.Gold == left + 14);

        // Archer hits from a distance
        w = Make(6, two); w.NextWave = 1e9; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Dead = true; w.Gold = 100;
        h = w.SpawnHero(Kind.Archer, 100, 0); h.Chute = false; h.X = w.Heart.X + 300; h.Y = w.GroundAt(h.X); h.On = World.Ground;
        for (int i = 0; i < 300 && w.Heart.Hp == 100; i++) w.Step(.033);
        Check("archer shoots the heart from range", w.Heart.Hp < 100 && Math.Abs(h.X - w.Heart.X) > 150);

        // Two monitors with floors at different heights: 0..1920 ends at 1040, the left one ends higher, at 700
        foreach (int from in new[] { -2000, 1800 })
        {
            w = Make(8, new(), true); w.NextWave = 1e9; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Dead = true; w.Gold = 100;
            w.Heart.X = from < 0 ? 900 : -900; w.Heart.Y = w.GroundAt(w.Heart.X);
            h = w.SpawnHero(Kind.Knight, 100, 0); h.Chute = false; h.X = from; h.Y = w.GroundAt(from); h.On = World.Ground;
            double jump = 0, was = h.Y;
            for (int i = 0; i < 4000 && w.Heart.Hp == 100; i++) { w.Step(.033); jump = Math.Max(jump, Math.Abs(h.Y - was)); was = h.Y; }
            Check($"hero walks {(from < 0 ? "down" : "up")} onto the other monitor, smoothly and unhurt", w.Heart.Hp < 100 && h.Hp == 100 && jump < 15 && Math.Abs(h.Y - w.GroundAt(h.X)) < 1);
        }
        var wide = Wins((3, -1500, 300, -700)); w = Make(9, wide, true); w.NextWave = 1e9;
        foreach (var g in w.Ents) if (g.K == Kind.Gold) g.Dead = true;
        w.goldTimer = 1e9; w.Step(.01);
        var pile = new Ent { K = Kind.Gold, X = -1000, Y = 300, On = (IntPtr)3, Amount = 20 }; w.Ents.Add(pile); int had = w.Gold;
        for (int i = 0; i < 6000 && w.Gold == had; i++) w.Step(.033);
        Check("goblin fetches gold from a window on the other monitor", w.Gold == had + 5);
        var far = w.Ents.First(e => e.K == Kind.Goblin); far.X = -2000; far.Y = 700; far.On = World.Ground;
        w.SetFloors(new() { w.Main }, w.Main); w.SetPlats(new()); for (int i = 0; i < 60; i++) w.Step(.033);
        Check("unplugging a monitor brings creatures back", w.Ents.All(e => e.X >= 0));

        string here = AppContext.BaseDirectory;
        Check("saves next to the program", Program.SaveFile(here) == Path.Combine(here, "save.json"));
        Check("saves in app data if that isn't possible", Program.SaveFile(Path.Combine(here, "no-such-folder")).Contains("GoblinsOnYourWindows"));

        // Bombs, levels, peaceful mode
        w = Make(10, two); w.NextWave = 1e9; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Dead = true; w.Gold = 100;
        w.Buy(Kind.Bomb); w.Step(.01); var bomb = w.Ents.First(e => e.K == Kind.Bomb); for (int i = 0; i < 100; i++) w.Step(.033);
        Check("bomb is safe until thrown", !bomb.Dead);
        Ent Put(Kind k, double at) { var e = w.SpawnHero(k, 100, 0); e.Chute = false; e.X = at; e.Y = 1040; e.On = World.Ground; return e; }
        var near = Put(Kind.Knight, 300); var away = Put(Kind.Knight, 700); var big = Put(Kind.Boss, 340);
        bomb.X = 320; bomb.Y = 1020; bomb.On = IntPtr.Zero; w.Light(bomb); w.Step(.01); w.Step(.01);
        Check("bomb hurts and throws nearby heroes only", bomb.Dead && near.Hp == 80 && near.On == IntPtr.Zero && away.Hp == 100 && big.Hp == 80 && big.On == World.Ground);

        w = Make(11, two); w.NextWave = 1e9; var champ = w.Ents.First(e => e.K == Kind.Goblin);
        foreach (var g in w.Ents) if (g.K == Kind.Goblin && g != champ) g.Dead = true;
        h = Put(Kind.Knight, champ.X + 60); h.Hp = 3; for (int i = 0; i < 200 && !h.Dead; i++) w.Step(.033);
        Check("goblin levels up from a win", champ.Level == 1 && champ.MaxHp == 28);
        var kept = Make(12, two); kept.Load(w.ToSave()); kept.Step(.01);
        Check("levels are saved", kept.Ents.Where(e => e.K == Kind.Goblin).Select(e => e.Level).SequenceEqual(new[] { 1 }));

        w = Make(13, two); w.Peaceful = true; for (int i = 0; i < 9000; i++) w.Step(.033);
        Check("peaceful mode brings no heroes in 5 minutes", w.Wave == 0 && w.Heart.Hp == 100);
        w.StartWave(); bool roped = false; for (int i = 0; i < 9000; i++) { w.Step(.033); roped |= w.Ents.Any(e => e.K == Kind.Rope); }
        Check("ropes appear for climbers and are cleaned up", roped && w.Ents.Count(e => e.K == Kind.Rope) <= w.Ents.Count(e => e.Climbing));

        // Clerics, spikes, rewards, early calls
        w = Make(14, two); w.NextWave = 1e9; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Dead = true;
        near = Put(Kind.Knight, 300); near.Hp = 40; var priest = Put(Kind.Cleric, 200); w.Step(.01); w.Step(.01);
        Check("cleric heals a wounded hero", near.Hp == 60 && priest.Hp == 100);
        for (int i = 0; i < 900; i++) { w.Step(.033); near.Hp = near.MaxHp; w.Heart.Hp = 100; }
        Check("cleric hangs back while others fight", Math.Abs(priest.X - w.Heart.X) is > 100 and < 200);
        near.Dead = true; for (int i = 0; i < 600 && w.Heart.Hp == 100; i++) w.Step(.033);
        Check("a cleric left alone attacks", w.Heart.Hp < 100);

        w = Make(15, two); w.NextWave = 1e9; foreach (var g in w.Ents) if (g.K == Kind.Goblin) g.Dead = true; w.Gold = 100;
        w.Buy(Kind.Spikes); w.Step(.01); var trap = w.Ents.First(e => e.K == Kind.Spikes); trap.X = 500; trap.Y = 395; trap.FallFrom = 395; trap.On = IntPtr.Zero;
        for (int i = 0; i < 10; i++) w.Step(.033);
        near = On1(Kind.Knight); near.X = 470; away = Put(Kind.Knight, 500); for (int i = 0; i < 30; i++) w.Step(.033);
        Check("spikes on a window hurt only heroes on it", trap.On == (IntPtr)1 && near.Hp < 100 && away.Hp == 100);

        w = Make(16, two); w.NextWave = 1e9; w.Peaceful = true; foreach (var g in w.Ents) if (g.K == Kind.Goblin) { g.Hp = 1000; g.MaxHp = 1000; }
        foreach (int at in new[] { 900, 1000 }) Put(Kind.Boss, at).Hp = 1;
        for (int i = 0; i < 600 && w.Kills < 2; i++) w.Step(.033);
        Check("each beaten boss gives a reward", w.Offer.Distinct().Count() == 3 && w.Owed == 1);
        w.Offer = new() { Perk.Heart, Perk.Skin, Perk.Pockets }; w.Heart.Hp = 50; w.Take(Perk.Falls); bool refused = w.Offer.Count == 3;
        w.Take(Perk.Heart); Check("only offered rewards can be taken, then the next is offered", refused && w.Heart.Hp == 130 && w.Offer.Count == 3 && w.Owed == 0);
        w.Offer = new() { Perk.Skin }; w.Take(Perk.Skin); w.Offer = new() { Perk.Picks, Perk.Feet }; w.Gold = 100; w.Buy(Kind.Spikes); w.Gold = 100; w.Buy(Kind.Goblin); w.Step(.01);
        Check("new goblins get earlier rewards", w.Ents.Last(e => e.K == Kind.Goblin).MaxHp == 30);
        var again = Make(17, two); again.Load(System.Text.Json.JsonSerializer.Deserialize<World.Save>(System.Text.Json.JsonSerializer.Serialize(w.ToSave()))); again.Step(.01);
        Check("rewards and spikes are saved", again.Heart.Hp == 130 && again.Perks.SequenceEqual(w.Perks) && again.Offer.SequenceEqual(w.Offer) && again.Count(Kind.Spikes) == 1);
        again.Reset(); Check("a new game starts without rewards", again.Perks.Sum() == 0 && again.Offer.Count == 0 && again.Heart.MaxHp == 100);
        again.Load(System.Text.Json.JsonSerializer.Deserialize<World.Save>("""{"Best":9,"Muted":false,"Peaceful":false,"Playing":true,"Gold":55,"Wave":7,"Kills":3,"NextWave":30,"HeartHp":80,"HeartX":900,"Goblins":2,"Levels":[2,0],"Buildings":[{"K":7,"X":500,"Y":1040}]}"""));
        again.Step(.01); Check("a version 1.0.0 save still loads", again.Wave == 7 && again.Count(Kind.Turret) == 1 && again.Heart.Hp > 79 && again.Ents.Where(e => e.K == Kind.Goblin).Select(e => e.Level).SequenceEqual(new[] { 2, 0 }));
        again.Gold = 0; again.NextWave = 40; again.CallWave(); int paid = again.Gold; again.Peaceful = true; again.CallWave();
        Check("calling early pays, but not in peaceful mode", paid == 10 && again.Gold == 10 && again.Wave == 9);
        Check("the panel announces the right heroes", Hud.Forecast(10) == "Next: 2 knights, 2 thieves, 1 archer, 1 cleric, 1 boss");

        // Save and resume
        w.Gold = 100; w.Buy(Kind.Turret); w.Wave = 7; w.Best = 9; w.Gold = 55; w.Step(.01);
        var back = System.Text.Json.JsonSerializer.Deserialize<World.Save>(System.Text.Json.JsonSerializer.Serialize(w.ToSave()));
        var w2 = Make(7, two); w2.Load(back); w2.Step(.01);
        Check($"saved game resumes (heart {w.Heart.Hp:F2} -> {w2.Heart.Hp:F2}, goblins {w.Count(Kind.Goblin)} -> {w2.Count(Kind.Goblin)})", w2.Wave == 7 && w2.Best == 9 && w2.Gold == 55 && w2.Count(Kind.Turret) == 1 && Math.Abs(w2.Heart.Hp - w.Heart.Hp) < .05 && w2.Count(Kind.Goblin) == w.Count(Kind.Goblin));
    }

    // Whole games of up to 30 simulated minutes; a game still alive then counts as the wave it reached.
    static void Balance(Action<string, bool> Check, List<string> log, Dictionary<IntPtr, Plat> two, bool shop, bool dual, System.Diagnostics.Stopwatch watch)
    {
        var res = new (int wave, bool over, bool cut, int ents)[12];
        Parallel.For(0, res.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, s =>
        {
            var w = Make(100 + s, two, dual); bool cut = false; int most = 0;
            for (int t = 0; t < 60 * 30 * 30 && !w.Over && !cut; t++)
            {
                w.Step(1 / 30.0);
                if (t % 30 != 0) continue;
                cut = watch.Elapsed.TotalSeconds > 50; most = Math.Max(most, w.Ents.Count);
                if (!shop) continue;
                if (w.Offer.Count > 0) w.Take(w.Offer[0]);
                if (w.Count(Kind.Goblin) < w.Cap) w.Buy(Kind.Goblin);
                else w.Buy(new[] { Kind.Turret, Kind.Burrow, Kind.Barracks, Kind.Spikes }.MinBy(w.Cost));
            }
            res[s] = (w.Wave, w.Over, cut, most);
        });
        log.Add("INFO results: " + string.Join(", ", res.OrderBy(r => r.wave).Select(r => $"{r.wave}{(r.over ? "" : "+")}{(r.cut ? " CUT OFF" : "")}")) + $"; most things alive {res.Max(r => r.ents)}");
        int median = res.Select(r => r.wave).Order().ElementAt(6);
        Check("no game was cut off by the time limit", !res.Any(r => r.cut));
        Check(shop ? "buying usually gets past wave 5" : "idle player loses in every game", shop ? median > 5 : res.All(r => r.over));
    }
}
