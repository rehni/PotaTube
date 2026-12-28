// The YouTube sign-in, for the videos YouTube gives only to a signed-in user: when it asks the computer to confirm it is not
// a robot, or for a video for adults (only in Unrestricted and Senior). The user signs in to Google in a small window of
// Microsoft Edge WebView2 (part of Windows; the installer adds it when missing), its YouTube cookies are kept in
// data\youtube-signin.txt (the cookie file format of yt-dlp). player.lua tries such a video once more with them
// (yt-dlp --cookies); other videos never use them. Signing out deletes the file and the data of the window.
// When the clicked video needs it and there is no sign-in, the player closes and the window explains it and offers the sign-in
// (AskSignIn in MainWindow.cs). A saved sign-in YouTube no longer accepts is first renewed without the user (Renew). The page YouTube account shows the name of the account (data\youtube-account.txt).
// The libraries are in lib\webview2 (Microsoft.Web.WebView2 from NuGet).
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace PotaTube
{
    public static class SignIn
    {
        // The address YouTube itself uses for its button Sign in. Google must go on to YouTube's page /signin, only that one certainly
        // gives LOGIN_INFO; straight to the home page the user can look signed in while YouTube gave no sign-in to save.
        const string YouTubeSignIn = "https://www.youtube.com/signin?action_handle_signin=true&app=desktop&next=%2F";
        const string SignInPage = "https://accounts.google.com/ServiceLogin?service=youtube&uilel=3&passive=true&continue=https%3A%2F%2Fwww.youtube.com%2Fsignin%3Faction_handle_signin%3Dtrue%26app%3Ddesktop%26next%3D%252F";
        // the small installer of the WebView2 runtime from Microsoft; without administrator rights it installs for the current user
        public const string RuntimeInstaller = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        public static string CookiesFile { get { return Paths.InData("youtube-signin.txt"); } }
        internal static string WindowData { get { return Path.Combine(Paths.Data, "cache", "webview"); } }

        public static bool SignedIn
        {
            get { try { return File.Exists(CookiesFile) && File.ReadAllText(CookiesFile).Contains("\tLOGIN_INFO\t"); } catch { return false; } }
        }

        // the WebView2 runtime: its version in the registry of the computer or of the user (Microsoft's documented way to find it)
        public static bool RuntimeInstalled
        {
            get
            {
#if TEST
                if (TestRuntime != null) return TestRuntime();
#endif
                const string key = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
                foreach (var k in new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\" + key, @"HKEY_LOCAL_MACHINE\SOFTWARE\" + key, @"HKEY_CURRENT_USER\Software\" + key })
                {
                    var v = Registry.GetValue(k, "pv", null) as string;
                    if (!string.IsNullOrEmpty(v) && v != "0.0.0.0") return true;
                }
                return false;
            }
        }

        // After an installation or an update without WebView2 (Windows 10 without Edge): installed in the background a few minutes
        // after the start, at most once a day, so the sign-in window is ready when YouTube asks for it
        public static void InstallRuntimeLater()
        {
            if (RuntimeInstalled) return;
            string mark = Path.Combine(Paths.UpdatesDir, "webview2-tried.txt");
            try { if (File.Exists(mark) && DateTime.Now - File.GetLastWriteTime(mark) < TimeSpan.FromDays(1)) return; } catch { }
            new System.Threading.Thread(() =>
            {
                System.Threading.Thread.Sleep(TimeSpan.FromMinutes(3));
                if (RuntimeInstalled) return;
                try { Directory.CreateDirectory(Paths.UpdatesDir); File.WriteAllText(mark, DateTime.Now.ToString("o")); } catch { }
                Files.Log("hardware.log", "WebView2 is missing, installing it");
                InstallRuntime();
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest, Name = "webview2" }.Start();
        }

        // Downloads Microsoft's installer and runs it hidden; true when the runtime is there afterwards.
        // One at a time: whoever wants to sign in while it is being installed in the background waits for that installation.
        static readonly object installing = new object();
        public static bool InstallRuntime() { lock (installing) return RuntimeInstalled || InstallRuntimeNow(); }
        static bool InstallRuntimeNow()
        {
            string f = Path.Combine(Path.GetTempPath(), "MicrosoftEdgeWebview2Setup-" + Guid.NewGuid().ToString("N") + ".exe");
            var time = Stopwatch.StartNew(); string code = "still running";
            try
            {
#if TEST
                if (TestInstall != null) { TestInstall(); return RuntimeInstalled; }
                TestNet.Download(RuntimeInstaller, f);
#else
                using (var wc = new WebClient()) wc.DownloadFile(RuntimeInstaller, f);
#endif
                using (var p = Process.Start(new ProcessStartInfo(f, "/silent /install") { UseShellExecute = false, CreateNoWindow = true }))
                    if (p.WaitForExit(15 * 60 * 1000)) code = "0x" + p.ExitCode.ToString("X"); else Files.Error("WebView2 installation did not end in 15 minutes");
                Files.Log("hardware.log", "WebView2 installed: " + RuntimeInstalled + ", installer's code " + code + " after " + (int)time.Elapsed.TotalSeconds + " s");
            }
            catch (Exception e) { Files.Error("installing WebView2: " + Files.Why(e)); }
            finally { try { File.Delete(f); } catch { } }
            return RuntimeInstalled;
        }

        // The name of the account, its handle and when it was signed in on this computer (lines of data\youtube-account.txt)
        static string AccountFile { get { return Paths.InData("youtube-account.txt"); } }
        public static string[] Account()
        {
            try { if (File.Exists(AccountFile)) return File.ReadAllLines(AccountFile); } catch { }
            return new string[0];
        }

        // The window of Google: to sign in (address null; closes once YouTube has the sign-in) or the settings of the account.
        // Each time it is on a page, the cookies of YouTube are saved again, so the file never keeps older ones than the window.
        // done(true) when a sign-in is saved.
        public static void Show(Window owner, string title, string address, Action<bool> done)
        {
            bool signingIn = address == null;
            var w = new Window { Title = title, Width = 520, Height = 720, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
            var web = new WebView2();
            w.Content = web;
            bool saved = false, named = false, closed = false;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            w.Loaded += async (s, e) =>
            {
                try
                {
                    var env = await CoreWebView2Environment.CreateAsync(null, WindowData);
                    await web.EnsureCoreWebView2Async(env);
#if TEST
                    if (Prepare != null) Prepare(web.CoreWebView2);
#endif
                    if (signingIn) await ForgetYouTube(web.CoreWebView2);
                    var name = new TaskCompletionSource<string>();
                    web.CoreWebView2.WebMessageReceived += (a, b) => { try { name.TrySetResult(b.TryGetWebMessageAsString()); } catch { name.TrySetResult(""); } };
                    Func<Task> finish = async () =>
                    {
                        if (named || closed || !OnYouTube(web.CoreWebView2)) return;
                        named = true;
                        // the name of the account, from the same answer YouTube gives its own account menu
                        await web.CoreWebView2.ExecuteScriptAsync(NameScript);
                        await Task.WhenAny(name.Task, Task.Delay(8000));
                        SaveAccount(name.Task.IsCompleted ? name.Task.Result : "");
                        if (signingIn && !closed) w.Close();
                    };
                    web.CoreWebView2.NavigationCompleted += async (a, b) =>
                    {
                        try
                        {
                            if (closed || !await SaveCookies(web.CoreWebView2)) return;
                            saved = true;
                            await finish();
                        }
                        catch (Exception x) { if (!closed) Files.Error("sign-in window: " + Files.Why(x)); }
                    };
                    // On a slow computer the page of YouTube loads for long and the user may close the window before it is complete:
                    // the sign-in is saved as soon as it is there. Signed in to Google but nothing from YouTube: YouTube is asked for it once.
                    bool busy = false; int waited = 0, loading = 0;
                    timer.Tick += async (a, b) =>
                    {
                        if (busy || closed || named) return;
                        busy = true;
                        try
                        {
                            var core = web.CoreWebView2;
                            if (saved) { if (++loading >= 15) await finish(); }
                            else if (await SaveCookies(core)) saved = true;
                            else if (OnYouTube(core))
                            {
                                var names = (await core.CookieManager.GetCookiesAsync("https://www.youtube.com")).Select(c => c.Name).ToList();
                                if (!closed && names.Contains("SAPISID") && (++waited == 4 || waited == 20))
                                {
                                    // only the names of the cookies, never what is in them
                                    Files.Log("hardware.log", "Signed in to Google, but no sign-in from YouTube" + (waited == 4 ? ", asking for it" : "") + " (" + string.Join(" ", names) + ")");
                                    if (waited == 4) core.Navigate(YouTubeSignIn);
                                }
                            }
                        }
                        catch (Exception x) { if (!closed) Files.Error("sign-in window: " + Files.Why(x)); }
                        finally { busy = false; }
                    };
                    web.CoreWebView2.Navigate(address ?? SignInPage);
                    if (signingIn && !closed) timer.Start();
                }
                catch (Exception x) { Files.Error("sign-in window: " + Files.Why(x)); w.Close(); }
            };
            w.Closed += (s, e) => { closed = true; timer.Stop(); web.Dispose(); done(saved); };
            w.Show();
        }
        static bool OnYouTube(CoreWebView2 core) { Uri u; return Uri.TryCreate(core.Source, UriKind.Absolute, out u) && u.Host == "www.youtube.com"; }

#if TEST
        public static Func<bool> TestRuntime; public static Action TestInstall;      // a made-up installation of WebView2
        public static Action<CoreWebView2> Prepare;      // the test answers instead of Google and YouTube (Test.cs)
#endif
        // Without the YouTube cookies of the window, a new LOGIN_INFO is certainly a new sign-in; the one to Google stays
        static async Task ForgetYouTube(CoreWebView2 core)
        {
            foreach (var c in await core.CookieManager.GetCookiesAsync("https://www.youtube.com")) core.CookieManager.DeleteCookie(c);
        }

        // YouTube no longer accepts the saved sign-in: as long as the window is still signed in to Google, it gets a new one without
        // the user, in a window off the screen. false = Google wants the user (or no connection); the saved files stay as they were.
        // At most once an hour: when YouTube refuses the new one too, another would not help.
        static DateTime renewTried = DateTime.MinValue;
        public static bool Renewed { get; private set; }       // the last try got a new sign-in
        public static bool CanRenew { get { return SignedIn && RuntimeInstalled && Math.Abs((DateTime.Now - renewTried).TotalHours) >= 1; } }
        const int RenewSeconds = 25, GoogleWaitsSeconds = 4;
        public static async Task<bool> Renew(Window owner)
        {
            renewTried = DateTime.Now; Renewed = false;
            var done = new TaskCompletionSource<bool>();
            var web = new WebView2();
            var w = new Window { Width = 520, Height = 720, Left = -32000, Top = 0, WindowStartupLocation = WindowStartupLocation.Manual, WindowStyle = WindowStyle.None,
                ShowInTaskbar = false, ShowActivated = false, Focusable = false, Owner = owner, Content = web };
            w.Closed += (s, e) => done.TrySetResult(false);
            try
            {
                w.Show();
                var start = Start(web, done);
                await Task.WhenAny(done.Task, Task.Delay(RenewSeconds * 1000));
                Renewed = done.Task.IsCompleted && done.Task.Result;
            }
            catch (Exception x) { Files.Error("renewing the sign-in: " + Files.Why(x)); }
            finally { done.TrySetResult(false); web.Dispose(); w.Close(); }
            Files.Log("hardware.log", Renewed ? "The YouTube sign-in was renewed" : "The YouTube sign-in could not be renewed, the user has to sign in");
            return Renewed;
        }
        static async Task Start(WebView2 web, TaskCompletionSource<bool> done)
        {
            try
            {
                await web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, WindowData));
                var core = web.CoreWebView2;
#if TEST
                if (Prepare != null) Prepare(core);
#endif
                await ForgetYouTube(core);
                int pages = 0;
                core.NavigationCompleted += async (a, b) =>
                {
                    try
                    {
                        int page = ++pages; Uri u;
                        if (done.Task.IsCompleted || !Uri.TryCreate(core.Source, UriKind.Absolute, out u)) return;
                        if (u.Host == "www.youtube.com" && await SaveCookies(core)) { done.TrySetResult(true); return; }
                        // a page of Google that does not go on by itself waits for the user
                        await Task.Delay(GoogleWaitsSeconds * 1000);
                        if (page == pages) done.TrySetResult(false);
                    }
                    catch (Exception x) { if (done.TrySetResult(false)) Files.Error("renewing the sign-in: " + Files.Why(x)); }
                };
                core.Navigate(SignInPage);
            }
            catch (Exception x) { if (done.TrySetResult(false)) Files.Error("renewing the sign-in: " + Files.Why(x)); }
        }

        // the YouTube cookies of the window in the cookie file format of yt-dlp, only when they hold a sign-in
        static async Task<bool> SaveCookies(CoreWebView2 core)
        {
            var cookies = await core.CookieManager.GetCookiesAsync("https://www.youtube.com");
            if (!cookies.Any(c => c.Name == "LOGIN_INFO")) return false;
            var sb = new StringBuilder("# Netscape HTTP Cookie File\n");
            foreach (var c in cookies)
            {
                long exp = c.IsSession ? 0 : (long)(c.Expires.ToUniversalTime() - new DateTime(1970, 1, 1)).TotalSeconds;
                sb.Append(string.Join("\t", c.Domain, c.Domain.StartsWith(".") ? "TRUE" : "FALSE", c.Path, c.IsSecure ? "TRUE" : "FALSE", exp, c.Name, c.Value)).Append('\n');
            }
            bool first = !SignedIn;
            File.WriteAllText(CookiesFile, sb.ToString());
            if (first) Files.Log("hardware.log", "Signed in to YouTube");
            return true;
        }

        static void SaveAccount(string answer)
        {
            var old = Account();
            string name = Text(answer, "accountName"), handle = Text(answer, "channelHandle");
            if (name == "" && old.Length > 0) name = old[0];
            if (handle == "" && old.Length > 1) handle = old[1];
            string since = old.Length > 2 && old[2] != "" ? old[2] : DateTime.Now.ToString("o");
            try { File.WriteAllLines(AccountFile, new[] { name, handle, since }); } catch (Exception e) { Files.Error("saving the account name: " + Files.Why(e)); }
        }
        static string Text(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json ?? "", "\"" + key + "\":\\{\"simpleText\":\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            try { return System.Text.RegularExpressions.Regex.Unescape(m.Groups[1].Value); } catch { return m.Groups[1].Value; }
        }
        // signed like the page itself signs such a request (SAPISIDHASH); the answer comes back as a web message
        const string NameScript = @"(async () => {
  try {
    const sid = (document.cookie.match(/(?:^|; )SAPISID=([^;]+)/) || [])[1], t = Math.floor(Date.now() / 1000), o = 'https://www.youtube.com';
    const d = new Uint8Array(await crypto.subtle.digest('SHA-1', new TextEncoder().encode(t + ' ' + sid + ' ' + o)));
    const h = Array.from(d, b => b.toString(16).padStart(2, '0')).join('');
    const r = await fetch('/youtubei/v1/account/account_menu?prettyPrint=false', { method: 'POST', credentials: 'include',
      headers: { 'Content-Type': 'application/json', 'Authorization': 'SAPISIDHASH ' + t + '_' + h, 'X-Origin': o, 'X-Goog-AuthUser': '0' },
      body: JSON.stringify({ context: ytcfg.get('INNERTUBE_CONTEXT') }) });
    chrome.webview.postMessage(await r.text());
  } catch (e) { chrome.webview.postMessage(''); }
})();";

        public static void SignOut()
        {
            try { File.Delete(CookiesFile); File.Delete(AccountFile); } catch (Exception e) { Files.Error("signing out: " + Files.Why(e)); }
            // the window keeps its own sign-in to Google; just after it was open, WebView2 still holds the files for a moment
            for (int k = 0; k < 15 && Directory.Exists(WindowData); k++)
            {
                try { Directory.Delete(WindowData, true); }
                catch (Exception e) { if (k == 14) Files.Error("signing out, data of the window: " + Files.Why(e)); else System.Threading.Thread.Sleep(200); }
            }
            renewTried = DateTime.MinValue; Renewed = false;
            Files.Log("hardware.log", "Signed out of YouTube");
        }
    }
}
