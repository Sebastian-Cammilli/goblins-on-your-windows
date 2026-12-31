namespace GoblinsOnYourWindows;

// A window whose top edge can be walked on. Segs are the parts of that edge not hidden by other windows.
public class Plat
{
    public IntPtr Id; public int L, T, R, B; public double Speed;
    public List<(int A, int B)> Segs = new();
    public (int A, int B)? SegAt(double x)
    {
        foreach (var s in Segs) if (x >= s.A - 2 && x <= s.B + 2) return s;
        return null;
    }
}

// One monitor. Its Ground is the bottom of the usable screen; S is its display scaling.
public record Floor(int L, int T, int R, int Ground, double S)
{
    public bool Covered;              // a full-screen app is hiding it
}

public enum Kind { Goblin, Knight, Boss, Thief, Archer, Heart, Gold, Turret, Barracks, Burrow, Bolt, Text, Bomb, Boom, Poof, Rope, Cleric, Spikes }   // saved as numbers: only add at the end

// Rewards for beating a boss. Each can be taken more than once.
public enum Perk { Picks, Pockets, Feet, Skin, Crossbows, Heart, Bombs, Falls }

public class Ent
{
    public Kind K; public double X, Y, VX, VY;
    public IntPtr On;                 // platform stood on; Zero = in the air
    public IntPtr Ignore;             // platform being dropped through
    public double Hp = 1, MaxHp = 1, Cool, Work, Anim, FallFrom, Life;
    public int Face = 1, Carry, Amount, Level, Xp;
    public double Lunge; public Ent Rope;
    public bool Moving, Dragged, Chute, Dead;
    public IntPtr ClimbTo; public double ClimbOff; public bool RopeDown; public IntPtr RopeFrom;
    public Ent Target; public double WanderX; public string Text;
    public bool Hostile => K is Kind.Knight or Kind.Boss or Kind.Thief or Kind.Archer or Kind.Cleric;
    public bool Building => K is Kind.Heart or Kind.Turret or Kind.Barracks or Kind.Burrow or Kind.Spikes;
    public bool Grabbable => K is Kind.Goblin or Kind.Bomb || Building;
    public bool Climbing => ClimbTo != IntPtr.Zero || RopeDown;
}

// All game rules. Knows nothing about Win32 or drawing, so it can be tested headlessly.
public class World
{
    public static readonly IntPtr Ground = new(-1);
    public const int GoblinCost = 20, TurretCost = 45, BarracksCost = 60, BurrowCost = 35, SpikesCost = 30;

    public readonly List<Ent> Ents = new();
    public Dictionary<IntPtr, Plat> Plats = new();
    public int Left, Right, Gold, Wave, Kills, Best;
    double S = 1;                     // scaling of the monitor being worked on right now; see Use
    public List<Floor> Floors = new(); public Floor Main;
    public double NextWave, goldTimer, reviveTimer;
    public bool Over, Paused, Peaceful;   // Peaceful: heroes only come when called
    public Ent Heart;
    public int[] Perks = new int[Enum.GetValues<Perk>().Length];
    public List<Perk> Offer = new();  // rewards to choose from right now
    public int Owed;                  // further rewards waiting behind this one
    public Action<string> Sound = _ => { };
    readonly Random rnd;
    readonly List<Ent> spawn = new();

    public World(Random r) { rnd = r; }

    // Floors must sit side by side, left to right.
    public void SetFloors(List<Floor> f, Floor main) { Floors = f; Main = main; Left = f[0].L; Right = f[^1].R; S = main.S; }
    public Floor FloorAt(double x) => Floors.FirstOrDefault(f => x < f.R) ?? Floors[^1];
    public int GroundAt(double x) => FloorAt(x).Ground;
    void Use(double x) => S = FloorAt(x).S;

