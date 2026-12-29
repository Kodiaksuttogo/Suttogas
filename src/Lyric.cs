using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Suttogas
{
    /// <summary>Egy dalszövegsor. Az üres szöveg szünetet jelent.</summary>
    class Verse { public double At; public string Text; }
    /// <summary>Egy szám szövege. Lines null: nincs szöveg; Timed: a sorokhoz idő is tartozik; Rough: jobb is lehetne, legközelebb újra keresi.</summary>
    class Sheet
    {
        public string Song = ""; public List<Verse> Lines; public bool Timed, Failed, Instrumental, Rough;
        public string Missing { get { return L.T(Failed ? "The lyrics couldn't be loaded" : Instrumental ? "This one is instrumental" : "No lyrics found for this song"); } }
        /// <summary>Melyik sor szól most; -1 az első előtt.</summary>
        public int At(double pos)
        {
            if (!Timed || Lines == null) return -1; int lo = 0, hi = Lines.Count - 1, best = -1; pos += .18; // a szem kicsit előbb jár, mint a fül
            while (lo <= hi) { int m = (lo + hi) / 2; if (Lines[m].At <= pos) { best = m; lo = m + 1; } else hi = m - 1; } return best;
        }
    }

    /// <summary>
    /// Dalszöveg az LRCLIB szabad tárából, tartaléknak a lyrics.ovh. Csak a címet és az előadót küldi el, az eredmény a memóriában marad, lemezre nem kerül.
    /// </summary>
    static class Lyric
    {
        public static volatile Sheet Got; static volatile string wanted = ""; static int turn, pause;
        static readonly object gate = new object(), net = new object(); static readonly List<Sheet> kept = new List<Sheet>();
        static readonly List<KeyValuePair<string, List<Dictionary<string, object>>>> asked = new List<KeyValuePair<string, List<Dictionary<string, object>>>>();

        /// <summary>Háttérben keres; az eredmény a Got mezőbe kerül. Ugyanarra a számra többször is hívható.</summary>
        public static void Want(string song, string title, string artist, Func<double> seconds)
        {
            if (song == wanted) return; wanted = song; int mine = Interlocked.Increment(ref turn);
            lock (gate) { var k = kept.Find(x => x.Song == song); if (k != null) { Got = k; return; } }
            new Thread(() =>
            {
                Thread.Sleep(300); // gyors léptetésnél a közbeeső számokért nem küld kérést
                for (int round = 0; round < 5 && mine == turn; round++)
                {
                    Sheet s; try { s = Find(title, artist, seconds, round > 0, () => mine != turn); } catch (Exception) { s = new Sheet(); }
                    if (s == null || mine != turn) return; s.Song = song;
                    if (!s.Failed) { if (!s.Rough) lock (gate) { kept.Add(s); if (kept.Count > 30) kept.RemoveAt(0); } Got = s; return; }
                    if (round > 0) Got = s; // az első hibát még nem mutatja: legtöbbször pár másodperc múlva sikerül
                    for (int i = 0, n = Math.Max(new[] { 2, 6, 15, 40, 0 }[round], Math.Min(60, pause)) * 5; i < n && mine == turn; i++) Thread.Sleep(200);
                }
            }) { IsBackground = true, Name = "dalszoveg" }.Start();
        }
        /// <summary>Hiba után a következő kérés azonnal újra próbálkozik.</summary>
        public static void Again() { var g = Got; if (g != null && g.Failed) { Got = null; wanted = ""; } }

        /// <summary>Egyre tágabb keresések az első időzített találatig. null: közben másik szám jött.</summary>
        /// <param name="settle">Ha az LRCLIB nem elérhető, beéri a tartalékkal.</param>
        public static Sheet Find(string title, string artist, Func<double> seconds, bool settle, Func<bool> stop)
        {
            var pool = new List<Dictionary<string, object>>(); var best = new Sheet(); bool failed = false;
            foreach (string q in Queries(title, artist))
            {
                if (stop()) return null; try { pool.AddRange(Ask(q)); } catch (WebException) { failed = true; break; }
                best = Pick(pool, title, artist, seconds()); if (best.Timed) return best;
            }
            if (best.Lines != null || best.Instrumental) { best.Rough = failed; return best; }
            if (stop()) return null; if (failed && !settle) return new Sheet { Failed = true };
            foreach (var p in Names(title, artist)) if (p[1] != "") try { var l = Spare(p[0], p[1]); if (l.Count > 0) return new Sheet { Lines = l, Rough = failed }; } catch (WebException) { }
            best.Failed = failed; return best;
        }

        /// <summary>A tár találatai a számra a hangulatfelismerésnek: csak a biztosan ehhez a számhoz tartozók.</summary>
        public static List<Dictionary<string, object>> Rows(string title, string artist)
        {
            foreach (string q in Queries(title, artist)) { var l = Ask(q).FindAll(r => Fits(r, title, artist)); if (l.Count > 0) return l; } return new List<Dictionary<string, object>>();
        }
        /// <summary>Egy keresés. Az utolsó néhány választ megjegyzi, mert a hangulatfelismerés is ugyanezeket kérdezi.</summary>
        static List<Dictionary<string, object>> Ask(string q)
        {
            lock (net)
            {
                int i = asked.FindIndex(x => x.Key == q); if (i >= 0) return asked[i].Value;
                byte[] b; try { b = Covers.Get("https://lrclib.net/api/search?" + q); pause = 0; } catch (WebException e) { var h = e.Response as HttpWebResponse; pause = 0; if (h != null) int.TryParse(h.Headers["Retry-After"], out pause); throw; }
                object[] r = null; try { r = new JavaScriptSerializer { MaxJsonLength = 8000000 }.DeserializeObject(Encoding.UTF8.GetString(b)) as object[]; } catch (ArgumentException) { } catch (InvalidOperationException) { }
                var all = new List<Dictionary<string, object>>(); if (r != null) foreach (object o in r) { var d = o as Dictionary<string, object>; if (d != null) all.Add(d); }
                asked.Add(new KeyValuePair<string, List<Dictionary<string, object>>>(q, all)); if (asked.Count > 8) asked.RemoveAt(0); return all;
            }
        }
        /// <summary>Tartalék: idő nélküli szöveg a lyrics.ovh-ról.</summary>
        static List<Verse> Spare(string title, string artist)
        {
            byte[] b = Covers.Get("https://api.lyrics.ovh/v1/" + Uri.EscapeDataString(artist.Replace('/', ' ')) + "/" + Uri.EscapeDataString(title.Replace('/', ' ')));
            Dictionary<string, object> d = null; try { d = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(b)) as Dictionary<string, object>; } catch (ArgumentException) { } catch (InvalidOperationException) { }
            return d == null ? new List<Verse>() : Plain(Regex.Replace(Covers.Str(d, "lyrics"), @"^\s*Paroles de la chanson[^\n]*\n", ""));
        }

        // ---------- címek: a videók címében gyakran az előadó és egy csomó toldalék is benne van ----------
        static readonly Regex tail = new Regex(@"[\s,.:;*-]+(?:(?:music|lyrics?|official|hivatalos|szöveges|dalszöveges)\s+(?:video|audio|klip|clip|videoklip|videoclip)|official|hivatalos|lyrics?|dalszöveg|videoklip|videoclip|visuali[sz]er|hd|hq|4k|mv)[\s.!*]*$", RegexOptions.IgnoreCase);
        static readonly Regex noise = new Regex("^(?:official|hivatalos|video|videoklip|videoclip|klip|lyrics?|audio|visuali[sz]er|hd|hq|4k|mv|by|x|es|and|feat|ft)$", RegexOptions.IgnoreCase);
        static readonly Regex other = new Regex(@"\b(?:live|remix|acoustic|karaoke|instrumental|demo|sped up|slowed|nightcore|cover)\b", RegexOptions.IgnoreCase);
        /// <summary>Toldalékok, idézőjelek és furcsa kötőjelek nélkül.</summary>
        static string Tidy(string s)
        {
            string t = Regex.Replace(s ?? "", "[\u2010-\u2015\u2212\uFF0D]", "-"); t = Regex.Replace(t, "[\"\u201C\u201D\u201E\u201F\u00AB\u00BB\u300C\u300D\u300E\u300F]", " ");
            string u = Regex.Replace(t, "\\s*(?:\\([^)]*\\)|\\[[^\\]]*\\]|\u3010[^\u3011]*\u3011)", " "); u = Regex.Replace(u, @"\s*[\(\[].*$", ""); u = Regex.Replace(u, "\\s+(?:\\||//|\u2022).*$", ""); u = Regex.Replace(u, @"\s+(?:feat\.?|ft\.?|featuring|prod\.?)\s.*$", "", RegexOptions.IgnoreCase);
            u = Regex.Replace(u, @"\s+-\s+(?:[^-]*\b(?:remaster(?:ed)?|version|edit|mono|stereo)\b[^-]*|live(?:\s+(?:at|from|in|on)\b.*)?)$", "", RegexOptions.IgnoreCase);
            for (string was = null; was != u; ) { was = u; string v = tail.Replace(u, ""); if (v.Trim() != "") u = v; }
            u = Regex.Replace(u, @"\s+", " ").Trim(); return u != "" ? u : Regex.Replace(t, @"\s+", " ").Trim();
        }
        static string Key(string s) { return Covers.Bare(Tidy(s).Replace(" - ", " ")); }
        /// <summary>A csatorna nevéből az előadó: "X - Topic", "XVEVO", "X Official".</summary>
        static string Who(string s) { s = (s ?? "").Trim(); string t = Regex.Replace(s, @"\s*(?:-\s*Topic|VEVO|\bOfficial(?:\s+Channel)?)$", "", RegexOptions.IgnoreCase).Trim(); return t != "" ? t : s; }
        static string First(string a) { string t = Regex.Replace(a, @"\s*(?:\s&\s|,|\sfeat|\sft\.|\sx\s|/|;).*$", "", RegexOptions.IgnoreCase).Trim(); return t != "" ? t : a.Trim(); }
        /// <summary>Cím és előadó párok, a legvalószínűbb elöl.</summary>
        static List<string[]> Names(string title, string artist)
        {
            string t = Tidy(title), a = First(Who(artist)); var l = new List<string[]>(); int cut = t.IndexOf(" - "); if (t == "") return l;
            if (cut > 0) { l.Add(new[] { t.Substring(cut + 3).Trim(), First(t.Substring(0, cut)) }); l.Add(new[] { t.Substring(0, cut).Trim(), First(t.Substring(cut + 3)) }); } else l.Add(new[] { t, a }); return l;
        }
        static List<string> Queries(string title, string artist)
        {
            var l = new List<string>(); var n = Names(title, artist); if (n.Count == 0) return l; string a = First(Who(artist)), t = n[0][0], by = n[0][1];
            if (by != "") l.Add("track_name=" + Uri.EscapeDataString(t) + "&artist_name=" + Uri.EscapeDataString(by));
            l.Add("q=" + Uri.EscapeDataString((by + " " + t).Trim())); l.Add(n.Count > 1 ? "q=" + Uri.EscapeDataString((a + " " + n[1][0]).Trim()) : "track_name=" + Uri.EscapeDataString(t)); return l;
        }
        static bool Cut(ref string s, string word)
        {
            string p = " " + s + " "; int i = word == "" ? -1 : p.IndexOf(" " + word + " ", StringComparison.Ordinal); if (i < 0) return false; s = (p.Substring(0, i) + p.Substring(i + word.Length + 1)).Trim(); return true;
        }
        /// <summary>Ugyanaz a szám-e: az előadó egyezik, és a címből a talált cím meg az előadók levétele után legfeljebb toldalék marad.</summary>
        static bool Fits(Dictionary<string, object> r, string title, string artist)
        {
            string by = Covers.Str(r, "artistName"), rt = Key(Covers.Str(r, "trackName")), ra = Covers.Bare(by), solo = Covers.Bare(First(by)), full = Key(title), a = Covers.Bare(Who(artist)); if (rt == "" || ra == "" || full == "") return false;
            Func<string, bool> same = x => x != "" && (Covers.Meet(ra, x) || Covers.Meet(solo, x) || x.Replace(" ", "") == ra.Replace(" ", "")); bool who = same(a); string own = rt; if (Cut(ref own, ra) && own != "" && rt != full) rt = own; // a tárban is előfordul "előadó - cím"
            if (rt == full) return who; var n = Names(title, artist); if (n.Count > 1) foreach (var p in n) if (Covers.Bare(p[0]) == rt && same(Covers.Bare(p[1]))) return true;
            if (n.Count > 1 && who && Covers.Bare(n[1][0]) == rt) return true; // "cím - valami remix": a Spotify kötőjellel írja a változatot
            string rest = full; if (!Cut(ref rest, rt)) return false; bool named = Cut(ref rest, ra) || Cut(ref rest, solo); if (!who && !named) return false;
            string known = " " + a + " " + ra + " "; foreach (string w in rest.Split(' ')) if (w != "" && !noise.IsMatch(w) && !known.Contains(" " + w + " ")) return false; return true;
        }

        /// <summary>A legjobb találat: egyező cím és előadó, és az időzített szöveg csak akkor, ha a felvétel hossza is stimmel.</summary>
        public static Sheet Pick(List<Dictionary<string, object>> rows, string title, string artist, double seconds)
        {
            double best = double.MinValue; Sheet got = new Sheet();
            foreach (var r in rows)
            {
                if (!Fits(r, title, artist)) continue;
                double len = 0; object v; if (r.TryGetValue("duration", out v) && v != null) try { len = Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch (FormatException) { } catch (InvalidCastException) { }
                double off = seconds > 0 && len > 0 ? Math.Abs(seconds - len) : 2; string sync = Covers.Str(r, "syncedLyrics"), plain = Covers.Str(r, "plainLyrics");
                List<Verse> l = null; bool timed = false; if (sync != "" && off <= 6) { l = Parse(sync); timed = l.Count > 0; } if (!timed) l = Plain(plain != "" ? plain : Regex.Replace(sync, @"\[[^\]]*\]", ""));
                double score = (timed ? 100 : l.Count > 0 ? 40 : 0) - Math.Min(30, off) - (other.IsMatch(Covers.Str(r, "trackName")) != other.IsMatch(title ?? "") ? 5 : 0); if (score <= best) continue; best = score;
                got = new Sheet { Lines = l.Count > 0 ? l : null, Timed = timed, Instrumental = l.Count == 0 && Covers.Str(r, "instrumental") == "True" };
            }
            return got;
        }

        static readonly Regex stamp = new Regex(@"\G\s*\[(\d+):(\d+)(?:[.:](\d+))?\]"), inner = new Regex(@"<\d+:\d+(?:[.:]\d+)?>");
        public static List<Verse> Parse(string s)
        {
            var l = new List<Verse>();
            foreach (string raw in (s ?? "").Split('\n'))
            {
                var at = new List<double>(); int end = 0; for (var m = stamp.Match(raw); m.Success; m = m.NextMatch()) { string f = m.Groups[3].Value; at.Add(int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value) + (f == "" ? 0 : double.Parse("0." + f, CultureInfo.InvariantCulture))); end = m.Index + m.Length; }
                if (at.Count == 0) continue; string text = Regex.Replace(inner.Replace(raw.Substring(end), ""), @"\s+", " ").Trim(); if (text.Trim('♪', '♫', '*', ' ') == "") text = "";
                foreach (double x in at) l.Add(new Verse { At = x, Text = text });
            }
            var order = new List<int>(); for (int i = 0; i < l.Count; i++) order.Add(i); order.Sort((x, y) => l[x].At != l[y].At ? l[x].At.CompareTo(l[y].At) : x.CompareTo(y));
            var o = new List<Verse>(); foreach (int i in order) { var v = l[i]; if (v.Text == "" && o.Count > 0 && o[o.Count - 1].Text == "") continue; o.Add(v); }
            // A rövid szünetek nem kapnak külön sort, a szám végén pedig nincs mire várni.
            for (int i = o.Count - 1; i >= 0; i--) if (o[i].Text == "" && (i == o.Count - 1 || o[i + 1].At - o[i].At < 4)) o.RemoveAt(i);
            if (o.Count > 0 && o[0].Text != "" && o[0].At > 4) o.Insert(0, new Verse { At = 0, Text = "" });
            return o;
        }
        static List<Verse> Plain(string s)
        {
            var l = new List<Verse>(); foreach (string raw in (s ?? "").Split('\n')) { string t = raw.Trim(); if (t != "" || l.Count > 0 && l[l.Count - 1].Text != "") l.Add(new Verse { Text = t }); }
            if (l.Count > 0 && l[l.Count - 1].Text == "") l.RemoveAt(l.Count - 1); return l;
        }

        /// <summary>Sortörés szóközöknél; a túl hosszú szó egyben marad.</summary>
        public static List<string> Wrap(string s, float most, Func<string, float> width)
        {
            var l = new List<string>(); if (width(s) <= most) { l.Add(s); return l; }
            string line = ""; foreach (string w in s.Split(' ')) { string n = line == "" ? w : line + " " + w; if (line != "" && width(n) > most) { l.Add(line); line = w; } else line = n; } l.Add(line); return l;
        }
    }
}
