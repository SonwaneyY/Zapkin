// The app: lives by the clock and shows Zapkin when it is time to plug in or unplug.
//   (nothing)      open the settings window; from anywhere but its installed place, offer to install
//   --background   start quietly, used at sign-in
//   --install      install or update without asking
//   --uninstall    remove everything
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Zapkin")]
[assembly: AssemblyProduct("Zapkin")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.7.2")]

namespace Zapkin
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Func<string, bool> has = name => args.Contains(name);
            try
            {
                if (has("--uninstall")) { Setup.Uninstall(); return 0; }
                if (has("--install")) { Setup.Install(); return 0; }
            }
            catch (Exception e) { MessageBox.Show(e.Message, "Zapkin", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
            if (!Setup.RunsInstalled) { new SetupWindow().Show(); return 0; }
            if (has("--background") && !Settings.On) return 0;
            App.Run(!has("--background"));
            return 0;
        }
    }

    public class App
    {
        public const string RunningName = "ZapkinApp", ShowName = "ZapkinAppShow", QuitName = "ZapkinAppQuit";
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly NotifyIcon icon; readonly SynchronizationContext thread;
        Settings settings; Reminder reminder = new Reminder(); Manager window; bool visiting, quitting; string thankYou;

        public static Icon Icon(int size) { using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) return new Icon(file, size, size); }

        public static void Run(bool open)
        {
            using (var running = new Mutex(false, RunningName))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName))
            using (var quit = new EventWaitHandle(false, EventResetMode.ManualReset, QuitName))
            {
                bool first; try { first = running.WaitOne(0); } catch (AbandonedMutexException) { first = true; }
                if (!first) { if (open) { AllowSetForegroundWindow(-1); show.Set(); } return; } // the copy that runs opens its window
                quit.Reset();
                var app = new App();
                ThreadPool.RegisterWaitForSingleObject(show, (s, late) => app.Do(app.OpenWindow), null, -1, false);
                ThreadPool.RegisterWaitForSingleObject(quit, (s, late) => app.Do(app.Quit), null, -1, true);
                if (Settings.On) app.Start();
                if (open) app.OpenWindow();
                Application.Run();
                app.icon.Dispose();
                running.ReleaseMutex();
            }
        }

        App()
        {
            thread = new WindowsFormsSynchronizationContext();
            var menu = Menu.Create();
            Menu.Add(menu, "Manage").Click += (s, a) => OpenWindow();
            Menu.Add(menu, "Quit").Click += (s, a) => Quit(); // starts again at the next sign-in
            icon = new NotifyIcon { Icon = Icon(SystemInformation.SmallIconSize.Width), Text = "Zapkin", ContextMenuStrip = menu };
            timer.Tick += (s, a) => Check();
        }

        void Do(Action action) { thread.Post(s => action(), null); }

        void Start() { reminder = new Reminder(); settings = Settings.Load(); icon.Visible = true; timer.Interval = 1000; timer.Start(); }
        void Pause() { timer.Stop(); stop.Set(); icon.Visible = false; }
        void Quit()
        {
            if (quitting) return; quitting = true;
            timer.Stop(); stop.Set(); icon.Visible = false; if (window != null) window.Close();
            if (!visiting) Application.ExitThread(); // otherwise right after the visit
        }

        // --- For the settings window, which has its own thread ---

        public void Switch(bool on) { Settings.On = on; Do(() => { if (quitting) return; if (on) Start(); else Pause(); }); }
        public void Use(Settings latest) { latest.Save(); Do(() => { settings = latest; reminder = new Reminder(); }); }
        public void Preview(int stage, int percent)
        {
            int left = SystemInformation.PowerStatus.BatteryLifeRemaining; if (left <= 0) left = 2400; // Windows has no estimate while plugged in, so the preview uses 40 minutes
            Do(() => { if (!visiting) Visit(stage, percent, stage >= 3 ? 10 : 0, left); });
        }

        void OpenWindow()
        {
            if (quitting) return;
            if (window != null && window.BringForward()) return;
            Manager opened = null;
            opened = window = new Manager(this, () => Do(() =>
            {
                if (window != opened) return;
                window = null; if (!Settings.On) Quit(); // nothing left to do
            }));
        }

        // --- Reminders ---

        void Check()
        {
            if (visiting) return;
            timer.Stop(); // a visit keeps handling clicks, so do not start a second check during it
            try
            {
                var battery = Battery.Read();
                // Nobody sees a reminder on the lock screen, so they wait until the screen is unlocked
                if (battery != null && Process.GetProcessesByName("LogonUI").Length == 0)
                {
                    string thanks = reminder.TakeThanks(battery);
                    if (thanks != null) Visit(thanks, "happy", battery.Percent, null, null);
                    var asked = reminder; int stage = quitting || !icon.Visible ? -1 : asked.Step(battery, DateTime.Now, settings);
                    if (stage >= 0) { string result = Visit(stage, battery.Percent, asked.SnoozeMinutes(stage), SystemInformation.PowerStatus.BatteryLifeRemaining); asked.Complete(stage, result, thankYou, battery, DateTime.Now); }
                }
            }
            finally
            {
                // Look more often while a thank-you is waiting, so it comes right after the charger changes
                timer.Interval = reminder.ThanksWaiting ? 2000 : 15000;
                if (!quitting && icon.Visible) timer.Start();
            }
        }

        string Visit(int stage, int percent, int snooze, int secondsLeft)
        {
            thankYou = Stage.ThanksFor(stage);
            return Visit(Stage.LineFor(stage, percent, secondsLeft), Stage.All[stage].Mood, percent, thankYou, snooze > 0 ? Stage.SnoozeLine(snooze) : null);
        }

        // Shows Zapkin and returns how it ended: ignored, dismissed (clicked), done (charger changed) or stopped
        string Visit(string line, string mood, int percent, string thanks, string snooze)
        {
            visiting = true; stop.Reset();
            try { SystemSounds.Exclamation.Play(); return Zapkin.Visit.Run(line, mood, percent, thanks, snooze, stop); }
            catch (Exception) { icon.ShowBalloonTip(10000, "Zapkin", line, ToolTipIcon.None); return "ignored"; } // plain notification if he cannot be drawn
            finally { visiting = false; if (quitting) Application.ExitThread(); }
        }
    }
}
