using System.Media;
namespace GoblinsOnYourWindows;

// Small quiet chiptune effects, generated at start-up. One plays at a time; important ones win.
class Sounds
{
    public bool Muted;
    readonly Dictionary<string, (SoundPlayer p, int rank)> all = new();
    long last; int lastRank;

    public Sounds()
    {
        Make("hit", 0, 190, 120, .05); Make("coin", 1, 880, 1320, .10); Make("buy", 2, 520, 780, .12); Make("throw", 2, 300, 900, .15);
        Make("boom", 4, 140, 30, .4); Make("level", 3, 600, 1500, .25); Make("heal", 1, 500, 620, .12);
        Make("fall", 2, 500, 90, .18); Make("kill", 2, 660, 330, .14); Make("steal", 3, 900, 450, .25); Make("wave", 4, 220, 440, .45); Make("over", 5, 400, 70, .9);
    }

    void Make(string name, int rank, double f0, double f1, double sec)
    {
        const int rate = 22050; int n = (int)(rate * sec); var ms = new MemoryStream(); var b = new BinaryWriter(ms);
        b.Write("RIFF"u8); b.Write(36 + n * 2); b.Write("WAVEfmt "u8); b.Write(16); b.Write((short)1); b.Write((short)1);
        b.Write(rate); b.Write(rate * 2); b.Write((short)2); b.Write((short)16); b.Write("data"u8); b.Write(n * 2);
        double ph = 0;
        for (int i = 0; i < n; i++)
        {
            double t = i / (double)n; ph += (f0 + (f1 - f0) * t) / rate;
            b.Write((short)((ph % 1 < .5 ? 1 : -1) * (1 - t) * 1800));
        }
        ms.Position = 0; var p = new SoundPlayer(ms); p.Load(); all[name] = (p, rank);
    }

    public void Play(string name)
    {
        if (Muted || !all.TryGetValue(name, out var s)) return;
        long now = Environment.TickCount64;
        if (now - last < 250 && s.rank <= lastRank) return;
        last = now; lastRank = s.rank; s.p.Play();
    }
}