    public void Reset()
    {
        foreach (var e in Ents) e.Dead = true;
        spawn.Clear();
        Gold = 30; Wave = 0; Kills = 0; NextWave = 45; goldTimer = 0; reviveTimer = 0; Over = false; Paused = false;
        Array.Clear(Perks); Offer.Clear(); Owed = 0;
        double cx = (Main.L + Main.R) / 2.0; Use(cx);
        Heart = Add(Kind.Heart, cx, GroundAt(cx), 100);
        for (int i = 0; i < 3; i++) NewGoblin(cx + (i - 1) * 60 * S);
        for (int i = 0; i < 3; i++) SpawnGold();
    }

    Ent Add(Kind k, double x, double y, double hp)
    {
        var e = new Ent { K = k, X = x, Y = y, FallFrom = y, Hp = hp, MaxHp = hp, WanderX = x };
        if (y >= GroundAt(x)) e.On = Ground;
        spawn.Add(e);
        return e;
    }
    void NewGoblin(double x) => SetLevel(Add(Kind.Goblin, x, GroundAt(x) - 40 * S, 20), 0);
    void Popup(string t, Ent at) { var e = Add(Kind.Text, at.X, at.Y - 45 * S, 1); e.Text = t; e.Life = 1.1; }

    IEnumerable<Ent> All => Ents.Concat(spawn).Where(e => !e.Dead);
    public int Count(Kind k) => All.Count(e => e.K == k);
    public int Cap => 5 + 3 * Count(Kind.Burrow);
    public double GoblinDamage => 4 + 2 * Count(Kind.Barracks);

    // Each building costs 35% more than the last of its kind.
    public int Cost(Kind k) => k == Kind.Goblin ? GoblinCost : k == Kind.Bomb ? 12 + Wave
        : (int)((k == Kind.Turret ? TurretCost : k == Kind.Barracks ? BarracksCost : k == Kind.Spikes ? SpikesCost : BurrowCost) * Math.Pow(1.35, Count(k)));
    public bool CanBuy(Kind k) => !Over && Gold >= Cost(k) && (k != Kind.Goblin || Count(Kind.Goblin) < Cap);
    public bool Buy(Kind k)
    {
        if (!CanBuy(k)) return false;
        Gold -= Cost(k); Sound("buy");
        Use(Heart.X);
        if (k == Kind.Goblin) NewGoblin(Heart.X);
        else { double x = Math.Clamp(Heart.X + (rnd.NextDouble() - .5) * 500 * S, Left + 40 * S, Right - 40 * S); Add(k, x, GroundAt(x) - 120 * S, 1); }
        return true;
    }

    int Has(Perk p) => Perks[(int)p];
    void MakeOffer() => Offer = Enum.GetValues<Perk>().OrderBy(_ => rnd.Next()).Take(3).ToList();
    public void Take(Perk p)
    {
        if (!Offer.Contains(p)) return;
        Perks[(int)p]++; Offer.Clear(); Sound("level");
        if (p == Perk.Skin) foreach (var g in All.Where(e => e.K == Kind.Goblin)) { g.MaxHp += 10; g.Hp += 10; }
        if (p == Perk.Heart) { Heart.MaxHp += 30; Heart.Hp = Heart.MaxHp; }
        if (Owed > 0) { Owed--; MakeOffer(); }
    }

    // Call whenever the real windows change; anything standing on a window rides along with it.
    // Yank it sideways fast enough and heroes are thrown off (bosses are too heavy, goblins hold on).
    public void SetPlats(Dictionary<IntPtr, Plat> now, double dt = 0)
    {
        if (ReferenceEquals(now, Plats)) { foreach (var p in now.Values) p.Speed *= .7; return; }
        foreach (var p in now.Values)
            if (dt > 0 && Plats.TryGetValue(p.Id, out var old) && p.R - p.L == old.R - old.L) p.Speed = old.Speed * .6 + (p.L - old.L) / dt * .4;
        foreach (var e in Ents)
            if (e.On != IntPtr.Zero && e.On != Ground && !e.Dragged && Plats.TryGetValue(e.On, out var a) && now.TryGetValue(e.On, out var b))
            {
                Use(e.X); e.X += b.L - a.L; e.WanderX += b.L - a.L; e.Y = b.T;
                if (e.Hostile && e.K != Kind.Boss && !Paused && Math.Abs(b.Speed) > 1400 * S)
                { e.Ignore = e.On; Fall(e); e.VX = Math.Clamp(b.Speed * .4, -900 * S, 900 * S); e.VY = -250 * S; Sound("throw"); }
            }
        Plats = now;
    }

