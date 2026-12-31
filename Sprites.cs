using System.Drawing.Drawing2D;
using System.Drawing.Text;
namespace GoblinsOnYourWindows;

// Pixel art as text; each frame is drawn once and cached.
static class Sprites
{
    static readonly Dictionary<char, Color> Pal = new()
    {
        ['g'] = C(0x6CC04A), ['d'] = C(0x3E7D2E), ['y'] = C(0xFFD93B), ['k'] = C(0x20202A), ['w'] = C(0xF4F4F4), ['b'] = C(0x8A5A33),
        ['r'] = C(0xD8343C), ['s'] = C(0xB9C2CF), ['S'] = C(0x7C8798), ['u'] = C(0x3F6FD1), ['o'] = C(0xE59A1C), ['p'] = C(0xFF8C94), ['m'] = C(0x555B6B), ['n'] = C(0x5B3A20),
    };
    static Color C(int v) => Color.FromArgb(255, Color.FromArgb(v));

    static readonly string[] GoblinTop = {
        "g..gggggg..g", "gggggggggggg", ".dggykgykgd.", "..gggggggg..", "..ggwddwgg..",
        "...bbbbbb...", "..gbbbbbbg..", "..gbboobbg..", "...bbbbbb..." };
    static readonly string[] KnightTop = {
        "...rr.......", "...rssssss..", "..ssssssss..", "..sskkkkks..", "..ssssssss..",
        "...SssssS..s", "..SuuuuuuS.s", ".sSuuyyuuSSs", ".sSuuyyuuS.b", "...uuuuuu..." };
    static readonly string[] LegsA = { "...##..##...", "..kk....kk.." }, LegsB = { "....####....", "....kkkk...." };
    static readonly string[] Heart = {
        "..rrr....rrr..", ".rpprr..rrrrr.", ".rprrrrrrrrrr.", ".rrrrrrrrrrrr.", "..rrrrrrrrrr..", "...rrrrrrrr...", "....rrrrrr....", ".....rrrr.....", "......rr......",
        "..mmmmmmmmmm..", "...SSSSSSSS...", "..mmmmmmmmmm..", ".mmmmmmmmmmmm." };
    static readonly string[] Gold = { ".....yy.....", "...yywyyo...", "..yyyyyywo..", ".ywyyoyyyyo.", "yyyyyyywyyoo" };
    static readonly string[] Turret = {
        "..........s.", "bb.......ss.", ".bbbbbbbbsss", "bb.......ss.", "....mm....s.", "....mm......", "...bbbb.....", "..bb..bb....", ".bb....bb..." };
    static readonly string[] Barracks = {
        "......r.........", "......rrr.......", "......n.........", "..rrrrrrrrrrrr..", ".rrrrrrrrrrrrrr.", "rrrrrrrrrrrrrrrr", ".bbbbbbbbbbbbbb.",
        ".bsbbbbbbbbbbsb.", ".bsbbkkkkkkbbsb.", ".bnbbkkkkkkbbnb.", ".bbbbkkkkkkbbbb." };
    static readonly string[] Burrow = {
        "......dddd......", "...ddggggggdd...", "..dgggwggggggd..", ".dggggkkkkggggd.", ".dggkkkkkkkkggd.", "dgggkykkkykkgggd", "dgggkkkkkkkkgggd" };
    static readonly string[] Bomb = { ".....yo.", "....n...", "..kkkk..", ".kwkkkk.", "kwkkkkkk", "kkkkkkkk", ".kkkkkk.", "..kkkk.." };
    static readonly string[] Spikes = { "..w...w...w...", "..s...s...s...", ".ssS.ssS.ssS..", ".ssS.ssS.ssS..", "nnnnnnnnnnnnnn" };
    static readonly string[] Boom1 = { "................", ".....oooooo.....", "...ooyyyyyyoo...", "..oyyywwwwyyyo..", "..oyywwwwwwyyo..", "..oyywwwwwwyyo..", "..oyyywwwwyyyo..", "...ooyyyyyyoo...", ".....oooooo....." };
    static readonly string[] Boom2 = { "r...oo...oo...r.", "..oyyo.r.oyyo...", ".oyy..oyyo..yyo.", "oy...........yo.", "r.oy.......yo..r", "oy...........yo.", ".oyy..oyyo..yyo.", "..oyyo.r.oyyo...", "r...oo...oo...r." };
    static readonly string[] Poof1 = { "..ww.ww..", ".wwwwwww.", "wwwwwwwww", ".wwwwwww.", "..ww.ww.." }, Poof2 = { "w...w...w", "..s...s..", "s...s...s", "..s...s..", "w...w...w" };
    static readonly string[] Bolt = { "bbbbbs", "bbbbbs" };
    static readonly string[] Chute = { "...wwrrrrww...", ".wwwwrrrrwwww.", "wwwwwrrrrwwwww", "w....r..r....w", ".S...S..S...S.", "..S..S..S..S..", "...S.S..S.S..." };

