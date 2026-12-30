using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
[assembly: AssemblyTitle("Okk Tools 安装向导")]
[assembly: AssemblyProduct("Okk Tools")]
[assembly: AssemblyFileVersion("1.1.3.0")]
static class SetupLauncher {
    [STAThread]
    static int Main() {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                  "OkkToolsSetup-" + Guid.NewGuid().ToString("N"));
        string setup = Path.Combine(dir, "Wizard.exe");
        try {
            Directory.CreateDirectory(dir);
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("Wizard.exe"))
            using (var output = new FileStream(setup, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                source.CopyTo(output);
            var start = new ProcessStartInfo(setup) { UseShellExecute = false, WorkingDirectory = dir };
            start.EnvironmentVariables["TEMP"] = dir;
            start.EnvironmentVariables["TMP"] = dir;
            using (var wizard = Process.Start(start)) {
                wizard.WaitForExit();
                return wizard.ExitCode;
            }
        } catch (Exception e) {
            MessageBox.Show("无法打开安装向导。\n" + e.Message, "Okk Tools", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        } finally {
            try { File.Delete(setup); Directory.Delete(dir, false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