    public void Step(double dt)
    {
        Ents.AddRange(spawn); spawn.Clear();
        Ents.RemoveAll(e => e.Dead);
        if (Paused) return;
        if (!Over)
        {
            if (!Peaceful) NextWave -= dt;
            if (NextWave <= 0) StartWave();
            if (!Ents.Any(e => e.Hostile)) foreach (var e in Ents) if (e.K is Kind.Heart or Kind.Goblin) e.Hp = Math.Min(e.MaxHp, e.Hp + dt);   // heal in quiet moments
            goldTimer -= dt;
            if (goldTimer <= 0) { goldTimer = 5; if (Count(Kind.Gold) < 4 + 3 * Floors.Count) SpawnGold(); }
            if (Count(Kind.Goblin) == 0 && Gold < GoblinCost)
            { reviveTimer += dt; if (reviveTimer > 10) { reviveTimer = 0; NewGoblin(Heart.X); } }
        }
        foreach (var e in Ents.ToArray())
        {
            if (e.Dead) continue;
            Use(e.X); e.Anim += dt; e.Cool -= dt; e.Moving = false;
            if (e.K == Kind.Text) { e.Y -= 30 * S * dt; e.Life -= dt; if (e.Life <= 0) e.Dead = true; continue; }
            if (e.K is Kind.Boom or Kind.Poof) { e.Life -= dt; if (e.Life <= 0) e.Dead = true; continue; }
            if (e.K == Kind.Rope) continue;
            if (e.K == Kind.Bolt) { StepBolt(e, dt); continue; }
            e.Lunge -= dt;
            if (e.Dragged) { e.FallFrom = e.Y; continue; }
            Physics(e, dt);
            if (Over) continue;
            if (e.K == Kind.Goblin) Goblin(e, dt);
            else if (e.Hostile) Hero(e, dt);
            else if (e.K == Kind.Turret) Turret(e);
            else if (e.K == Kind.Spikes && e.Cool <= 0)
            {
                var on = Ents.Where(h => h.Hostile && !h.Dead && Reach(e, h, 24)).ToList();
                if (on.Count > 0) e.Cool = 1;
                foreach (var h in on) Hurt(h, SpikeDamage);
            }
            else if (e.K == Kind.Bomb && e.Life > 0)
            {
                e.Life -= dt;
                if (e.Life <= 0 || Ents.Any(h => h.Hostile && !h.Dead && Dist(e, h) < 32 * S)) Explode(e);
            }
        }
        foreach (var e in Ents) if (e.Climbing || e.Rope != null) HangRope(e);
    }

    // ---- physics ----
    bool Supported(Ent e) => e.On == Ground || (Plats.TryGetValue(e.On, out var p) && p.SegAt(e.X) != null);

    void Physics(Ent e, double dt)
    {
        e.X = Math.Clamp(e.X, Left + 8 * S, Right - 8 * S);
        if (e.Climbing) return;
        if (e.On != IntPtr.Zero)
        {
            if (Supported(e))
            {
                // Climb up or slide down the step where one monitor's floor meets the next.
                if (e.On == Ground) { double gap = GroundAt(e.X) - e.Y, step = 220 * S * dt; e.Y += Math.Clamp(gap, -step, step); }
                return;
            }
            e.On = IntPtr.Zero; e.FallFrom = e.Y; e.VY = 0;
        }
        double y0 = e.Y;
        if (e.Chute) e.VY = 110 * S; else e.VY = Math.Min(e.VY + 1500 * S * dt, 1600 * S);
        e.X += e.VX * dt; e.Y += e.VY * dt;
        if (e.VY > 0) TryLand(e, y0);
    }

