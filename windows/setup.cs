// Puts the app in its place for this user only, and takes it out again. The app file is its own installer.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Zapkin
{
    static class Setup
    {
        const string Name = "Zapkin", ListKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Zapkin";
        public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name), Exe = Path.Combine(Folder, Name + ".exe");
        static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk");
        static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

        public static bool RunsInstalled { get { return string.Equals(Self, Exe, StringComparison.OrdinalIgnoreCase); } }
        public static bool Installed { get { return File.Exists(Exe); } }

        public static void Install()
        {
            bool first = !Installed;
            RemoveOldScript(); CloseRunning(); Directory.CreateDirectory(Folder);
            if (!RunsInstalled) { var app = File.ReadAllBytes(Self); Retry(() => File.WriteAllBytes(Exe, app)); }

            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic link = shell.CreateShortcut(Shortcut);
            link.TargetPath = Exe; link.WorkingDirectory = Folder; link.Description = "Tells you when to plug in and when to unplug"; link.Save();

            // The entry under Installed apps in Windows settings
            using (var key = Registry.CurrentUser.CreateSubKey(ListKey))
            {
                key.SetValue("DisplayName", Name); key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version.ToString(3)); key.SetValue("DisplayIcon", Exe);
                key.SetValue("InstallLocation", Folder); key.SetValue("UninstallString", "\"" + Exe + "\" --uninstall"); key.SetValue("QuietUninstallString", "\"" + Exe + "\" --uninstall");
                key.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024)); key.SetValue("NoModify", 1); key.SetValue("NoRepair", 1);
            }
            if (first) Settings.On = true; // an update keeps the switch as it was
            Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = false, WorkingDirectory = Folder }).Dispose();
        }

        public static void Uninstall()
        {
            CloseRunning(); Settings.On = false;
            Registry.CurrentUser.DeleteSubKeyTree(Settings.Key, false); Registry.CurrentUser.DeleteSubKeyTree(ListKey, false);
            if (File.Exists(Shortcut)) File.Delete(Shortcut);
            if (!Installed) return;
            if (!RunsInstalled) { Retry(() => File.Delete(Exe)); Directory.Delete(Folder); return; }
            // A program cannot delete itself while it runs, so this happens a moment later. The folder only goes if it is empty.
            Process.Start(new ProcessStartInfo("cmd.exe", "/d /c \"ping -n 3 127.0.0.1 >nul & del \"" + Exe + "\" & rmdir \"" + Folder + "\"\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() }).Dispose();
        }

        static void CloseRunning()
        {
            EventWaitHandle quit; if (EventWaitHandle.TryOpenExisting(App.QuitName, out quit)) using (quit) quit.Set();
            for (int i = 0; i < 100; i++)
            {
                Mutex running; if (!Mutex.TryOpenExisting(App.RunningName, out running)) return;
                running.Dispose(); Thread.Sleep(100);
            }
            throw new IOException("Zapkin is still running. Quit it from the icon by the clock, then try again.");
        }

        // The first version was a script that started from the Startup folder
        static void RemoveOldScript()
        {
            EventWaitHandle stop; if (EventWaitHandle.TryOpenExisting("BatteryReminderStop", out stop)) using (stop) stop.Set();
            string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "BatteryReminder.lnk"); if (File.Exists(old)) File.Delete(old);
        }

        // The file can stay locked for a moment after the app has closed
        static void Retry(Action action)
        {
            for (int i = 0; ; i++) try { action(); return; }
                catch (Exception e) { if (i == 25 || !(e is IOException || e is UnauthorizedAccessException)) throw; Thread.Sleep(200); }
        }
    }

    class SetupWindow
    {
        public void Show()
        {
            var window = Look.Load("setup.xaml"); new Portrait(window, (Image)window.FindName("Character"));
            var go = (Button)window.FindName("Go"); var detail = (TextBlock)window.FindName("Detail");
            go.Content = Setup.Installed ? "Update" : "Install";
            detail.Text = Setup.Installed ? "Your settings stay as they are." : "Only for your account. It starts when you sign in, and you can turn that off.";
            ((Button)window.FindName("Close")).Click += (s, a) => window.Close();
            go.Click += async (s, a) =>
            {
                go.IsEnabled = false;
                try { await System.Threading.Tasks.Task.Run(() => Setup.Install()); window.Close(); }
                catch (Exception e) { detail.Text = e.Message; go.IsEnabled = true; }
            };
            window.ContentRendered += (s, a) => window.Activate();
            window.ShowDialog();
        }
    }
}
