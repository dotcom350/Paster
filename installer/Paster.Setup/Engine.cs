using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Threading;
using Microsoft.Win32;

namespace PasterSetup
{
    /// <summary>Install / update / uninstall logic. Per-user: everything lives under the user's profile, no admin rights.</summary>
    class Engine
    {
        public const string AppName = "Paster";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Paster";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static readonly string[] RuntimeZips =
        {
            "https://aka.ms/dotnet/10.0/dotnet-runtime-win-x64.zip",          // host + Microsoft.NETCore.App
            "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.zip",   // Microsoft.WindowsDesktop.App (WinForms)
        };

        public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
        public static string AppExe => Path.Combine(InstallDir, "Paster.exe");
        static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Paster.lnk");
        static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Paster.lnk");
        static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Paster");

        /// <summary>progress 0..1 and a status text.</summary>
        public Action<double, string> Report = (_, _) => { };

        public static bool IsInstalled => File.Exists(AppExe);
        public static bool StartupEnabled
        {
            get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(AppName) != null; }
        }
        public static bool DesktopLinkExists => File.Exists(DesktopLink);

        // ------------------------------------------------------------------ install / update
        public void Install(Stream payload, string version, bool desktop, bool startup, CancellationToken ct)
        {
            Report(0.02, Txt.Get("step.closing"));
            CloseRunningPaster();

            // 1. unpack to a staging folder next to the target (same volume, so files can be moved in)
            Report(0.06, Txt.Get("step.files"));
            CleanStaleStages();
            string stage = InstallDir + ".new-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Directory.CreateDirectory(stage);
            using (var zip = new ZipArchive(payload, ZipArchiveMode.Read))
            {
                var entries = zip.Entries.Where(e => e.Name.Length > 0).ToList();
                long total = Math.Max(1, entries.Sum(e => e.Length)), done = 0;
                foreach (var e in entries)
                {
                    ct.ThrowIfCancellationRequested();
                    string dest = SafePath(stage, e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    e.ExtractToFile(dest, true);
                    done += e.Length;
                    Report(0.06 + 0.24 * done / total, Txt.Get("step.files"));
                }
            }

            // 2. move the new files in one by one. Renaming the whole folder fails as soon as anything
            //    inside is open (a Paster that won't quit, an Explorer window, an antivirus scan);
            //    a single file in use can still be renamed aside, so the update always completes.
            try { ReplaceFiles(stage, InstallDir); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new Exception(Txt.Get("inuse.error") + "\n" + ex.Message, ex);
            }
            finally { TryDelete(stage); }
            Report(0.32, Txt.Get("step.files"));

            // 3. .NET 10 Desktop Runtime (system-wide, or a private copy in .\runtime)
            EnsureRuntime(ct);

            // 4. shortcuts, startup, Apps & Features entry
            Report(0.93, Txt.Get("step.shortcuts"));
            Shortcut.Create(StartMenuLink, AppExe, "", "Paster - AI writing assistant");
            if (desktop) Shortcut.Create(DesktopLink, AppExe, "", "Paster - AI writing assistant");
            else if (File.Exists(DesktopLink)) File.Delete(DesktopLink);
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (startup) k.SetValue(AppName, $"\"{AppExe}\"");
                else if (k.GetValue(AppName) != null) k.DeleteValue(AppName);
            }

            Report(0.97, Txt.Get("step.register"));
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                string uninstaller = Path.Combine(InstallDir, "Uninstall.exe");
                k.SetValue("DisplayName", "Paster");
                k.SetValue("DisplayVersion", version);
                k.SetValue("Publisher", "David Rumbaut Torres");
                k.SetValue("DisplayIcon", AppExe + ",0");
                k.SetValue("InstallLocation", InstallDir);
                k.SetValue("UninstallString", $"\"{uninstaller}\" /uninstall");
                k.SetValue("QuietUninstallString", $"\"{uninstaller}\" /uninstall /silent");
                k.SetValue("URLInfoAbout", "https://1link.fit/portfolio");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)(DirSize(InstallDir) / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            Report(1, Txt.Get("step.finishing"));
        }