    bool TryLand(Ent e, double y0)
    {
        IntPtr hit = IntPtr.Zero; double best = GroundAt(e.X);
        if (e.K != Kind.Heart)       // the heart only rests on the ground
            foreach (var p in Plats.Values)
                if (p.Id != e.Ignore && p.T >= y0 - 1 && p.T <= e.Y && p.T < best && p.SegAt(e.X) != null) { best = p.T; hit = p.Id; }
        if (hit == IntPtr.Zero) { if (e.Y < best) return false; hit = Ground; }
        e.Y = best; e.On = hit; e.VX = e.VY = 0; e.Ignore = IntPtr.Zero;
        double drop = (e.Y - e.FallFrom) / S;
        if (e.Hostile && !e.Chute && !e.RopeDown && drop > 90) { Hurt(e, Math.Round(drop / 14 * (1 + .5 * Has(Perk.Falls)))); Sound("fall"); }
        e.Chute = false; e.RopeDown = false; e.WanderX = e.X;
        return true;
    }

    // The rope a climber is using; purely for show.
    void HangRope(Ent e)
    {
        if (e.Dead || !e.Climbing || !Plats.TryGetValue(e.RopeDown ? e.RopeFrom : e.ClimbTo, out var p)) { if (e.Rope != null) e.Rope.Dead = true; e.Rope = null; return; }
        Use(e.X);
        e.Rope ??= Add(Kind.Rope, e.X, e.Y, 1);
        int step = (int)(16 * S), len = (int)((e.RopeDown ? e.Y : GroundAt(e.X)) - p.T) / step * step;   // whole steps keep the number of pictures small
        e.Rope.Amount = Math.Max(step, len); e.Rope.X = e.X; e.Rope.Y = p.T + e.Rope.Amount;
    }

    // Bombs are lit when the player lets go of them.
    public void Light(Ent bomb) => bomb.Life = 1.5;
    public double BombDamage => Math.Round(20 * Math.Pow(1.12, Wave) * (1 + .4 * Has(Perk.Bombs)));
    public double SpikeDamage => 4 + Wave / 2;
    void Explode(Ent bomb)
    {
        bomb.Dead = true; Sound("boom");
        Add(Kind.Boom, bomb.X, bomb.Y + 30 * S, 1).Life = .35;
        foreach (var h in Ents.Where(h => h.Hostile && !h.Dead && Dist(bomb, h) < 120 * S * (1 + .3 * Has(Perk.Bombs))).ToList())
        {
            Hurt(h, BombDamage);
            if (h.Dead || h.K == Kind.Boss) continue;
            h.Chute = false; h.Y -= 2; Fall(h); h.VX = (h.X < bomb.X ? -1 : 1) * 260 * S; h.VY = -420 * S;
        }
    }

    void Fall(Ent e) { e.ClimbTo = IntPtr.Zero; e.RopeDown = false; e.On = IntPtr.Zero; e.VY = 0; e.FallFrom = e.Y; }