    static readonly Dictionary<string, Bitmap> cache = new();

    static int Cols(string[] a) => a.Max(r => r.Length);

    public static (string key, Bitmap bmp) For(Ent e, double scale)
    {
        int px = Math.Max(2, (int)Math.Round(2.2 * scale));
        if (e.K == Kind.Boss) px = (int)Math.Round(px * 1.8);
        if (e.K is Kind.Heart or Kind.Barracks or Kind.Burrow) px = (int)Math.Round(px * 1.4);
        bool legs = e.K == Kind.Goblin || e.Hostile;
        int frame = legs && (e.Moving || e.On == IntPtr.Zero) ? (int)(e.Anim * 8) % 2 : 0;
        if (e.K == Kind.Goblin && e.Work > 0) frame = 2 + (int)(e.Anim * 5) % 2;
        if (e.K is Kind.Boom or Kind.Poof) frame = e.Life > .17 ? 0 : 1;
        if (e.K == Kind.Bomb && e.Life > 0) frame = (int)(e.Life * 10) % 2;
        if (e.K == Kind.Boom) px = (int)Math.Round(px * 2.6);
        int hp = (legs || e.K == Kind.Heart) && e.Hp < e.MaxHp ? (int)Math.Ceiling(10 * Math.Max(0, e.Hp) / e.MaxHp) : -1;
        string key = $"{e.K}|{px}|{frame}|{e.Face}|{hp}|{e.Carry > 0}|{e.Chute}|{e.Level}|{(e.K == Kind.Rope ? e.Amount : 0)}|{e.Text}";
        if (cache.TryGetValue(key, out var b)) return (key, b);
        return (key, cache[key] = e.K == Kind.Text ? DrawText(e.Text, scale) : e.K == Kind.Rope ? DrawRope(e.Amount, px) : Draw(e, px, frame, hp));
    }

