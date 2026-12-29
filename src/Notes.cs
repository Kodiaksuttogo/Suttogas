using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Suttogas
{
    class Memo { public string Text; public DateTime Made, Due; } // Due: MinValue = sima jegyzet

    /// <summary>Jegyzetek és emlékeztetők egy szövegfájlban, a program mellett. Nem mennek sehová.</summary>
    static class Notes
    {
        public static readonly List<Memo> All = new List<Memo>(); static string path; static Memo gone; static int goneAt; public static Action Changed; public static bool Saved = true; // Saved: sikerült a legutóbbi mentés

        public static void Load(string dir)
        {
            path = Path.Combine(dir, "notes.txt"); All.Clear();
            try
            {
                foreach (var line in File.ReadAllLines(path))
                {
                    var p = line.Split(new[] { '|' }, 3); long a, b; if (p.Length < 3 || !long.TryParse(p[0], out a) || !long.TryParse(p[1], out b) || a < 0 || b < 0 || a > DateTime.MaxValue.Ticks || b > DateTime.MaxValue.Ticks) continue;
                    All.Add(new Memo { Made = new DateTime(a), Due = new DateTime(b), Text = p[2] });
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static void Save()
        {
            var l = new List<string>(); foreach (var m in All) l.Add(m.Made.Ticks + "|" + m.Due.Ticks + "|" + m.Text);
            // Előbb külön fájlba ír, hogy egy áramszünet ne vihesse el a régi jegyzeteket.
            Saved = Cfg.Write(path, l.ToArray());
            if (Changed != null) Changed();
        }
        public static Memo Add(string text, DateTime due) { var m = new Memo { Text = text.Replace('\r', ' ').Replace('\n', ' ').Trim(), Made = DateTime.Now, Due = due }; All.Insert(0, m); Save(); return m; }
        public static void Remove(Memo m) { goneAt = All.IndexOf(m); if (goneAt < 0) return; gone = m; All.RemoveAt(goneAt); Save(); }
        public static bool Undo() { if (gone == null) return false; All.Insert(Math.Min(goneAt, All.Count), gone); gone = null; Save(); return true; }

        /// <summary>A lejárt emlékeztető; utána sima jegyzetként marad meg.</summary>
        public static Memo Ring() { foreach (var m in All) if (m.Due != DateTime.MinValue && m.Due <= DateTime.Now) { m.Due = DateTime.MinValue; Save(); return m; } return null; }
        public static void Snooze(Memo m, int min) { m.Due = DateTime.Now.AddMinutes(min); Save(); }
        /// <summary>A legközelebbi emlékeztető, ha 12 órán belül esedékes.</summary>
        public static string Soon()
        {
            Memo n = null; foreach (var m in All) if (m.Due != DateTime.MinValue && (n == null || m.Due < n.Due)) n = m;
            return n == null || (n.Due - DateTime.Now).TotalHours > 12 ? null : n.Due.ToString("HH:mm") + "  " + n.Text;
        }
        public static string When(DateTime d)
        {
            int days = (d.Date - DateTime.Today).Days; string t = d.ToString("HH:mm"); return days == 0 ? t : days == 1 ? L.F("Tomorrow {0}", t) : days > 1 && days < 7 ? L.Weekday(d) + " " + t : L.Date(d) + " " + t;
        }

        /// <summary>Időpont a szöveg elején vagy végén: "20m tea", "1h30m", "18:30 call", "tomorrow 9am post", "call mom at 18:30". A maradék a teendő.</summary>
        public static bool Parse(string s, out DateTime due, out string rest)
        {
            if (Front(s, out due, out rest)) return true; string r;
            s = s.Trim(); foreach (Match m in Regex.Matches(s, @"\s+(?=(?:in|at|um|à|alle|às|la|o|v|saat|в|о|" + Morrow + @")\s)", RegexOptions.IgnoreCase)) if (Front(s.Substring(m.Index), out due, out r) && r == "") { rest = Tail(Regex.Replace(s.Substring(0, m.Index), @"^me\s+", "", RegexOptions.IgnoreCase), 0); return true; }
            due = DateTime.MinValue; return false;
        }
        const string Morrow = "tomorrow|holnap|morgen|mañana|demain|domani|amanhã|jutro|zítra|mâine|yarın|завтра";
        static bool Front(string s, out DateTime due, out string rest)
        {
            due = DateTime.MinValue; s = Regex.Replace(s.Trim(), @"^(me\s+)?((in|at|um|à|alle|às|la|o|v|w|saat|в|о|через)\s+)?", "", RegexOptions.IgnoreCase); rest = s; DateTime now = DateTime.Now;
            var m = Regex.Match(s, @"^(?:(\d{1,3})\s*(?:hours?|hrs?|h|óra|std|stunden?|horas?|heures?|ore|ora|oră|godz|hod|saat|sa|год|ч)(?!\p{L}))?\s*(?:(\d{1,4})\s*(?:minutes?|mins?|m|perc|minuten|minutos?|minuti|minuto|minut[ay]?|dk|хв|мин|м)(?!\p{L}))?", RegexOptions.IgnoreCase);
            if (m.Success && m.Length > 0 && (m.Groups[1].Success || m.Groups[2].Success))
            {
                int min = (m.Groups[1].Success ? int.Parse(m.Groups[1].Value) * 60 : 0) + (m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0); if (min < 1) return false;
                due = now.AddMinutes(min); rest = Tail(s, m.Length); return true;
            }
            m = Regex.Match(s, "^(" + Morrow + @")?\s*(?:at\s+)?(\d{1,2})(?:[:.](\d{2}))?\s*(am|pm)?(?![\p{L}\d:.])", RegexOptions.IgnoreCase); if (!m.Success || !m.Groups[3].Success && !m.Groups[4].Success) return false;
            int h = int.Parse(m.Groups[2].Value), mi = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0; if (m.Groups[4].Success) { if (h < 1 || h > 12) return false; h = h % 12 + (m.Groups[4].Value.ToLowerInvariant() == "pm" ? 12 : 0); } if (h > 23 || mi > 59) return false;
            due = now.Date.AddHours(h).AddMinutes(mi); if (m.Groups[1].Success) due = due.AddDays(1); else if (due <= now) due = due.AddDays(1); rest = Tail(s, m.Length); return true;
        }
        static string Tail(string s, int n) { return Regex.Replace(s.Substring(n).Trim(), @"^(to|that|hogy|dass|że|że|că)\s+", "", RegexOptions.IgnoreCase); }
    }
}
