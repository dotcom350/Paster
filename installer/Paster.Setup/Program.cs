using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PasterSetup
{
    /// <summary>
    /// PasterSetup.exe           → install (or reinstall) with the animated UI
    /// PasterSetup.exe /update   → used by Paster's updater: installs straight away and restarts Paster
    /// PasterSetup.exe /silent   → no window (combine with /update or /uninstall)
    /// Uninstall.exe  /uninstall → removes Paster (Uninstall.exe is this program without the payload)
    /// /lang=xx                  → force the language (en, es, pt, fr, de, it)
    /// </summary>
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool Has(string a) => args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase));
            string? lang = args.FirstOrDefault(a => a.StartsWith("/lang=", StringComparison.OrdinalIgnoreCase))?.Substring(6);
            Txt.Init(lang);

            var asm = Assembly.GetExecutingAssembly();
            bool hasPayload = asm.GetManifestResourceInfo("payload.zip") != null;
            Func<Stream?> payload = () => asm.GetManifestResourceStream("payload.zip");
            string version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "1.0.0";

            var mode = Has("/uninstall") || !hasPayload ? Mode.Uninstall : Has("/update") ? Mode.Update : Mode.Install;
            bool silent = Has("/silent");

            if (mode == Mode.Uninstall && !Engine.IsInstalled && !hasPayload)
            {
                if (!silent) MessageBox.Show(Txt.Get("nopayload"), "Paster", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 1;
            }

            // The uninstaller cannot delete the folder it runs from: continue from a temporary copy.
            if (mode == Mode.Uninstall && IsInside(Application.ExecutablePath, Engine.InstallDir))
            {
                string tmp = Path.Combine(Path.GetTempPath(), "Paster-uninstall.exe");
                File.Copy(Application.ExecutablePath, tmp, true);
                Process.Start(new ProcessStartInfo(tmp, string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { UseShellExecute = false });
                return 0;
            }

            // only one installer at a time
            using var mutex = new Mutex(true, "Paster.Setup", out bool first);
            if (!first) return 2;

            if (silent)
            {
                try
                {
                    var e = new Engine();
                    if (mode == Mode.Uninstall) e.Uninstall(false);
                    else
                    {
                        using var zip = payload()!;
                        e.Install(zip, version, Engine.IsInstalled ? Engine.DesktopLinkExists : true, mode == Mode.Install || Engine.StartupEnabled, CancellationToken.None);
                        Engine.Launch();
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "PasterSetup.log"), $"{DateTime.Now:s} {ex}\r\n"); } catch { }
                    // silent update failed: show the normal window so the user can retry
                    if (mode == Mode.Uninstall) return 3;
                    silent = false;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new SetupForm(mode, payload, version, autoStart: mode == Mode.Update);
            string? preview = args.FirstOrDefault(a => a.StartsWith("/preview=", StringComparison.OrdinalIgnoreCase))?.Substring(9);
            if (preview != null) form.Preview(preview);
            Application.Run(form);
            return 0;
        }

        static bool IsInside(string file, string dir) =>
            Path.GetFullPath(file).StartsWith(Path.GetFullPath(dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }
}
