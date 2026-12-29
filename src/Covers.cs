using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Suttogas
{
    /// <summary>
    /// A böngésző csak egy kicsi borítót ad át a Windowsnak. Ez megkeresi ugyanazt nagyban (Apple Music, aztán Deezer).
    /// Mellette a műfajt és a dalszöveg szavait is lekérdezi a hangulathoz (Apple, LRCLIB). Az előadót és a címet küldi el, az Apple-nek a Windows régióját is. A találatot összeveti a kicsi képpel, így idegen borító nem kerülhet a helyére.
    /// </summary>
    static class Covers
    {
        public class Found { public string Song; public byte[] Data; }
        public class Tag { public string Song; public float[] Points; }
        public static volatile Found Ready; public static volatile Tag Told; // Told: mit árul el a műfaj és a dalszöveg a hangulatról
        class Cand { public string Title, Artist, Small, Big, Genre = ""; public float[] Look; }

        static string dir; static int turn; static readonly object gate = new object();
        static string listFor = ""; static readonly List<Cand> list = new List<Cand>(); static int asked;

        public static void Load(string where) { dir = Path.Combine(where, "covers"); ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }

        /// <summary>Háttérben keres; az eredmény a Ready mezőbe kerül. Új kérés a régit érvényteleníti.</summary>
        public static void Want(string song, string title, string artist, byte[] small)
        {
            int mine = Interlocked.Increment(ref turn);
            new Thread(() =>
            {
                lock (gate)
                {
                    if (mine != turn) return;
                    try { var b = Find(song, title, artist, small, () => mine != turn); if (b != null && mine == turn) Ready = new Found { Song = song, Data = b }; } catch (Exception) { } // hálózat nélkül marad a kicsi kép
                    if (mine != turn || Told != null && Told.Song == song || MoodNotes.Known(song) >= 0) return;
                    try { Told = new Tag { Song = song, Points = MoodSense.Guess(Genre(song, title, artist), Lyrics(title, artist)) }; } catch (Exception) { }
                }
            }) { IsBackground = true, Name = "borito" }.Start();
        }

        public static byte[] Find(string song, string title, string artist, byte[] small, Func<bool> stop)
        {
            bool wide; float[] look = Look(small, out wide);
            string file = dir == null ? null : Path.Combine(dir, Name(song) + ".jpg");
            if (file != null && File.Exists(file)) { var b = File.ReadAllBytes(file); bool w; if (look == null || wide || Same(look, Look(b, out w))) return b; }

            string t = Bare(title), a = Bare(artist); if (t == "") return null;
            if (listFor != song) { listFor = song; list.Clear(); asked = 0; }
            for (int i = 0; ; i++)
            {
                while (i >= list.Count) { if (asked >= 3 || stop()) return null; Ask(asked++, t, a); }
                if (stop()) return null; var c = list[i];
                if (look != null && !wide)
                {
                    if (c.Look == null) { bool w; try { c.Look = Look(Get(c.Small), out w); } catch (WebException) { } if (c.Look == null) c.Look = new float[0]; }
                    if (!Same(look, c.Look)) continue;
                }
                else if (Bare(c.Title) != t || !Meet(Bare(c.Artist), a)) continue; // nincs mihez hasonlítani: a névnek kell pontosan egyeznie
                byte[] big; try { big = Get(c.Big); } catch (WebException) { continue; }
                if (file != null) Keep(file, big); return big;
            }
        }

        // ---------- műfaj és dalszöveg a hangulathoz ----------
        public static string Genre(string song, string title, string artist)
        {
            string t = Bare(title), a = Bare(artist); if (listFor != song) { listFor = song; list.Clear(); asked = 0; } if (asked == 0) Ask(asked++, t, a);
            foreach (var c in list) if (c.Genre != "" && Bare(c.Title) == t && Meet(Bare(c.Artist), a)) return c.Genre;
            foreach (var c in list) if (c.Genre != "" && Meet(Bare(c.Artist), a)) return c.Genre; return "";
        }
        /// <summary>Az LRCLIB szabad dalszövegtárából a szavak megoszlása. Magát a szöveget nem tartja meg.</summary>
        public static float[] Lyrics(string title, string artist)
        {
            try { foreach (var o in Lyric.Rows(title, artist)) { var w = Words.Score(Str(o, "plainLyrics")); if (w != null) return w; } } catch (WebException) { } return null;
        }

        // ---------- keresés ----------
        static void Ask(int where, string t, string a)
        {
            string q = Uri.EscapeDataString((a + " " + t).Trim()); var js = new JavaScriptSerializer { MaxJsonLength = 4000000 };
            try
            {
                if (where < 2)
                {
                    string land = RegionInfo.CurrentRegion.TwoLetterISORegionName; if (where == 1 && land == "US") return;
                    var r = (Dictionary<string, object>)js.DeserializeObject(Encoding.UTF8.GetString(Get("https://itunes.apple.com/search?media=music&entity=song&limit=12&country=" + (where == 0 ? land : "US") + "&term=" + q)));
                    foreach (Dictionary<string, object> o in (IEnumerable)r["results"]) { string s = Str(o, "artworkUrl100"); if (s != "") Put(Str(o, "trackName"), Str(o, "artistName"), s, s.Replace("100x100bb", "1000x1000bb"), Str(o, "primaryGenreName")); }
                }
                else
                {
                    var r = (Dictionary<string, object>)js.DeserializeObject(Encoding.UTF8.GetString(Get("https://api.deezer.com/search?limit=12&q=" + q)));
                    foreach (Dictionary<string, object> o in (IEnumerable)r["data"]) { var al = (Dictionary<string, object>)o["album"]; string s = Str(al, "cover_medium"), b = Str(al, "cover_xl"); if (s != "" && b != "") Put(Str(o, "title"), Str((Dictionary<string, object>)o["artist"], "name"), s, b); }
                }
            }
            catch (WebException) { } catch (KeyNotFoundException) { } catch (ArgumentException) { } catch (InvalidCastException) { }
        }
        static void Put(string t, string a, string small, string big, string genre = "") { foreach (var c in list) if (c.Small == small) return; list.Add(new Cand { Title = t, Artist = a, Small = small, Big = big, Genre = genre }); }
        public static string Str(Dictionary<string, object> o, string k) { object v; return o.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }

        public static byte[] Get(string url)
        {
            if (!url.StartsWith("https://")) throw new WebException("https");
            var q = (HttpWebRequest)WebRequest.Create(url); q.Timeout = q.ReadWriteTimeout = 7000; q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var r = q.GetResponse()) using (var s = r.GetResponseStream()) using (var m = new MemoryStream())
            {
                var b = new byte[16384]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > 8000000) throw new WebException("nagy"); }
                return m.ToArray();
            }
        }

        // ---------- összevetés ----------
        /// <summary>A cím lényege: zárójeles toldalékok, ékezetek és írásjelek nélkül.</summary>
        public static string Bare(string s)
        {
            s = Regex.Replace(s ?? "", @"\s*[\(\[][^\)\]]*[\)\]]", ""); s = Regex.Replace(s, @"\s+-\s+.*(remaster|version|edit|live|mono|stereo).*$", "", RegexOptions.IgnoreCase); s = Regex.Replace(s, @"\s+(feat\.|ft\.).*$", "", RegexOptions.IgnoreCase);
            var b = new StringBuilder(); foreach (char c in s.Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : c == '\'' || c == '’' ? '\0' : ' ');
            return Regex.Replace(b.ToString().Replace("\0", ""), @"\s+", " ").Trim();
        }
        public static bool Meet(string a, string b) { return a != "" && b != "" && (" " + a + " ").Contains(" " + b + " ") || (" " + b + " ").Contains(" " + a + " ") && a != ""; }

        const int G = 12;
        /// <summary>A kép 12×12 pontra kicsinyítve. wide: nem négyzetes, tehát videó képe, nem borító.</summary>
        static float[] Look(byte[] raw, out bool wide)
        {
            wide = false; if (raw == null || raw.Length == 0) return null;
            try
            {
                using (var ms = new MemoryStream(raw)) using (var img = Image.FromStream(ms)) using (var b = new Bitmap(G, G, PixelFormat.Format24bppRgb))
                {
                    wide = Math.Abs(img.Width - img.Height) > .08f * Math.Max(img.Width, img.Height); int s = Math.Min(img.Width, img.Height);
                    using (var g = Graphics.FromImage(b)) using (var ia = new ImageAttributes()) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(img, new Rectangle(0, 0, G, G), (img.Width - s) / 2, (img.Height - s) / 2, s, s, GraphicsUnit.Pixel, ia); }
                    var v = new float[G * G * 3]; for (int i = 0; i < G * G; i++) { var c = b.GetPixel(i % G, i / G); v[i * 3] = c.R / 255f; v[i * 3 + 1] = c.G / 255f; v[i * 3 + 2] = c.B / 255f; }
                    return v;
                }
            }
            catch (ArgumentException) { return null; }
        }
        /// <summary>Átlagos eltérés 0 és 1 között; a képek saját kontrasztjához mérve kell kicsinek lennie.</summary>
        public static float Apart(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return 1; float d = 0, m = 0, s = 0; foreach (float x in a) m += x / a.Length;
            for (int i = 0; i < a.Length; i++) { d += Math.Abs(a[i] - b[i]) / a.Length; s += Math.Abs(a[i] - m) / a.Length; }
            return d / Math.Max(.08f, s);
        }
        static bool Same(float[] a, float[] b) { return Apart(a, b) < .3f; }
        public static float Apart(byte[] a, byte[] b) { bool w; return Apart(Look(a, out w), Look(b, out w)); }

        // ---------- tár: az utolsó 150 borító, hogy ne kelljen újra letölteni ----------
        public static string Name(string song) { using (var h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(song)), 0, 10).Replace("-", ""); }
        static void Keep(string file, byte[] b)
        {
            try
            {
                Directory.CreateDirectory(dir); File.WriteAllBytes(file, b); var all = new DirectoryInfo(dir).GetFiles("*.jpg"); if (all.Length <= 150) return;
                Array.Sort(all, (x, y) => x.LastWriteTimeUtc.CompareTo(y.LastWriteTimeUtc)); for (int i = 0; i < all.Length - 150; i++) all[i].Delete();
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