    // Walk, climb or drop towards a spot. True once there.
    bool MoveTo(Ent e, double tx, IntPtr tp, double speed, double dt)
    {
        if (e.ClimbTo != IntPtr.Zero)
        {
            if (!Plats.TryGetValue(e.ClimbTo, out var c) || c.SegAt(c.L + e.ClimbOff) == null) { Fall(e); return false; }
            e.X = c.L + e.ClimbOff; e.Y -= 130 * S * dt; e.Moving = true;
            if (e.Y <= c.T) { e.Y = c.T; e.On = c.Id; e.ClimbTo = IntPtr.Zero; }
            return false;
        }
        if (e.RopeDown)
        {
            if (!Plats.ContainsKey(e.RopeFrom)) { Fall(e); return false; }
            double y0 = e.Y; e.Y += 70 * S * dt; e.Moving = true; TryLand(e, y0);
            return false;
        }
        if (e.On == IntPtr.Zero) return false;
        if (e.On == tp) return Walk(e, tx, speed, dt);
        if (e.On == Ground)
        {
            if (!Plats.TryGetValue(tp, out var p) || p.SegAt(tx) is not { } s) return false;
            double inset = Math.Min(10 * S, (s.B - s.A) / 2.0);
            double a = s.A + inset, b = s.B - inset, edge = Math.Abs(a - e.X) < Math.Abs(b - e.X) ? a : b;
            if (Walk(e, edge, speed, dt)) { e.ClimbTo = tp; e.ClimbOff = edge - p.L; e.On = IntPtr.Zero; }
            return false;
        }
        // On some other window: head for the edge nearest the goal and get off.
        if (Plats[e.On].SegAt(e.X) is not { } seg) return false;
        double off = Math.Abs(seg.A - tx) < Math.Abs(seg.B - tx) ? seg.A : seg.B;
        off = Math.Clamp(off, Left + 12 * S, Right - 12 * S);
        if (Walk(e, off, speed, dt))
        {
            e.Ignore = e.On;
            if (e.Hostile) { e.RopeDown = true; e.RopeFrom = e.On; e.On = IntPtr.Zero; e.Y += 2; }
            else { Fall(e); e.VY = -200 * S; }
        }
        return false;
    }

    bool Walk(Ent e, double tx, double speed, double dt)
    {
        double d = tx - e.X, step = speed * S * dt;
        if (Math.Abs(d) <= Math.Max(step, 2)) { e.X = tx; return true; }
        e.Face = Math.Sign(d); e.Moving = true;
        if (e.On == Ground && Math.Abs(e.Y - GroundAt(e.X)) > 1) return false;   // still on the step
        e.X += e.Face * step;
        return false;
    }