        public static void Launch()
        {
            if (File.Exists(AppExe)) Process.Start(new ProcessStartInfo(AppExe) { UseShellExecute = true, WorkingDirectory = InstallDir });
        }

        // ------------------------------------------------------------------ .NET runtime
        static bool HasRuntime(string root) =>
            Directory.Exists(Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App")) &&
            Directory.GetDirectories(Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App"), "10.*").Length > 0 &&
            Directory.Exists(Path.Combine(root, "shared", "Microsoft.NETCore.App")) &&
            Directory.GetDirectories(Path.Combine(root, "shared", "Microsoft.NETCore.App"), "10.*").Length > 0 &&
            Directory.Exists(Path.Combine(root, "host", "fxr"));

        public static bool SystemHasRuntime()
        {
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) })
                if (!string.IsNullOrEmpty(pf) && HasRuntime(Path.Combine(pf!, "dotnet"))) return true;
            return false;
        }

        void EnsureRuntime(CancellationToken ct)
        {
            Report(0.34, Txt.Get("step.runtime.check"));
            string local = Path.Combine(InstallDir, "runtime");
            if (SystemHasRuntime() || HasRuntime(local)) { Report(0.9, Txt.Get("step.runtime.check")); return; }

            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string tmp = Path.Combine(Path.GetTempPath(), "Paster-runtime");
            Directory.CreateDirectory(tmp);
            if (Directory.Exists(local)) Directory.Delete(local, true);
            Directory.CreateDirectory(local);
            try
            {
                for (int i = 0; i < RuntimeZips.Length; i++)
                {
                    double from = 0.36 + i * 0.27, span = 0.27;
                    string file = Path.Combine(tmp, $"rt{i}.zip");
                    Download(RuntimeZips[i], file, (done, total) =>
                        Report(from + span * 0.85 * done / Math.Max(1, total), string.Format(Txt.Get("step.runtime.dl"), done / 1048576, Math.Max(1, total / 1048576))), ct);
                    Report(from + span * 0.9, Txt.Get("step.runtime.unzip"));
                    using var zip = ZipFile.OpenRead(file);
                    foreach (var e in zip.Entries.Where(e => e.Name.Length > 0))
                    {
                        string dest = SafePath(local, e.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                        e.ExtractToFile(dest, true);
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { throw new Exception(Txt.Get("net.error") + "\n" + ex.Message, ex); }
            finally { TryDelete(tmp); }
            if (!HasRuntime(local)) throw new Exception(Txt.Get("net.error"));
        }

        static void Download(string url, string file, Action<long, long> progress, CancellationToken ct)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PasterSetup";
            req.Timeout = 30000; req.ReadWriteTimeout = 60000;
            using var res = (HttpWebResponse)req.GetResponse();
            long total = res.ContentLength;
            using var src = res.GetResponseStream()!;
            using var dst = File.Create(file);
            var buf = new byte[81920];
            long done = 0; int n;
            while ((n = src.Read(buf, 0, buf.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                dst.Write(buf, 0, n);
                done += n;
                progress(done, total);
            }
        }

        // ------------------------------------------------------------------ uninstall
        public void Uninstall(bool deleteData)
        {
            Report(0.05, Txt.Get("step.closing"));
            CloseRunningPaster();
            Report(0.25, Txt.Get("step.shortcuts"));
            foreach (var l in new[] { StartMenuLink, DesktopLink }) if (File.Exists(l)) File.Delete(l);
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k?.GetValue(AppName) != null) k.DeleteValue(AppName);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            Report(0.45, Txt.Get("step.removing"));
            if (Directory.Exists(InstallDir))
            {
                try { Retry(() => Directory.Delete(InstallDir, true), 8); }
                catch
                {
                    // something still holds a file: remove everything else, it is all unregistered anyway
                    foreach (var f in Directory.GetFiles(InstallDir, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch { }
                    TryDelete(InstallDir);
                }
            }
            CleanStaleStages();
            if (deleteData && Directory.Exists(DataDir)) TryDelete(DataDir);
            Report(1, Txt.Get("step.finishing"));
        }

        // ------------------------------------------------------------------ file replacement
        const string AsideExt = ".paster-old";

        /// <summary>Puts every file of <paramref name="stage"/> into <paramref name="target"/>, then removes files
        /// the new version no longer ships (never the private .NET runtime).</summary>
        static void ReplaceFiles(string stage, string target)
        {
            Directory.CreateDirectory(target);
            DeleteAsideFiles(target); // leftovers of a previous update whose files were in use back then
            var shipped = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var src in Directory.GetFiles(stage, "*", SearchOption.AllDirectories))
            {
                string rel = src.Substring(stage.Length).TrimStart('\\');
                shipped.Add(rel);
                string dest = Path.Combine(target, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                Retry(() => ReplaceFile(src, dest));
            }
            foreach (var f in Directory.GetFiles(target, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(target.Length).TrimStart('\\');
                if (shipped.Contains(rel) || rel.EndsWith(AsideExt, StringComparison.OrdinalIgnoreCase)
                    || rel.StartsWith("runtime\\", StringComparison.OrdinalIgnoreCase)) continue;
                try { RemoveFile(f); } catch { }
            }
        }

        static void ReplaceFile(string src, string dest)
        {
            if (File.Exists(dest)) RemoveFile(dest);
            File.Move(src, dest);
        }

        /// <summary>Deletes a file; if it is in use, renames it out of the way (Windows allows that for running
        /// programs and their DLLs) so it gets deleted on the next update.</summary>
        static void RemoveFile(string path)
        {
            try { File.SetAttributes(path, FileAttributes.Normal); } catch { }
            try { File.Delete(path); return; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            File.Move(path, path + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + AsideExt);
        }

        static void DeleteAsideFiles(string dir)
        {
            try
            {
                foreach (var f in Directory.GetFiles(dir, "*" + AsideExt, SearchOption.AllDirectories))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        /// <summary>Removes staging/backup folders left by an interrupted install (older versions used .new/.old).</summary>
        static void CleanStaleStages()
        {
            try
            {
                string parent = Path.GetDirectoryName(InstallDir)!;
                if (!Directory.Exists(parent)) return;
                foreach (var d in Directory.GetDirectories(parent, AppName + ".*"))
                {
                    string n = Path.GetFileName(d);
                    if (n.StartsWith(AppName + ".new", StringComparison.OrdinalIgnoreCase) || n.Equals(AppName + ".old", StringComparison.OrdinalIgnoreCase))
                        TryDelete(d);
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ helpers
        /// <summary>Asks Paster to quit (named event), then waits; kills it only as a last resort.</summary>
        static void CloseRunningPaster()
        {
            var running = Process.GetProcessesByName("Paster");
            if (running.Length == 0) return;
            try { if (EventWaitHandle.TryOpenExisting("Paster.Quit", out var ev)) ev.Set(); } catch { }
            var until = DateTime.UtcNow.AddSeconds(10);
            foreach (var p in running)
            {
                try
                {
                    int left = Math.Max(0, (int)(until - DateTime.UtcNow).TotalMilliseconds);
                    if (!p.WaitForExit(left)) { p.Kill(); p.WaitForExit(5000); }
                }
                catch { }
            }
            Thread.Sleep(300);
        }

        /// <summary>Rejects zip entries that try to escape the target folder.</summary>
        static string SafePath(string root, string entry)
        {
            string full = Path.GetFullPath(Path.Combine(root, entry));
            string r = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            if (!full.StartsWith(r, StringComparison.OrdinalIgnoreCase)) throw new IOException("Invalid entry in package: " + entry);
            return full;
        }

        /// <summary>Retries short-lived locks (antivirus scans, a process still exiting).</summary>
        static void Retry(Action a, int attempts = 20)
        {
            for (int i = 0; ; i++)
            {
                try { a(); return; }
                catch (IOException) when (i < attempts) { Thread.Sleep(250); }
                catch (UnauthorizedAccessException) when (i < attempts) { Thread.Sleep(250); }
            }
        }

        static void TryDelete(string dir) { try { Directory.Delete(dir, true); } catch { } }

        static long DirSize(string dir)
        {
            try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
            catch { return 0; }
        }
    }
}
