// Songs in the Young mode: any, also modern ones, but not with explicit lyrics. YouTube's restricted mode does not care about lyrics
// (it allows even videos named "Explicit"), but YouTube Music marks explicit songs. The mark is only at the song, not at its video,
// so the song is looked up there by the title of the video. A song that is not found, or a long mix of songs, is not offered.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace PotaTube
{
    public static class Songs
    {
        // values of Video.audience, only in Young: checked and without the mark / with it or not found / waits for the check
        public const string Clean = "song", Explicit = "explicit", Unchecked = "unchecked";
        public static bool Is(string audience) { return audience == Clean || audience == Explicit || audience == Unchecked; }
        public const int MinSeconds = 90, MaxSeconds = 10 * 60;
        const string ClientVersion = "1.20261216.01.00", OnlySongs = "EgWKAQIIAWoKEAkQBRAKEAMQBA==";

        static bool Allowed(Video v) { return v.audience == Audience.Allowed || v.audience == "general"; }
        // certainly a song: it is offered only when it is found without the mark
        static bool Sure(Video v) { return v.audience == Unchecked || (Allowed(v) && Picker.LooksLikeSong(v.title + " " + v.channel)); }
        // "Artist - Song" without any other word of a song: refused only when it is found with the mark, otherwise it is something else
        static bool Maybe(Video v) { return Allowed(v) && v.duration <= MaxSeconds && Regex.IsMatch(v.title ?? "", @"^.{2,60}\s[-\u2013\u2014]\s.{2,}"); }
        public static bool NeedsCheck(Video v) { return Sure(v) || Maybe(v); }
        public static List<Video> ToCheck(IEnumerable<Video> videos) { return videos.Where(NeedsCheck).OrderBy(v => Sure(v) ? 0 : 1).ToList(); }

        // Checks the videos and calls done(video, Clean or Explicit); one that could not be asked about waits for the next time. Returns how many were checked.
        public static int CheckAll(IList<Video> videos, Func<bool> stop, Action<Video, string> done, int parallel, int pause)
        {
            int next = -1, n = 0, failures = 0;
            var threads = Enumerable.Range(0, Math.Min(parallel, videos.Count)).Select(x => new Thread(() =>
            {
                for (int i; (i = Interlocked.Increment(ref next)) < videos.Count && !stop() && failures < 3; )
                    try
                    {
                        var v = videos[i];
                        bool mix = v.duration > MaxSeconds, sure = Sure(v);
                        string answer = mix ? Unchecked : Judge(v.title, v.channel, Find(v.title, v.channel));
                        done(v, answer == Unchecked ? (sure ? Explicit : Clean) : answer);
                        Interlocked.Increment(ref n);
                        if (!mix && pause > 0) Thread.Sleep(pause);
                    }
                    catch (Exception e)
                    {
                        if (YouTubePause.Says(e)) { failures = 3; YouTubePause.Set("songs"); }
                        else if (Interlocked.Increment(ref failures) == 3) Files.Log("refresh.log", "  songs cannot be checked, they are not offered: " + Files.Why(e));
                    }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "songs" }).ToList();
            threads.ForEach(t => t.Start()); threads.ForEach(t => t.Join());
            return n;
        }

        public class Song { public string Title, Artists; public bool Marked; }

        // The song of the video is among the found ones when its title and one of its artists are in the title or the channel of the video.
        // Several versions of it: one with the mark is enough to refuse. The song is not there, but most songs of the artist have the mark: refused too.
        // Unchecked = nothing is known about it.
        public static string Judge(string title, string channel, List<Song> found)
        {
            string t = Plain(title), all = Plain(title + " " + channel);
            var artist = found.Where(s => Regex.Split(s.Artists, @",|&| x | feat\.? ").Any(a => Plain(a).Length > 2 && all.Contains(Plain(a)))).ToList();
            var same = artist.Where(s => { string name = Plain(Regex.Replace(s.Title, @"[\(\[].*$| - .*$", "")); return name.Length > 2 && t.Contains(name); }).ToList();
            if (same.Count > 0) return same.Any(s => s.Marked) ? Explicit : Clean;
            return artist.Count >= 2 && artist.Count(s => s.Marked) * 2 > artist.Count ? Explicit : Unchecked;
        }
        // only letters and digits without accents, words between spaces, so that whole words are compared
        static string Plain(string s)
        {
            var sb = new StringBuilder(" ");
            foreach (char c in (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == '\'' || c == '\u2019') continue;
                else sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
            return " " + Regex.Replace(sb.ToString(), " +", " ").Trim() + " ";
        }

        public static List<Song> Find(string title, string channel)
        {
            // the name of the artist may be only in the name of the channel ("Ewa Farna - Topic")
            string query = channel != null && channel.EndsWith(" - Topic") ? channel.Substring(0, channel.Length - 8) + " " + title : title;
            var json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 300 };
            string t = Audience.PostTo("https://music.youtube.com", "search", json.Serialize(new Dictionary<string, object> {
                { "context", new Dictionary<string, object> { { "client", new Dictionary<string, object> { { "clientName", "WEB_REMIX" }, { "clientVersion", ClientVersion }, { "hl", "en" } } } } },
                { "query", query }, { "params", OnlySongs } }));
            if (!t.Contains("\"responseContext\"")) throw new Exception("unexpected response");
            var list = new List<Song>();
            foreach (var r in SafeSearch.All(json.DeserializeObject(t), "musicResponsiveListItemRenderer").Take(8))
            {
                var columns = SafeSearch.All(r, "musicResponsiveListItemFlexColumnRenderer").Select(c => SafeSearch.Runs(SafeSearch.Get(c, "text"))).ToList();
                if (columns.Count < 2) continue;
                bool marked = SafeSearch.All(SafeSearch.Get(r, "badges"), "iconType").Any(x => (x as string) == "MUSIC_EXPLICIT_BADGE");
                list.Add(new Song { Title = columns[0], Artists = columns[1].Split('\u2022')[0].Trim(), Marked = marked });
            }
            return list;
        }
    }
}
