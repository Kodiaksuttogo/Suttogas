using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Suttogas
{
    /// <summary>
    /// Mennyire szomorú, sötét, álmodozó, vidám vagy dühös egy dalszöveg: szavakat számol, angolul és magyarul.
    /// A szöveget csak a memóriában nézi át, nem jeleníti meg és nem menti el.
    /// </summary>
    static class Words
    {
        public const int Kinds = 5; // szomorú, sötét, álmodozó, vidám, dühös
        static readonly string[] Lists =
        {
            "cry cries cried crying tear tears lonely lonesome alone goodbye hurt hurts hurting pain painful broken heartbreak gone lost lose losing miss missed missing sorry die dies dying dead death grave sad sadness sorrow empty leave leaving left fade fading forget regret ache aching wish without ashes weep weeping apart nobody helpless hopeless worthless tired cold sir sirok sirsz sirtam konny konnyek konnyeim egyedul maganyos magany faj fajt fajdalom hianyzol hianyzik vege elment elmentel elmult meghal meghalok halal szomoru elveszett bucsu ures osszetort osszetorve sajnalom nelkuled bant kar elveszitettelek",
            "dark darkness shadow shadows midnight devil sin sins smoke smoking drug drugs crawl crawling secret secrets lie lies ghost ghosts haunt haunted haunting temptation wicked whiskey drunk poison crave creep strange stranger danger cigarette cigarettes trouble demons demon velvet desire sotet sotetseg arnyek arnyak fust bun bunos ordog titok titkok hazugsag ejfel reszeg mereg hideg cigi vagy idegen",
            "dream dreams dreaming dreamer sleep sleeping asleep moon moonlight star stars sky skies float floating sea ocean heaven space cloud clouds drift drifting wave waves breathe slowly softly quiet silence whisper wind river lullaby alom almok almodom almodban csillag csillagok hold eg felho felhok tenger csend lassan aludj szel hullam",
            "happy happiness sunshine sun sunny dance dancing smile smiling good party clap shine shining summer celebrate fun beautiful joy sing singing bright alright fine feeling laugh laughing wonderful morning together boldog boldogsag nap napfeny nyar tanc tancolj tancolok mosoly buli jo szep orom nevet nevetunk egyutt reggel",
            "kill kills killed hate hatred fight fighting war blood bleed bleeding burn burning fire scream screaming rage gun guns fear hell destroy bury enemy madness suicide bullet bullets fuck fucking break breaking pressure violence anger angry fist revenge crush gyulol gyulollek harc haboru ver verzik tuz ol pokol duh fegyver ordit ordits bosszu felelem",
        };
        static readonly Dictionary<string, int> map = new Dictionary<string, int>();
        static Words() { for (int k = 0; k < Kinds; k++) foreach (var w in Lists[k].Split(' ')) if (!map.ContainsKey(w)) map[w] = k; }

        /// <summary>Száz szóra jutó találatok fajtánként. Null, ha túl rövid a szöveg.</summary>
        public static float[] Score(string text)
        {
            var hit = new float[Kinds]; int n = 0; var b = new StringBuilder();
            foreach (char c in ((text ?? "") + " ").Normalize(NormalizationForm.FormD))
            {
                if (char.IsLetter(c)) { b.Append(char.ToLowerInvariant(c)); continue; }
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == '\'' || c == '’') continue;
                if (b.Length == 0) continue; int k; n++; if (map.TryGetValue(b.ToString(), out k)) hit[k]++; b.Length = 0;
            }
            if (n < 25) return null; for (int k = 0; k < Kinds; k++) hit[k] *= 100f / n; return hit;
        }
    }
}