    // ---- behaviour ----
    static double Dist(Ent a, Ent b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    bool Exists(Ent t) => t != null && !t.Dead && t.On != IntPtr.Zero && !t.Dragged;
    bool Reach(Ent a, Ent b, double r) => a.On != IntPtr.Zero && a.On == b.On && Math.Abs(a.X - b.X) < r * S;

    void Goblin(Ent e, double dt)
    {
        double quick = 1 + .2 * Has(Perk.Feet);
        Ent foe = Ents.Where(h => h.Hostile && Exists(h) && (Dist(e, h) < 330 * S || Reach(h, Heart, 60))).MinBy(h => Dist(e, h));
        if (foe != null)
        {
            e.Work = 0;
            if (Reach(e, foe, 26)) { e.Face = foe.X < e.X ? -1 : 1; if (e.Cool <= 0) { e.Cool = .8; e.Lunge = .15; Hurt(foe, GoblinDamage + 1.5 * e.Level, e); } }
            else MoveTo(e, foe.X, foe.On, 105 * quick, dt);
            return;
        }
        if (e.Carry > 0)
        {
            if (Reach(e, Heart, 24)) { Gold += e.Carry; Popup("+" + e.Carry, e); e.Carry = 0; Sound("coin"); }
            else MoveTo(e, Heart.X, Ground, 75 * quick, dt);
            return;
        }
        if (!Exists(e.Target) || e.Target.K != Kind.Gold)
        {
            e.Work = 0;
            e.Target = Ents.Where(g => g.K == Kind.Gold && Exists(g) && Ents.Count(o => o != e && !o.Dead && o.Target == g) < 2).MinBy(g => Dist(e, g));
        }
        if (e.Target != null)
        {
            if (!MoveTo(e, e.Target.X, e.Target.On, 85 * quick, dt)) return;
            e.Work += dt * (1 + .5 * Has(Perk.Picks));
            if (e.Work < 2) return;
            e.Work = 0; e.Carry = Math.Min(5 + 3 * Has(Perk.Pockets), e.Target.Amount); e.Target.Amount -= e.Carry;
            if (e.Target.Amount <= 0) e.Target.Dead = true;
            e.Target = null;
            return;
        }
        if (e.Climbing || e.On != Ground) { MoveTo(e, Heart.X, Ground, 60, dt); return; }
        if (Walk(e, e.WanderX, 40, dt) && rnd.NextDouble() < dt * .5)
            e.WanderX = Math.Clamp(Heart.X + (rnd.NextDouble() - .5) * 500 * S, Left + 20 * S, Right - 20 * S);
    }

    void Hero(Ent e, double dt)
    {
        if (e.K == Kind.Thief) { Thief(e, dt); return; }
        if (e.K == Kind.Archer && e.On != IntPtr.Zero)
        {
            Ent aim = Ents.Where(g => g.K == Kind.Goblin && Exists(g) && Dist(e, g) < 230 * S).MinBy(g => Dist(e, g)) ?? (Dist(e, Heart) < 200 * S ? Heart : null);
            if (aim != null) { e.Face = aim.X < e.X ? -1 : 1; if (e.Cool <= 0) { e.Cool = 1.8; Shoot(e, aim, 2 + Wave / 6); } return; }
        }
        if (e.K == Kind.Cleric)
        {
            if (e.Cool <= 0 && Ents.Where(h => h.Hostile && h != e && h.K != Kind.Cleric && !h.Dead && h.Hp < h.MaxHp && Dist(e, h) < 220 * S).MinBy(h => h.Hp / h.MaxHp) is { } hurt)
            {
                double heal = Math.Min(Math.Ceiling(hurt.MaxHp * (hurt.K == Kind.Boss ? .06 : .2)), hurt.MaxHp - hurt.Hp);
                e.Cool = 2.5; e.Lunge = .15; hurt.Hp += heal; Popup("♥" + Math.Ceiling(heal), hurt); Sound("heal");
            }
            // Hangs back while others do the fighting.
            if (e.On == Ground && Math.Abs(e.X - Heart.X) < 170 * S && Ents.Any(h => h.Hostile && h.K != Kind.Cleric && !h.Dead)) return;
        }
        double dmg = (e.K == Kind.Boss ? 8 : 3) + Wave / 5;
        Ent gob = Ents.Where(g => g.K == Kind.Goblin && Exists(g) && Reach(e, g, 28)).MinBy(g => Dist(e, g));
        Ent hit = gob ?? (Reach(e, Heart, 34) && !Heart.Dragged ? Heart : null);
        if (hit != null)
        {
            e.Face = hit.X < e.X ? -1 : 1;
            if (e.Cool <= 0) { e.Cool = 1; e.Lunge = .15; Hurt(hit, dmg); }
            return;
        }
        MoveTo(e, Heart.X, Ground, e.K == Kind.Boss ? 32 : 48, dt);
    }

    // Grabs gold at the heart and runs for the edge of the screen. Killing it gets the gold back.
    void Thief(Ent e, double dt)
    {
        if (e.Carry == 0)
        {
            if (!Reach(e, Heart, 24)) { MoveTo(e, Heart.X, Ground, 80, dt); return; }
            e.Carry = Math.Min(Gold, 10 + 2 * Wave); Gold -= e.Carry;
            if (e.Carry == 0) { e.Dead = true; return; }
            Popup("-" + e.Carry + " gold", e); Sound("steal");
        }
        double exit = e.X < (Left + Right) / 2.0 ? Left + 10 * S : Right - 10 * S;
        if (MoveTo(e, exit, Ground, 62, dt)) e.Dead = true;
    }

    void Shoot(Ent from, Ent at, int dmg)
    {
        var b = Add(Kind.Bolt, from.X, from.Y - 24 * S, 1);
        b.On = IntPtr.Zero; b.Target = at; b.Life = 2; b.Amount = dmg;
    }

    void Turret(Ent e)
    {
        if (e.On == IntPtr.Zero || e.Cool > 0) return;
        Ent foe = Ents.Where(h => h.Hostile && !h.Dead && Dist(e, h) < 420 * S).MinBy(h => Dist(e, h));
        if (foe == null) return;
        e.Cool = 1.3 / (1 + .25 * Has(Perk.Crossbows)); e.Face = foe.X < e.X ? -1 : 1;
        Shoot(e, foe, 5);
    }

    void StepBolt(Ent e, double dt)
    {
        e.Life -= dt;
        if (e.Life <= 0 || e.Target.Dead) { e.Dead = true; return; }
        double dx = e.Target.X - e.X, dy = e.Target.Y - 18 * S - e.Y, d = Math.Sqrt(dx * dx + dy * dy), step = 620 * S * dt;
        if (d <= step + 6 * S) { Hurt(e.Target, e.Amount); e.Dead = true; return; }
        e.Face = dx < 0 ? -1 : 1; e.X += dx / d * step; e.Y += dy / d * step;
    }

    // Goblins grow stronger with every few heroes they finish off.
    void Reward(Ent g)
    {
        if (g.Level >= 5 || ++g.Xp < g.Level + 1) return;
        g.Xp = 0; SetLevel(g, g.Level + 1); Popup("+Level " + g.Level, g); Sound("level");
    }
    void SetLevel(Ent g, int n) { g.Level = n; g.Hp = g.MaxHp = 20 + 8 * n + 10 * Has(Perk.Skin); }

    void Hurt(Ent e, double dmg, Ent by = null)
    {
        if (e.Dead) return;
        e.Hp -= dmg; Popup("-" + (int)dmg, e); Sound("hit");
        if (e.Hp > 0) return;
        if (e.K == Kind.Heart) { e.Hp = 0; Over = true; Sound("over"); return; }
        e.Dead = true;
        Add(Kind.Poof, e.X, e.Y, 1).Life = .3;
        if (by?.K == Kind.Goblin) Reward(by);
        if (e.Hostile) { int g = (e.K == Kind.Boss ? 40 : 4 + Wave / 2) + e.Carry; Gold += g; Kills++; Sound("kill"); Popup("+" + g + " gold", e); }
        if (e.K == Kind.Boss) { if (Offer.Count == 0) MakeOffer(); else Owed++; }
    }

    // ---- spawning ----
    double RandomX() => Left + 60 * S + rnd.NextDouble() * (Right - Left - 120 * S);

    void SpawnGold()
    {
        // Richer gold appears on windows.
        var segs = Plats.Values.SelectMany(p => p.Segs.Where(s => s.B - s.A > 80 * S).Select(s => (p, s))).ToList();
        if (segs.Count > 0 && rnd.NextDouble() < .65)
        {
            var (p, s) = segs[rnd.Next(segs.Count)]; Use(s.A);
            var g = Add(Kind.Gold, s.A + 20 * S + rnd.NextDouble() * (s.B - s.A - 40 * S), p.T, 1);
            g.On = p.Id; g.Amount = 20;
        }
        else { double x = RandomX(); Add(Kind.Gold, x, GroundAt(x), 1).Amount = 10; }
    }

    // Who comes in a given wave, so the panel can announce it.
    public static List<Kind> Party(int wave)
    {
        var l = new List<Kind>();
        for (int i = 0; i < Math.Min(14, 1 + wave / 2); i++)
            l.Add(wave >= 3 && i % 4 == 1 ? Kind.Thief : wave >= 6 && i % 4 == 2 ? Kind.Archer : wave >= 8 && i % 4 == 3 ? Kind.Cleric : Kind.Knight);
        if (wave % 5 == 0) l.Add(Kind.Boss);
        return l;
    }

    // Calling heroes early pays for the time skipped.
    public int CallBonus => Peaceful ? 0 : (int)(Math.Max(0, NextWave) / 4);
    public void CallWave() { if (Over) return; Gold += CallBonus; StartWave(); }

    public void StartWave()
    {
        Wave++; NextWave = 40; Best = Math.Max(Best, Wave); Sound("wave");
        double hp = 10 * Math.Pow(1.15, Wave);
        int i = 0;
        foreach (var k in Party(Wave)) SpawnHero(k, Math.Round(hp * (k == Kind.Boss ? 5 : k == Kind.Knight ? 1 : .7)), k == Kind.Boss ? 0 : i++);
    }

    public Ent SpawnHero(Kind k, double hp, int i)
    {
        Ent e;
        if (rnd.NextDouble() < .55)
        {
            var segs = Plats.Values.SelectMany(p => p.Segs).ToList();
            double x = RandomX();
            if (segs.Count > 0 && rnd.NextDouble() < .7) { var s = segs[rnd.Next(segs.Count)]; x = s.A + rnd.NextDouble() * (s.B - s.A); }
            Use(x); e = Add(k, x, FloorAt(x).T - i * 50 * S, hp); e.Chute = true;
        }
        else { double x = rnd.Next(2) == 0 ? Left + 10 : Right - 10; e = Add(k, x, GroundAt(x), hp); }
        return e;
    }

    // ---- saving ----
    public class Save
    {
        public int Best { get; set; } public bool Muted { get; set; } public bool Peaceful { get; set; } public bool Playing { get; set; }
        public int Gold { get; set; } public int Wave { get; set; } public int Kills { get; set; }
        public double NextWave { get; set; } public double HeartHp { get; set; } public double HeartX { get; set; }
        public int Goblins { get; set; } public List<int> Levels { get; set; } public List<Built> Buildings { get; set; } = new();
        public int[] Perks { get; set; } public List<Perk> Offer { get; set; } public int Owed { get; set; }
    }
    public class Built { public Kind K { get; set; } public double X { get; set; } public double Y { get; set; } }

    public Save ToSave() => new()
    {
        Perks = Perks.ToArray(), Offer = Offer.ToList(), Owed = Owed,
        Peaceful = Peaceful, Levels = All.Where(e => e.K == Kind.Goblin).Select(e => e.Level).OrderDescending().ToList(),
        Best = Best, Playing = !Over, Gold = Gold, Wave = Wave, Kills = Kills, NextWave = NextWave, HeartHp = Heart.Hp, HeartX = Heart.X, Goblins = Count(Kind.Goblin),
        Buildings = All.Where(e => (e.Building || e.K == Kind.Bomb) && e != Heart).Select(e => new Built { K = e.K, X = e.X, Y = e.Y }).ToList()
    };

    // Heroes on screen are not saved, so a resumed game starts with a short breather.
    public void Load(Save s)
    {
        Reset(); Best = Math.Max(0, s.Best); Peaceful = s.Peaceful;
        if (!s.Playing || s.HeartHp <= 0) return;
        foreach (var e in spawn) if (e.K == Kind.Goblin) e.Dead = true;
        Gold = Math.Max(0, s.Gold); Wave = Math.Max(0, s.Wave); Kills = s.Kills; NextWave = Math.Clamp(s.NextWave, 20, 45);
        for (int i = 0; i < Math.Min(Perks.Length, s.Perks?.Length ?? 0); i++) Perks[i] = Math.Clamp(s.Perks[i], 0, 100);
        Offer = (s.Offer ?? new()).Where(p => Enum.IsDefined(p)).Distinct().Take(3).ToList(); Owed = Math.Clamp(s.Owed, 0, 100);
        Heart.MaxHp += 30 * Has(Perk.Heart);
        Heart.Hp = Math.Min(s.HeartHp, Heart.MaxHp); Heart.X = Math.Clamp(s.HeartX, Left, Right);
        Heart.Y = GroundAt(Heart.X); Use(Heart.X);
        foreach (var b in s.Buildings ?? new())
            if (b.K is Kind.Turret or Kind.Barracks or Kind.Burrow or Kind.Bomb or Kind.Spikes) { double x = Math.Clamp(b.X, Left, Right); Add(b.K, x, Math.Min(b.Y, GroundAt(x)) - 2, 1); }
        for (int i = 0; i < Math.Min(s.Goblins, Cap); i++)
        {
            NewGoblin(Heart.X + (rnd.NextDouble() - .5) * 300 * S);
            if (s.Levels != null && i < s.Levels.Count) SetLevel(spawn[^1], Math.Clamp(s.Levels[i], 0, 5));
        }
    }
}
