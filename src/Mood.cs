using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Suttogas
{
    enum Feel { Sad, Moody, Calm, Dreamy, Happy, Energetic, Intense }

    /// <summary>
    /// A zene hangulatát becsüli: a hangzás tizenhét, hangerőtől független jellemzőjéből, a műfajból és a dalszöveg szavaiból.
    /// A súlyok 45 ismert szám hangján tanultak. Egy számon belül legfeljebb egyszer pontosít, aztán a végéig kitart mellette.
    /// </summary>
    class MoodSense
    {
        public static readonly string[] Names = Enum.GetNames(typeof(Feel));
        const int Short = 2048, Hop = 1024, Long = 8192, Bands = 24, D = 17;

        // Sorrend: ütések kiugrása, ütések átlaga, világosság, dúr-moll, hangnem tisztasága, ritmus, tempó, telítettség, mély hangok, magas hangok,
        // zajosság (torzítás), hangerő ingása, világosság ingása, akkordváltás, középhangok, ütések száma, magas hangok ingása.
        static readonly float[] Mean = { 4.489f, 1.486f, 3.333f, 0.048f, 0.784f, 0.353f, 0.169f, 0.662f, -8.387f, -23.393f, -13.167f, 3.678f, 0.469f, 0.436f, -5.848f, 4.352f, 6.272f };
        static readonly float[] Dev = { 1.968f, 0.286f, 0.567f, 0.176f, 0.114f, 0.165f, 0.489f, 0.082f, 5.921f, 9.225f, 7.023f, 1.894f, 0.194f, 0.129f, 3.137f, 1.042f, 2.384f };
        static readonly float[][] Weight =
        {
            new[] { -0.524f, -0.233f, -0.431f, 0.221f, 0.2f, -0.47f, -0.035f, -0.05f, -0.214f, -0.141f, -0.326f, 0.231f, -0.003f, 0.034f, 0.395f, 0.084f, 0.392f, -0.189f },
            new[] { -0.021f, 0.059f, 0.107f, -0.248f, 0.094f, -0.188f, -0.295f, -0.035f, 0.372f, -0.224f, 0.138f, 0.08f, 0.133f, -0.172f, -0.555f, -0.221f, 0.137f, 0.287f },
            new[] { 0.539f, -0.108f, -0.625f, 0.66f, -0.13f, -0.057f, 0.149f, -0.368f, -0.055f, -0.411f, -0.449f, -0.004f, -0.023f, 0.399f, 0.156f, -0.116f, -0.048f, -0.225f },
            new[] { -0.25f, -0.027f, -0.233f, -0.303f, 0.08f, 0.331f, 0.153f, -0.147f, 0.284f, -0.208f, -0.114f, -0.241f, -0.508f, -0.575f, -0.205f, -0.271f, -0.486f, -0.037f },
            new[] { 0.231f, 0.328f, 0.381f, 0.483f, -0.073f, 0.101f, -0.118f, 0.354f, -0.119f, 0.357f, 0.122f, -0.28f, 0.238f, 0.456f, 0.455f, -0.128f, 0.095f, -0.047f },
            new[] { 0.046f, 0.165f, 0.681f, -0.247f, 0.299f, 0.548f, 0.115f, -0.066f, -0.107f, 0.459f, 0.066f, -0.023f, 0.126f, 0.089f, -0.094f, 0.386f, 0.1f, 0.084f },
            new[] { -0.022f, -0.185f, 0.12f, -0.565f, -0.47f, -0.265f, 0.031f, 0.312f, -0.162f, 0.168f, 0.562f, 0.236f, 0.036f, -0.231f, -0.153f, 0.265f, -0.189f, 0.126f },
        };

        // Milyen gyakran érzünk egy-egy hangot az adott hangnemhez tartozónak (Krumhansl és Kessler mérései).
        static readonly double[] Major = { 6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88 };
        static readonly double[] Minor = { 6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17 };

        public volatile int Kind = (int)Feel.Calm;
        /// <summary>Hány másodpercnyi zenét hallott már ebből a számból.</summary>
        public volatile float Heard;
        /// <summary>Végleges: ebben a számban már nem változik.</summary>
        public volatile bool Sure;
        public readonly float[] F = new float[D];

        readonly float[] ring = new float[Long], re = new float[Long], im = new float[Long], cos = new float[Long / 2], sin = new float[Long / 2], was = new float[Bands];
        readonly List<float> env = new List<float>(), loud = new List<float>(), light = new List<float>(), high = new List<float>();
        readonly double[] chroma = new double[12]; double[] last; double low, mid, noise, full, change; int changes, head, since, turn, judge, rate, ahead = -1; float lead; bool told, picked;
        volatile bool fresh; volatile float[] hint; volatile string song = "";

        public MoodSense() { for (int i = 0; i < Long / 2; i++) { cos[i] = (float)Math.Cos(2 * Math.PI * i / Long); sin[i] = -(float)Math.Sin(2 * Math.PI * i / Long); } }

        /// <summary>Új szám kezdődött. Ha már ismeri, rögtön a jó hangulattal indul; ha nem, az előzőt tartja, amíg nem hallott eleget.</summary>
        public void Next(string name)
        {
            int k = MoodNotes.Known(name); song = name ?? ""; hint = null; Heard = 0; fresh = true; Sure = k >= 0; if (k >= 0) { Kind = k; told = true; }
        }
        /// <summary>Amit a műfaj és a dalszöveg elárul: mind a hét hangulathoz egy pontszám.</summary>
        public void Hint(float[] s) { hint = s; }
        /// <summary>Az első szám legelején a borító fénye adja a kiinduló képet.</summary>
        public void Look(float bright, float vivid) { if (told) return; told = true; Kind = (int)(bright < .3f ? Feel.Moody : bright > .5f && vivid > .35f ? Feel.Happy : Feel.Dreamy); }

        void Start()
        {
            fresh = false; env.Clear(); loud.Clear(); light.Clear(); high.Clear(); Array.Clear(chroma, 0, 12); Array.Clear(was, 0, Bands); last = null; low = mid = noise = full = change = 0; changes = turn = judge = 0; ahead = -1; lead = 0; picked = false; Heard = 0;
        }

        public void Feed(float[] x, int n, int hz)
        {
            if (fresh || rate != hz) { rate = hz; Start(); }
            if (Sure) return; // megvan az eredmény: innentől nem számol
            for (int i = 0; i < n; i++)
            {
                ring[head] = x[i]; head = (head + 1) & (Long - 1); if (++since < Hop) continue;
                since = 0; if (!Sound() || ++turn < 4) continue; turn = 0; Tones(); if (++judge >= 6) { judge = 0; Judge(6 * 4 * Hop / (float)rate); }
            }
        }

        void Load(int size) { for (int i = 0; i < size; i++) { float w = 0.5f - 0.5f * (float)Math.Cos(2 * Math.PI * i / size); re[i] = ring[(head - size + i) & (Long - 1)] * w; im[i] = 0; } Fft(size); }
        double Power(int k) { return re[k] * re[k] + im[k] * im[k]; }

        /// <summary>A hangzás színe és az ütések egy rövid pillanatban. Hamis, ha csend van.</summary>
        bool Sound()
        {
            Load(Short); double bin = (double)rate / Short, all = 0, lo = 0, hi = 0, md = 0, ls = 0, la = 0, at = 0, sum = 0; int ln = 0;
            for (int k = 1; k < Short / 2; k++)
            {
                double f = k * bin, p = Power(k); if (f < 40 || f > 14000) continue; all += p; if (f < 160) lo += p; if (f > 4000) hi += p; if (f > 300 && f < 2500) md += p;
                if (f > 100 && f < 10000) { double m = Math.Sqrt(p); sum += m; at += m * Math.Log(f / 100, 2); } if (f > 500 && f < 6000) { ls += Math.Log10(p + 1e-12); la += p; ln++; }
            }
            if (all < 1e-6) return false;
            loud.Add((float)(10 * Math.Log10(all))); high.Add((float)(10 * Math.Log10(hi / all + 1e-6))); light.Add((float)(at / sum)); low += 10 * Math.Log10(lo / all + 1e-5); mid += 10 * Math.Log10(md / all + 1e-5); noise += 10 * (ls / ln - Math.Log10(la / ln + 1e-12));
            float flux = 0, top = -200; var now = new float[Bands];
            for (int b = 0; b < Bands; b++)
            {
                int a = Math.Max(1, (int)(60 * Math.Pow(160, b / (double)Bands) / bin)), z = Math.Max(a + 1, (int)(60 * Math.Pow(160, (b + 1) / (double)Bands) / bin)); double p = 0;
                for (int k = a; k < z && k < Short / 2; k++) p += Power(k); now[b] = 10 * (float)Math.Log10(p + 1e-12); if (now[b] > top) top = now[b];
            }
            for (int b = 0; b < Bands; b++) { now[b] = Math.Max(now[b], top - 50); full += (now[b] - top + 50) / 50 / Bands; float d = now[b] - was[b]; if (d > 0) flux += Math.Min(d, 20); was[b] = now[b]; }
            env.Add(env.Count == 0 ? 0 : flux / Bands); Heard += (float)Hop / rate; return true;
        }

        /// <summary>Melyik hangok szólnak a tizenkettőből, és mennyire váltakoznak.</summary>
        void Tones()
        {
            Load(Long); double bin = (double)rate / Long, t = 0; var c = new double[12];
            for (int k = (int)(100 / bin); k < 2000 / bin; k++)
            {
                if (Power(k) < Power(k - 1) || Power(k) < Power(k + 1)) continue; double note = 12 * Math.Log(k * bin / 440, 2) + 69, near = Math.Round(note); if (Math.Abs(note - near) > 0.35) continue;
                double m = Math.Sqrt(Power(k)); c[((int)near % 12 + 12) % 12] += m; t += m;
            }
            if (t <= 0) return; double d = 0; for (int i = 0; i < 12; i++) { c[i] /= t; chroma[i] += c[i]; if (last != null) d += Math.Abs(c[i] - last[i]); } if (last != null) { change += d; changes++; } last = c;
        }

        static double Match(double[] c, double[] p, int key)
        {
            double mc = 0, mp = 0, a = 0, b = 0, d = 0; for (int i = 0; i < 12; i++) { mc += c[i] / 12; mp += p[i] / 12; }
            for (int i = 0; i < 12; i++) { double x = c[(i + key) % 12] - mc, y = p[i] - mp; a += x * y; b += x * x; d += y * y; }
            return b <= 0 ? 0 : a / Math.Sqrt(b * d);
        }
        static float Swing(List<float> l) { float m = l.Average(); double s = 0; foreach (float v in l) s += (v - m) * (v - m); return (float)Math.Sqrt(s / l.Count); }

        void Traits()
        {
            int n = env.Count; var s = env.ToArray(); Array.Sort(s); int tail = Math.Max(1, n / 12); double mean = env.Average(), top = 0, var = 0, best = 0, at = 0, fps = (double)rate / Hop; for (int i = n - tail; i < n; i++) top += s[i] / tail; foreach (float v in env) var += (v - mean) * (v - mean);
            for (int lag = (int)(fps * 60 / 190); lag <= (int)fps && lag < n / 2; lag++) { double q = 0; for (int i = lag; i < n; i++) q += (env[i] - mean) * (env[i - lag] - mean); q /= var + 1e-9; if (q > best) { best = q; at = lag; } }
            double ma = -1, mi = -1; for (int k = 0; k < 12; k++) { ma = Math.Max(ma, Match(chroma, Major, k)); mi = Math.Max(mi, Match(chroma, Minor, k)); }
            double line = mean + .8 * Math.Sqrt(var / n); int hits = 0; for (int i = 1; i < n - 1; i++) if (env[i] > line && env[i] >= env[i - 1] && env[i] > env[i + 1]) hits++;
            F[0] = (float)(top - s[n / 2]); F[1] = (float)mean; F[2] = light.Average(); F[3] = (float)(ma - mi); F[4] = (float)Math.Max(ma, mi); F[5] = (float)best; F[6] = at > 0 ? (float)Math.Log(fps * 60 / at / 100, 2) : 0; F[7] = (float)(full / n); F[8] = (float)(low / n);
            F[9] = high.Average(); F[10] = (float)(noise / n); F[11] = Swing(loud); F[12] = Swing(light); F[13] = changes > 0 ? (float)(change / changes) : 0; F[14] = (float)(mid / n); F[15] = (float)(hits / (n / fps)); F[16] = Swing(high);
        }

        void Judge(float step)
        {
            var h = hint; if (Heard < (h != null ? 2.5f : 3.5f) || env.Count < 60) return;
            Traits(); var p = new double[7]; double top = -99, all = 0; int best = 0;
            for (int k = 0; k < 7; k++)
            {
                double s = Weight[k][D]; for (int i = 0; i < D; i++) s += Weight[k][i] * Math.Max(-2.5, Math.Min(2.5, (F[i] - Mean[i]) / Dev[i]));
                p[k] = s + (h != null ? h[k] : 0); if (p[k] > top) { top = p[k]; best = k; }
            }
            for (int k = 0; k < 7; k++) { p[k] = Math.Exp(p[k] - top); all += p[k]; }
            if (!picked) { picked = true; Kind = best; }
            else if (best != Kind && Heard > (h != null ? 8 : 6)) // egyetlen javítás, és csak ha tartósan és egyértelműen más
            {
                if (best != ahead) { ahead = best; lead = 0; } lead += step; if (lead >= 2.5f && p[Kind] < .72) { Kind = best; Settle(); return; }
            }
            else ahead = -1;
            if (Heard >= 20) Settle();
        }
        void Settle() { if (fresh) return; Sure = true; MoodNotes.Learn(song, Kind); }

        void Fft(int size)
        {
            for (int i = 1, j = 0; i < size; i++) { int bit = size >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { float t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; } }
            for (int len = 2; len <= size; len <<= 1)
            {
                int half = len >> 1, step = Long / len;
                for (int i = 0; i < size; i += len)
                    for (int k = 0, t = 0; k < half; k++, t += step)
                    {
                        int a = i + k, b = a + half; float xr = re[b] * cos[t] - im[b] * sin[t], xi = re[b] * sin[t] + im[b] * cos[t];
                        re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                    }
            }
        }

        // ---------- műfaj és dalszöveg ----------
        /// <summary>A műfaj és a szavak együttes pontszáma, vagy null, ha egyik sem ismert.</summary>
        public static float[] Guess(string genre, float[] words)
        {
            var g = Genre(genre ?? ""); if (g == null && words == null) return null; var r = new float[7];
            if (g != null) for (int k = 0; k < 7; k++) r[k] += g[k] * .8f;
            if (words != null)
            {
                float s = Math.Min(words[0], 5), d = Math.Min(words[1], 4), m = Math.Min(words[2], 5), h = Math.Min(words[3], 6), a = Math.Min(words[4], 5);
                var w = new[] { .55f * s - .35f * h - .1f * a, .15f * s + .6f * d - .2f * h, -.1f * s - .2f * a + .15f * m, .4f * m - .15f * a, .45f * h - .45f * s - .3f * d - .2f * a, .15f * h - .25f * s, .5f * a - .15f * m - .15f * h };
                for (int k = 0; k < 7; k++) r[k] += w[k] * .8f;
            }
            return r;
        }
        // Sad, Moody, Calm, Dreamy, Happy, Energetic, Intense
        static float[] Genre(string g)
        {
            g = g.ToLowerInvariant(); if (g == "") return null; Func<string, bool> any = l => l.Split('|').Any(s => g.Contains(s));
            if (any("metal|hard rock|punk|hardcore|grunge")) return new[] { -1, -.3f, -2, -1.5f, -1, 0, 2 };
            if (any("dance|house|techno|trance|edm")) return new[] { -1, -.5f, -1.5f, 0, .4f, 1.6f, -.5f };
            if (any("new age|classical|ambient|easy|jazz")) return new[] { .2f, -.4f, 1.8f, .8f, -.5f, -2, -2 };
            if (any("folk|singer|acoustic")) return new[] { .7f, -.2f, 1.5f, .2f, 0, -1, -1.5f };
            if (any("electronic")) return new[] { -.5f, .6f, 0, .9f, -.4f, .5f, -.6f };
            if (any("hip-hop|rap")) return new[] { -.3f, 1, -.6f, -.4f, 0, .6f, .3f };
            if (any("r&b|soul")) return new[] { 0, .6f, .1f, 0, .4f, .2f, -1.2f };
            if (any("disco|funk|reggae|latin")) return new[] { -.8f, -.3f, 0, -.3f, 1.3f, .7f, -1.2f };
            if (any("country")) return new[] { .5f, 0, .4f, 0, .4f, 0, -.8f };
            if (any("pop|soundtrack")) return new[] { .1f, -.1f, -.1f, 0, .4f, .3f, -.8f };
            if (any("alternative|indie")) return new[] { .1f, .3f, -.1f, .3f, 0, .1f, 0 };
            if (any("rock")) return new[] { -.1f, 0, -.1f, 0, .1f, .1f, .4f };
            return null;
        }
    }

    /// <summary>Amit a program egyszer felismert, azzal a hangulattal indul a szám legközelebb.</summary>
    static class MoodNotes
    {
        static readonly Dictionary<string, int> auto = new Dictionary<string, int>(); static readonly List<string> order = new List<string>(); static string known;
        public static void Load(string dir)
        {
            known = Path.Combine(dir, "known.txt");
            try { foreach (var l in File.ReadAllLines(known)) { int k; if (l.Length > 2 && int.TryParse(l.Substring(0, 1), out k) && k < 7) { string h = l.Substring(2); if (!auto.ContainsKey(h)) order.Add(h); auto[h] = k; } } } catch (IOException) { }
        }
        /// <summary>-1: még nem ismeri.</summary>
        public static int Known(string song) { int k; lock (auto) return !string.IsNullOrEmpty(song) && auto.TryGetValue(Covers.Name(song), out k) ? k : -1; }
        /// <summary>Az utolsó 2000 szám marad meg. A címek helyett csak egy ujjlenyomat kerül a fájlba.</summary>
        public static void Learn(string song, int kind)
        {
            if (string.IsNullOrEmpty(song) || known == null) return;
            lock (auto)
            {
                string h = Covers.Name(song); auto[h] = kind; order.Remove(h); order.Add(h); while (order.Count > 2000) { auto.Remove(order[0]); order.RemoveAt(0); }
                try { File.WriteAllLines(known, order.Select(o => auto[o] + " " + o).ToArray()); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}