// PotaTube.exe: starts the newest working version of the application and takes care of updates (Updates.cs).
// It knows nothing about the application, so that can be replaced by a program in another language. The contract between them:
//   app\<version>\component.json   {"name":"app","version":"0.1.0","run":"PlayerApp.exe","args":"","tools":["mpv"],"repository":"owner/name"}
//   variable POTATUBE_READY             file the application creates once its window works (or when the user closes it normally)
//   variable POTATUBE_ROOT              root folder; user data belongs to POTATUBE_ROOT\data
//   exit code 3                    the application is already running (it shows its window)
//   argument --tray                start hidden, with an icon next to the clock (the launcher only passes it on)
//   argument --autostart           with --tray: started by Windows, the application shows itself as its settings say (passed on too)
//   exit code 4                    restart to use a downloaded update; when data\updates\show-after-restart.txt exists, the launcher shows its text
//                                  in a small window until the new application deletes the file (once its window is shown)
//   data\updates\newest-version.txt   written at each check: the newest version of the application on GitHub (for its settings)
//   event Local\PotaTubeCheckUpdates   set by the application: check for updates now; data\updates\last-check.txt is written at the end of a check
// A version that does not report twice in a row (three times if verified before) is marked as broken: the previous one is used and data returns to the state before its first start.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyVersion("1.6.0")]        // own version number of the launcher (also its file version); when it is raised, the launcher replaces itself
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyTitle("PotaTube")]
[assembly: AssemblyProduct("PotaTube")]
[assembly: AssemblyCompany("rehni")]
[assembly: AssemblyCopyright("Copyright © 2026 rehni. GPL-3.0, https://github.com/rehni/PotaTube")]

public class Descriptor
{
    public string name, version, run, args, test, repository;
    public List<string> tools;
}