    static Bitmap Draw(Ent e, int px, int frame, int hp)
    {
        string[] art = e.K switch
        {
            Kind.Goblin => GoblinTop, Kind.Knight or Kind.Boss or Kind.Thief or Kind.Archer or Kind.Cleric => KnightTop, Kind.Heart => Heart, Kind.Gold => Gold,
            Kind.Turret => Turret, Kind.Barracks => Barracks, Kind.Burrow => Burrow, Kind.Bomb => Bomb, Kind.Spikes => Spikes,
            Kind.Boom => frame == 0 ? Boom1 : Boom2, Kind.Poof => frame == 0 ? Poof1 : Poof2, _ => Bolt
        };
        if (e.K == Kind.Goblin || e.Hostile)
            art = art.Concat((frame % 2 == 0 ? LegsA : LegsB).Select(r => r.Replace('#', e.K == Kind.Goblin ? 'g' : 'S'))).ToArray();
        if (e.K == Kind.Boss) art = art.Select(r => r.Replace('u', 'r').Replace('s', 'o')).ToArray();
        if (e.K == Kind.Goblin && e.Level > 0) { char tunic = e.Level < 3 ? 'S' : e.Level < 5 ? 'u' : 'r'; art = art.Select(r => r.Replace('b', tunic)).ToArray(); }
        if (e.K == Kind.Bomb && frame == 1) art = art.Select(r => r.Replace('k', 'r')).ToArray();
        if (e.K == Kind.Thief) art = art.Select(r => r.Replace('k', 'y').Replace('s', 'm').Replace('u', 'k').Replace('r', 'm').Replace('S', 'm')).ToArray();
        if (e.K == Kind.Archer) art = art.Select(r => r.Replace('s', 'd').Replace('u', 'b').Replace('S', 'n')).ToArray();
        if (e.K == Kind.Cleric) art = art.Select(r => r.Replace('s', 'w').Replace('u', 'w').Replace('y', 'r').Replace('S', 'o')).ToArray();
        int w = 16, top = e.K is Kind.Bolt or Kind.Boom or Kind.Poof ? 0 : e.Chute ? 9 : 5, h = top + art.Length;
        var bmp = new Bitmap(w * px, h * px, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        void Blit(string[] a, int ox, int oy)
        {
            for (int y = 0; y < a.Length; y++) for (int x = 0; x < a[y].Length; x++)
                if (Pal.TryGetValue(a[y][x], out var c)) { using var br = new SolidBrush(c); g.FillRectangle(br, (ox + x) * px, (oy + y) * px, px, px); }
        }
        Blit(art, (w - Cols(art)) / 2, top);
        if (e.K == Kind.Goblin && frame == 3) Blit(new[] { "SSS", ".n.", ".n." }, 12, top + 5);
        if (e.K == Kind.Goblin && frame == 2) Blit(new[] { "..S", "nnS", "..S" }, 12, top + 3);
        if (e.K == Kind.Archer) Blit(new[] { "n..", "wn.", "w.n", "wn.", "n.." }, 13, top + 5);
        if (e.K == Kind.Cleric) Blit(new[] { ".y.", "yyy", ".y.", ".n.", ".n.", ".n.", ".n." }, 13, top + 3);
        if (e.Carry > 0) Blit(new[] { "..yy..", ".yyyo.", "yywyoo" }, 5, top - 3);
        if (e.Chute) Blit(Chute, 1, 1);
        if (e.Face < 0) bmp.RotateFlip(RotateFlipType.RotateNoneFlipX);
        if (hp >= 0)
        {
            g.FillRectangle(Brushes.Black, 3 * px, 0, 10 * px, px);
            g.FillRectangle(hp > 5 ? Brushes.LimeGreen : hp > 2 ? Brushes.Orange : Brushes.Red, 3 * px, 0, hp * px, px);
        }
        return bmp;
    }

    static Bitmap DrawRope(int len, int px)
    {
        var bmp = new Bitmap(px, len, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp); using var a = new SolidBrush(Pal['b']); using var b = new SolidBrush(Pal['n']);
        for (int y = 0, i = 0; y < len; y += px * 2, i++) g.FillRectangle(i % 2 == 0 ? a : b, 0, y, px, px * 2);
        return bmp;
    }

    public static int Cached => cache.Count;
    public static void Clear() { foreach (var b in cache.Values) b.Dispose(); cache.Clear(); }

    static Bitmap DrawText(string t, double s)
    {
        var bmp = new Bitmap((int)(90 * s), (int)(24 * s), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath(); using var ff = new FontFamily("Segoe UI"); using var fmt = new StringFormat { Alignment = StringAlignment.Center };
        path.AddString(t, ff, (int)FontStyle.Bold, (float)(15 * s), new RectangleF(0, 0, bmp.Width, bmp.Height), fmt);
        using var pen = new Pen(Color.Black, (float)(3 * s)) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
        g.FillPath(t[0] == '+' ? Brushes.Gold : t[0] == '♥' ? Brushes.LimeGreen : Brushes.Tomato, path);
        return bmp;
    }
}
