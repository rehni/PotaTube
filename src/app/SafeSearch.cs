// Search in YouTube's restricted mode for the Young mode: one query returns about 20 videos and all of them are allowed there,
// so YouTube does not have to be asked about the audience of each one (Audience in Settings.cs).
// It reads an undocumented YouTube answer. When it breaks, or YouTube stops respecting the restriction, the caller searches with yt-dlp and asks about each video as before.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PotaTube
{
    public static class SafeSearch
    {
        // popular videos the restricted mode does not allow; one of them has to be found without the restriction and missing with it
        static readonly string[] blockedSamples = { "oorVWW9ywG0", "KY44zvhWhp4", "jJdlgKzVsnI" };
        const int PagePause = 1;      // seconds between queries
        static readonly object sync = new object();
        static DateTime verified = DateTime.MinValue;
        static bool works;
        public static int Queries;       // asked since the start, for the log

        // Videos YouTube allows in the restricted mode, at most count. null = it cannot be trusted now, use the other way.
        public static List<Video> Find(string query, int count, string language, string source, Func<bool> stop)
        {
            try
            {
                if (!Works(stop)) return null;
                var list = new List<Video>(); var known = new HashSet<string>(); string next = null; int read = 0;
                do
                {
                    if (read > 0) { if (!Files.Wait(PagePause, stop)) break; }
                    object page;
                    try { page = Ask(query, next, language, true); }
                    catch (Exception e) { if (read == 0 || YouTubePause.Says(e)) throw; break; }       // the first pages are enough
                    int before = read;
                    foreach (var r in All(page, "videoRenderer"))
                    {
                        if (read >= count) break;
                        read++;
                        var v = Read(r, source);
                        if (v != null && known.Add(v.id)) list.Add(v);
                    }
                    if (read == before) break;
                    next = All(page, "continuationItemRenderer").SelectMany(c => All(c, "continuationCommand")).Select(c => Text(c, "token")).FirstOrDefault(t => t != null);
                } while (next != null && read < count && !stop());
                return list;
            }
            catch (Exception e)
            {
                if (YouTubePause.Says(e)) YouTubePause.Set("search");
                Files.Log("refresh.log", "  search in the restricted mode: " + Files.Why(e));
                return null;
            }
        }

        // Does YouTube still leave out what the restricted mode does not allow? Remembered for 6 hours.
        static bool Works(Func<bool> stop)
        {
            lock (sync)
            {
                if ((DateTime.Now - verified).TotalHours < 6) return works;
                bool ok = false;
                foreach (var id in blockedSamples)
                {
                    if (stop()) return false;
                    if (!Ids(Ask(id, null, "en", false)).Contains(id)) continue;       // deleted, or the answer cannot be read
                    if (!Files.Wait(PagePause, stop)) return false;
                    if (!Ids(Ask(id, null, "en", true)).Contains(id)) { ok = true; break; }
                }
                works = ok; verified = DateTime.Now;
                if (!ok) Files.Log("refresh.log", "  the restricted mode of the search cannot be confirmed, each video is asked about");
                return ok;
            }
        }
#if TEST
        public static bool Ignored;       // as if YouTube ignored the restriction
        public static void Forget() { verified = DateTime.MinValue; }
#endif
        static HashSet<string> Ids(object page) { return new HashSet<string>(All(page, "videoRenderer").Select(v => Text(v, "videoId")).Where(x => x != null)); }

        static object Ask(string query, string next, string language, bool restricted)
        {
            Interlocked.Increment(ref Queries);
#if TEST
            if (Ignored) restricted = false;
#endif
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 300 };
            var body = new Dictionary<string, object> {
                { "context", new Dictionary<string, object> {
                    { "client", new Dictionary<string, object> { { "clientName", "WEB" }, { "clientVersion", Audience.ClientVersion }, { "hl", language } } },
                    { "user", new Dictionary<string, object> { { "enableSafetyMode", restricted } } } } } };
            if (next != null) body["continuation"] = next;
            else { body["query"] = query; body["params"] = "EgIQAQ=="; }       // only videos, no channels and playlists
            string t = Audience.Post("search", json.Serialize(body));
            if (!t.Contains("\"responseContext\"")) throw new Exception("unexpected response");
            return json.DeserializeObject(t);
        }

        static Video Read(object r, string source)
        {
            string id = Text(r, "videoId"); int length = Seconds(Text(Get(r, "lengthText"), "simpleText"));
            if (id == null || id.Length != 11 || !Refresher.LengthFits(length, source)) return null;       // a live stream has no length
            var owner = Get(r, "ownerText") ?? Get(r, "longBylineText");
            var channel = All(owner, "browseEndpoint").Select(b => Text(b, "browseId")).FirstOrDefault();
            return new Video { id = id, title = Runs(Get(r, "title")), channel = Runs(owner), channelId = channel ?? "", duration = length, source = source, added = DateTime.Now.ToString("o"), audience = Audience.Allowed };
        }
        // "1:02:03"; some languages write other separators or digits
        static int Seconds(string t)
        {
            int s = 0;
            foreach (Match m in Regex.Matches(t ?? "", @"\d+")) s = s * 60 + m.Value.Aggregate(0, (n, c) => n * 10 + (int)char.GetNumericValue(c));
            return s;
        }

        // reading of the answer
        internal static object Get(object o, string key) { var d = o as IDictionary<string, object>; object x; return d != null && d.TryGetValue(key, out x) ? x : null; }
        static string Text(object o, string key) { return Get(o, key) as string; }
        internal static string Runs(object o)
        {
            var runs = Get(o, "runs") as IEnumerable;
            return runs == null ? Text(o, "simpleText") ?? "" : string.Concat(runs.Cast<object>().Select(r => Text(r, "text")));
        }
        internal static IEnumerable<object> All(object o, string key)
        {
            var d = o as IDictionary<string, object>;
            if (d != null)
            {
                foreach (var x in d) if (x.Key == key) yield return x.Value; else foreach (var y in All(x.Value, key)) yield return y;
                yield break;
            }
            var a = o as object[];
            if (a != null) foreach (var x in a) foreach (var y in All(x, key)) yield return y;
        }
    }
}
