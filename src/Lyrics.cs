using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Rima
{
    sealed class LyricLine
    {
        public double T, End;
        public string Text;
        public bool Gap { get { return Text.Length == 0; } }
    }
    enum LyricState
    {
        Off,
        Loading,
        Ready,
        None,
        Instrumental,
        Error
    }
    sealed class LyricDoc
    {
        public LyricState State;
        public bool Synced;
        public List<LyricLine> Lines = new List<LyricLine>();
    }

    // Lyrics come from LRCLIB (an open archive, no account needed). Only the title, artist, album and duration are sent.
    static class Lyrics
    {
        static readonly HttpClient http = Client();
        static readonly Dictionary<string, LyricDoc> cache = new Dictionary<string, LyricDoc>();
        static HttpClient Client()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("Rima/" + Program.Version + " (" + Program.Url + ")");
            return c;
        }

        public static async Task<LyricDoc> Find(Track t)
        {
            LyricDoc d;
            string key = t.Title + "|" + t.Artist + "|" + t.Album;
            lock (cache) if (cache.TryGetValue(key, out d)) return d;
            try
            {
                d = await Fetch(t);
            }
            catch (Exception)
            {
                return new LyricDoc { State = LyricState.Error };
            }
            lock (cache)
            {
                if (cache.Count > 200) cache.Clear();
                cache[key] = d;
            }
            return d;
        }

        // Suffixes such as "(feat. X)", "- Remastered 2011" or "[Live]" break the search.
        public static string Clean(string s)
        {
            string r = Regex.Replace(s, @"\s*[\(\[][^\)\]]*(feat|ft\.|with|remaster|version|edit|live|mono|stereo|deluxe|bonus|explicit)[^\)\]]*[\)\]]", "",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            r = Regex.Replace(r, @"\s+-\s+.*(remaster|version|edit|live|mono|stereo|mix|bonus).*$", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                    .Trim();
            return r.Length > 0 ? r : s;
        }
        static string FirstArtist(string a)
        {
            var p = Regex.Split(a, @"\s*(?:,|;|&|\bfeat\.?|\bft\.)\s*", RegexOptions.IgnoreCase);
            return p[0].Length > 0 ? p[0] : a;
        }
        static string Q(string s)
        {
            return Uri.EscapeDataString(s);
        }

        static async Task<object> Get(string path)
        {
            using (var r = await http.GetAsync("https://lrclib.net/api/" + path))
            {
                if ((int)r.StatusCode == 404) return null;
                r.EnsureSuccessStatusCode();
                return new JavaScriptSerializer { MaxJsonLength = 20000000 }.DeserializeObject(await r.Content.ReadAsStringAsync());
            }
        }

        static async Task<LyricDoc> Fetch(Track t)
        {
            Dictionary<string, object> hit = null;
            LyricDoc plain = null;
            if (t.Dur > 0)
                hit = await Get("get?track_name=" + Q(t.Title) + "&artist_name=" + Q(t.Artist) + "&album_name=" + Q(t.Album) +
                                "&duration=" + Math.Round(t.Dur).ToString(CultureInfo.InvariantCulture)) as Dictionary<string, object>;
            if (hit != null)
            {
                var d = Parse(hit, t.Dur);
                if (d.Synced || d.State == LyricState.Instrumental) return d;
                if (d.State == LyricState.Ready) plain = d;
            }
            var list = await Get("search?track_name=" + Q(Clean(t.Title)) + "&artist_name=" + Q(FirstArtist(t.Artist))) as object[];
            double best = double.MaxValue;
            hit = null;
            if (list != null)
                foreach (var o in list)
                {
                    var m = o as Dictionary<string, object>;
                    if (m == null) continue;
                    double off = Math.Abs(Num(m, "duration") - t.Dur), score = off + (Str(m, "syncedLyrics") == "" ? 1000 : 0);
                    if (t.Dur > 0 && off > 4 && Str(m, "syncedLyrics") != "") score += 500; // if the duration doesn't match, neither will the timing
                    if (score < best)
                    {
                        best = score;
                        hit = m;
                    }
                }
            if (hit != null && best < 400) return Parse(hit, t.Dur);
            if (plain != null) return plain;
            if (hit != null)
            {
                var m = new Dictionary<string, object>(hit);
                m["syncedLyrics"] = null;
                if (Str(m, "plainLyrics") != "") return Parse(m, t.Dur);
            }
            return new LyricDoc { State = LyricState.None };
        }
        static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? v.ToString() : "";
        }
        static double Num(Dictionary<string, object> d, string k)
        {
            object v;
            return d.TryGetValue(k, out v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : 0;
        }

        static LyricDoc Parse(Dictionary<string, object> m, double dur)
        {
            object ins;
            if (m.TryGetValue("instrumental", out ins) && ins is bool && (bool)ins) return new LyricDoc { State = LyricState.Instrumental };
            return FromText(Str(m, "syncedLyrics"), Str(m, "plainLyrics"), dur);
        }

        public static LyricDoc FromText(string lrc, string plain, double dur)
        {
            var d = new LyricDoc { State = LyricState.Ready };
            var raw = new List<LyricLine>();
            foreach (var line in lrc.Split('\n'))
            {
                var ms = Regex.Matches(line, @"\[(\d+):(\d+(?:[.:]\d+)?)\]");
                if (ms.Count == 0) continue;
                var last = ms[ms.Count - 1];
                string text = Regex.Replace(line.Substring(last.Index + last.Length), @"<\d+:\d+(\.\d+)?>", "").Trim();
                if (text == "♪") text = "";
                foreach (Match x in ms)
                    raw.Add(
                        new LyricLine { T = int.Parse(x.Groups[1].Value) * 60 + double.Parse(x.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture),
                            Text = text });
            }
            raw.Sort((a, b) => a.T.CompareTo(b.T));
            if (raw.Exists(l => !l.Gap))
            {
                // Long passages without lyrics are shown as three dots, short ones are skipped.
                d.Synced = true;
                if (raw[0].T > 5) raw.Insert(0, new LyricLine { T = 0, Text = "" });
                for (int i = 0; i < raw.Count; i++)
                {
                    double end = i + 1 < raw.Count ? raw[i + 1].T : dur > raw[i].T ? dur : raw[i].T + 8;
                    raw[i].End = end;
                    if (raw[i].Gap && (end - raw[i].T < 5 || i == raw.Count - 1)) continue;
                    d.Lines.Add(raw[i]);
                }
                return d;
            }
            foreach (var line in plain.Replace("\r", "").Split('\n')) d.Lines.Add(new LyricLine { Text = line.Trim() });
            while (d.Lines.Count > 0 && d.Lines[d.Lines.Count - 1].Gap) d.Lines.RemoveAt(d.Lines.Count - 1);
            if (d.Lines.Count == 0) d.State = LyricState.None;
            return d;
        }
    }
}