static partial class Launcher
{
#if TEST
    const string Suffix = "Test";
#else
    const string Suffix = "";
#endif
    static readonly string root = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), data = Path.Combine(root, "data"), updatesDir = Path.Combine(data, "updates"), backupDir = Path.Combine(updatesDir, "backup");
    
    static void ShowMessage(string text) { MessageBox.Show(text, "PotaTube"); }

    static string F(string kind, string v) { return Path.Combine(updatesDir, kind + "-" + v + ".txt"); }
    static int Attempts(string v) { int n = 0; try { int.TryParse(File.ReadAllText(F("attempts", v)), out n); } catch { } return n; }
    static void Log(string t) { try { File.AppendAllText(Path.Combine(data, "updates.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + t + Environment.NewLine); } catch { } }

    static string DirOf(string component) { return component == "app" ? Path.Combine(root, "app") : Path.Combine(root, "tools", component); }
    // Description of a component, null if it is missing or does not match its folder
    static Descriptor ReadDescriptor(string dir, string name)
    {
        try
        {
            var p = new JavaScriptSerializer().Deserialize<Descriptor>(File.ReadAllText(Path.Combine(dir, "component.json")));
            return p.name == name && p.version == Path.GetFileName(dir) && IsInside(dir, p.run) && File.Exists(Path.Combine(dir, p.run)) ? p : null;
        }
        catch { return null; }
    }
    static bool IsInside(string dir, string path)
    {
        try { return !string.IsNullOrEmpty(path) && !Path.IsPathRooted(path) && Path.GetFullPath(Path.Combine(dir, path)).StartsWith(Path.GetFullPath(dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }
    // Installed versions, newest first
    static List<Descriptor> Versions(string component)
    {
        Version x; string s = DirOf(component);
        if (!Directory.Exists(s)) return new List<Descriptor>();
        return Directory.GetDirectories(s).Where(d => Version.TryParse(Path.GetFileName(d), out x)).Select(d => ReadDescriptor(d, component)).Where(p => p != null).OrderByDescending(p => Version.Parse(p.version)).ToList();
    }

    static Descriptor Pick(HashSet<string> tried)
    {
        var versions = Versions("app").Where(p => !tried.Contains(p.version)).ToList();
        foreach (var p in versions)
        {
            if (File.Exists(F("broken", p.version))) continue;
            if (Attempts(p.version) < (File.Exists(F("verified", p.version)) ? 3 : 2)) return p;
            if (versions.Count(q => !File.Exists(F("broken", q.version))) < 2) return p;      // nothing to go back to
            File.WriteAllText(F("broken", p.version), "");
            Log("Version " + p.version + " did not start, going back to the previous one");
            RestoreData(p.version);
        }
        return versions.FirstOrDefault();      // rather a broken one than none
    }

    // A new version may convert data to another form. The backup allows going back to the older version.
    static void BackupData(string v)
    {
        try
        {
            if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true);
            Directory.CreateDirectory(backupDir);
            foreach (var f in Directory.GetFiles(data).Where(f => !f.EndsWith(".log") && new FileInfo(f).Length < 50 << 20)) File.Copy(f, Path.Combine(backupDir, Path.GetFileName(f)));
            File.WriteAllText(F("backup", "version"), v);
        }
        catch (Exception e) { Log("Data backup: " + Why(e)); }
    }
    static void RestoreData(string v)
    {
        try
        {
            if (!Directory.Exists(backupDir) || !File.Exists(F("backup", "version")) || File.ReadAllText(F("backup", "version")) != v) return;
            foreach (var f in Directory.GetFiles(backupDir)) File.Copy(f, Path.Combine(data, Path.GetFileName(f)), true);
        }
        catch (Exception e) { Log("Data restore: " + Why(e)); }
    }

    [STAThread]
    // What went wrong, always in English: .NET answers in the language set in Main, errors of Windows itself only by their number
    static string Why(Exception e)
    {
        var w = e as System.ComponentModel.Win32Exception;
        return (w != null ? "Windows error " + w.NativeErrorCode : e.Message) + (e.InnerException != null ? " (" + Why(e.InnerException) + ")" : "");
    }

    static int Main(string[] arg)
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = Thread.CurrentThread.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        if (arg.Length > 0 && arg[0] == "--check") return 0;       // trial of a new launcher before the replacement
        Process p;
        bool first;
        using (var sync = new Mutex(true, @"Local\PotaTubeLauncher" + Suffix, out first))
        {
            if (!first) return 0;       // two quick clicks on the icon
            try
            {
                Directory.CreateDirectory(updatesDir);
                p = StartApp(arg.Contains("--benchmark") ? " --benchmark" : arg.Contains("--tray") ? (arg.Contains("--autostart") ? " --tray --autostart" : " --tray") : "");
                if (p == null) return 0;
            }
            catch (UnauthorizedAccessException)
            {
                ShowMessage("The application folder is not writable. Please move it elsewhere, for example to the desktop.");
                return 1;
            }
            catch (Exception e)
            {
                Log("ERROR: " + Why(e));
                ShowMessage("The application could not be started.");
                return 1;
            }
        }
        // the application runs; the start lock is free, updates have their own
        using (new Mutex(true, @"Local\PotaTubeUpdates" + Suffix, out first))
            if (first) try { RunUpdates(p); } catch (Exception e) { Log("ERROR: " + Why(e)); }
        // the application ended to use a downloaded update: start again, hidden next to the clock
        try
        {
            p.WaitForExit();
            if (p.ExitCode == RestartCode)
            {
                Log("Restart for the update");
                string message = null;
                try { if (File.Exists(ShowAfterRestart)) message = File.ReadAllText(ShowAfterRestart).Trim(); } catch { }
                var next = Process.Start(new ProcessStartInfo(Path.Combine(root, "PotaTube.exe"), "--tray") { UseShellExecute = false, WorkingDirectory = root });
                if (!string.IsNullOrEmpty(message)) ShowRestarting(message, next);
            }
        }
        catch (Exception e) { Log("Restart: " + Why(e)); }
        return 0;
    }
    const int RestartCode = 4;
    static readonly string ShowAfterRestart = Path.Combine(updatesDir, "show-after-restart.txt");

    // A small window while the application restarts with its window, so that nobody thinks it crashed.
    // It closes when the new application shows its window (deletes the file), when the new launcher ends, or after 90 s.
    static void ShowRestarting(string message, Process next)
    {
        var dark = System.Drawing.Color.FromArgb(0x1E, 0x1E, 0x1E);
        var form = new Form
        {
            FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.CenterScreen, ShowInTaskbar = true, TopMost = true,
            Size = new System.Drawing.Size(460, 130), BackColor = System.Drawing.Color.FromArgb(0xB5, 0x43, 0x2B), Padding = new Padding(3), Text = "PotaTube"
        };
        try { form.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        // the logo of the window header (a potato, white triangle) with a small badge of two turning arrows, and the text
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = dark, UseWaitCursor = true };
        panel.Paint += (s, e) =>
        {
            var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var color = System.Drawing.Color.FromArgb(0xB5, 0x43, 0x2B);
            float d = 76, x = 24, y = (panel.Height - d) / 2, k = d / 34f;
            float[] shape = { 1.5f, 18f, 1f, 11f, 4f, 7f, 10f, 6.6f, 14.5f, 6.3f, 17f, 8.2f, 21.5f, 7.4f, 28f, 6.2f, 32.3f, 8.8f, 32.7f, 15f, 33.2f, 22.5f, 29.5f, 26.4f, 23.5f, 26.9f, 18.5f, 27.3f, 15.5f, 28.8f, 10.5f, 28.5f, 4.5f, 28.1f, 2f, 24.5f, 1.5f, 18f };
            var points = new System.Drawing.PointF[shape.Length / 2];
            for (int i = 0; i < points.Length; i++) points[i] = new System.Drawing.PointF(x + shape[2 * i] * k, y + shape[2 * i + 1] * k);
            using (var potato = new System.Drawing.Drawing2D.GraphicsPath())
            using (var b = new System.Drawing.SolidBrush(color)) { potato.AddBeziers(points); g.FillPath(b, potato); }
            float tx = x + 13 * k, ty = y + 11.4f * k;
            g.FillPolygon(System.Drawing.Brushes.White, new[] { new System.Drawing.PointF(tx, ty), new System.Drawing.PointF(tx + 9.8f * k, ty + 5.8f * k), new System.Drawing.PointF(tx, ty + 11.6f * k) });
            float bd = 30, bx = x + d - bd + 6, by = y + 28.5f * k - bd + 10;
            using (var b = new System.Drawing.SolidBrush(dark)) g.FillEllipse(b, bx - 3, by - 3, bd + 6, bd + 6);
            using (var b = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(0x3D, 0x3D, 0x3D))) g.FillEllipse(b, bx, by, bd, bd);
            using (var f = new System.Drawing.Font("Segoe MDL2 Assets", 13f))
                TextRenderer.DrawText(g, "\uE895", f, new System.Drawing.Rectangle((int)bx, (int)by + 1, (int)bd, (int)bd), System.Drawing.Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            using (var f = new System.Drawing.Font("Segoe UI", 15f))
                TextRenderer.DrawText(g, message, f, new System.Drawing.Rectangle((int)(x + d + 24), 0, panel.Width - (int)(x + d + 24) - 20, panel.Height), System.Drawing.Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };
        form.Controls.Add(panel);
        var sw = Stopwatch.StartNew();
        var timer = new System.Windows.Forms.Timer { Interval = 200 };
        timer.Tick += (s, e) =>
        {
            bool ended = true;
            try { ended = next.HasExited; } catch { }
            if (!File.Exists(ShowAfterRestart) || ended || sw.Elapsed.TotalSeconds > 90) { timer.Stop(); form.Close(); }
        };
#if TEST
        // off the screen, with a picture of it for checking
        form.StartPosition = FormStartPosition.Manual; form.Location = new System.Drawing.Point(-4000, 0);
        form.Shown += (s, e) =>
        {
            form.Refresh();
            using (var picture = new System.Drawing.Bitmap(form.Width, form.Height)) { form.DrawToBitmap(picture, new System.Drawing.Rectangle(0, 0, form.Width, form.Height)); picture.Save(Path.Combine(data, "window-restarting.png")); }
        };
#endif
        form.Shown += (s, e) => timer.Start();
        Application.Run(form);
        Log("Restart window shown for " + (int)sw.Elapsed.TotalMilliseconds + " ms");
    }

    // Returns the running application that reported it works; null = it was already running
    static Process StartApp(string extra)
    {
        var tried = new HashSet<string>();
        for (Descriptor v; (v = Pick(tried)) != null; )
        {
            bool verified = File.Exists(F("verified", v.version)), broken = File.Exists(F("broken", v.version));
            int attempts = Attempts(v.version);
            if (!verified && attempts == 0) BackupData(v.version);
            File.WriteAllText(F("attempts", v.version), (attempts + 1).ToString());
            string dir = Path.Combine(root, "app", v.version), readyFile = Path.Combine(updatesDir, "ready-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(dir, v.run), (v.args ?? "") + extra) { UseShellExecute = false, WorkingDirectory = dir };
                psi.EnvironmentVariables["POTATUBE_READY"] = readyFile; psi.EnvironmentVariables["POTATUBE_ROOT"] = root;
                psi.EnvironmentVariables["POTATUBE_RESTART"] = RestartCode.ToString();       // this launcher starts the application again after this exit code
                Process p;
                try { p = Process.Start(psi); }
                catch (Exception e)
                {
                    Log("Version " + v.version + " cannot be started: " + Why(e));
                    File.WriteAllText(F("attempts", v.version), "99");
                    tried.Add(v.version);
                    if (!broken && Versions("app").Count > tried.Count) { File.WriteAllText(F("broken", v.version), ""); RestoreData(v.version); }
                    continue;
                }
                var sw = Stopwatch.StartNew();
                while (true)
                {
                    bool exited = p.WaitForExit(300);
                    if (File.Exists(readyFile))
                    {
                        File.WriteAllText(F("verified", v.version), ""); File.Delete(F("attempts", v.version)); File.Delete(F("broken", v.version));
                        return p;
                    }
                    if (exited) break;
                    // a verified version may start slowly on a busy computer, do not kill it
                    if (sw.Elapsed.TotalSeconds > 120) { if (verified) return p; try { p.Kill(); p.WaitForExit(5000); } catch { } break; }
                }
                if (p.HasExited && p.ExitCode == 3) { File.WriteAllText(F("attempts", v.version), attempts.ToString()); return null; }
                if (Attempts(v.version) > 6) tried.Add(v.version);      // the last option does not work either, do not try forever
            }
            finally { try { File.Delete(readyFile); } catch { } }
        }
        throw new Exception("no version can be started");
    }
}
