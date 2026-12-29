// When to speak up and what to say. No windows in here.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Zapkin
{
    public class Settings
    {
        public const string Key = @"Software\Zapkin";
        const string StartKey = @"Software\Microsoft\Windows\CurrentVersion\Run", StartName = "Zapkin";
        public static readonly Settings Default = new Settings(new[] { 95, 100 }, new[] { 2, 5, 5, 10 }, new[] { 20, 10 });

        public readonly int[] UnplugAt, RepeatMinutes, PlugInAt; // lowest first, in order, highest first

        public Settings(IEnumerable<int> unplugAt, IEnumerable<int> repeatMinutes, IEnumerable<int> plugInAt)
        {
            UnplugAt = unplugAt.Distinct().OrderBy(n => n).ToArray(); RepeatMinutes = repeatMinutes.ToArray(); PlugInAt = plugInAt.Distinct().OrderByDescending(n => n).ToArray();
            if (UnplugAt.Length == 0 || PlugInAt.Length == 0 || RepeatMinutes.Length == 0 || UnplugAt.Concat(PlugInAt).Any(n => n < 1 || n > 100)
                || RepeatMinutes.Any(n => n < 1 || n > 1440) || PlugInAt[0] >= UnplugAt[0]) throw new ArgumentException("These levels do not work together.");
        }

        // The saved settings, or the normal ones if there are none or they make no sense
        public static Settings Load()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (key == null) return Default;
                    Func<string, IEnumerable<int>> read = name => ((string)key.GetValue(name, "")).Split(',').Select(int.Parse).ToArray();
                    return new Settings(read("UnplugAt"), read("RepeatMinutes"), read("PlugInAt"));
                }
            }
            catch (Exception) { return Default; }
        }
        public void Save()
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                key.SetValue("UnplugAt", string.Join(",", UnplugAt)); key.SetValue("RepeatMinutes", string.Join(",", RepeatMinutes)); key.SetValue("PlugInAt", string.Join(",", PlugInAt));
            }
        }

        // On means: starts when you sign in, and reminds while it runs
        public static bool On
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(StartKey)) return key != null && key.GetValue(StartName) != null; }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(StartKey))
                    if (value) key.SetValue(StartName, "\"" + Setup.Exe + "\" --background"); else key.DeleteValue(StartName, false);
            }
        }
    }

    public class Battery
    {
        public int Percent; public bool Plugged, Charging;
        // The battery right now, or null if there is none
        public static Battery Read()
        {
            var p = SystemInformation.PowerStatus;
            if ((p.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 || p.BatteryLifePercent > 1) return null; // above 1 means unknown
            return new Battery { Percent = (int)Math.Round(p.BatteryLifePercent * 100), Plugged = p.PowerLineStatus == PowerLineStatus.Online, Charging = (p.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 };
        }
    }

    public class Stage
    {
        public string Name, Mood, Line, Thanks;
        // From index 4 on: still plugged in when full, firmer each time
        public static readonly Stage[] All = {
            new Stage { Name = "Low", Mood = "meh", Line = "", Thanks = "Nice one. Thanks, buddy." },
            new Stage { Name = "Very low", Mood = "worried", Line = "This is it. Time to plug me in.", Thanks = "Great save. I owe you one." },
            new Stage { Name = "Nearly full", Mood = "beam", Line = "Almost there, buddy.", Thanks = "Nice timing, buddy." },
            new Stage { Name = "Full", Mood = "bliss", Line = "Fully charged. Unplug now.", Thanks = "Great job. We're good to go." },
            new Stage { Name = "Overdue 1", Mood = "meh", Line = "I'm full, buddy. You can unplug me.", Thanks = "There we go. Thanks, buddy." },
            new Stage { Name = "Overdue 2", Mood = "worried", Line = "I've been full for a while. Please unplug me.", Thanks = "Much better. Nice one." },
            new Stage { Name = "Overdue 3", Mood = "cross", Line = "This is wearing me out. Unplug me.", Thanks = "Good call. No hard feelings." },
            new Stage { Name = "Overdue 4", Mood = "panic", Line = "You're shortening my life. Unplug me now.", Thanks = "Phew. Thanks for coming back, buddy." },
        };

        public static string LineFor(int stage, int percent, int secondsLeft)
        {
            if (stage == 0) return LowLine(secondsLeft);
            return stage == 3 && percent < 100 ? "That's enough charge. Unplug now." : All[stage].Line;
        }
        // Uses Windows' own estimate of the time left, when it has one
        public static string LowLine(int secondsLeft)
        {
            int minutes = (int)Math.Round(secondsLeft / 300.0) * 5;
            if (secondsLeft <= 0) return "I'm running low. Time to find the charger.";
            if (minutes < 5) return "Only a few minutes left on this charge.";
            return minutes < 90 ? "About " + minutes + " minutes left on this charge." : "About " + Math.Round(minutes / 60.0) + " hours left on this charge.";
        }
    }

    // Keeps track of what was already said. Each level comes once per charge or discharge.
    public class Reminder
    {
        int unplugMark, repeats, snoozes, plugInMark = 101; DateTime? due; string thanks; bool thanksWhenPlugged;

        // The stage that is due now, or -1
        public int Step(Battery battery, DateTime now, Settings settings)
        {
            int percent = battery.Percent, top = settings.UnplugAt.Last();
            if (!battery.Plugged || percent < settings.UnplugAt[0]) { unplugMark = repeats = snoozes = 0; due = null; }
            if (battery.Plugged || percent > settings.PlugInAt[0]) plugInMark = 101;

            if (!battery.Plugged)
            {
                int low = settings.PlugInAt.LastOrDefault(n => n >= percent);
                if (low == 0 || low >= plugInMark) return -1;
                plugInMark = low; return low == settings.PlugInAt.Last() ? 1 : 0;
            }
            int mark = settings.UnplugAt.LastOrDefault(n => n <= percent);
            if (mark > unplugMark)
            {
                unplugMark = mark; if (mark != top) return 2;
                due = now.AddMinutes(settings.RepeatMinutes[0]); return 3;
            }
            if (due == null || now < due) return -1;
            repeats++; // the last gap and the last message keep repeating
            due = now.AddMinutes(settings.RepeatMinutes[Math.Min(repeats, settings.RepeatMinutes.Length - 1)]);
            return Math.Min(3 + repeats, Stage.All.Length - 1);
        }

        // How long a click would snooze: 10 minutes, then 20, 30... Before full there is no snooze, only the next level.
        public int SnoozeMinutes(int stage) { return stage >= 3 ? 10 * (snoozes + 1) : 0; }

        // Takes in how a visit ended
        public void Complete(int stage, string result, Battery battery, DateTime now)
        {
            thanks = null;
            if (result == "ignored") { thanks = Stage.All[stage].Thanks; thanksWhenPlugged = !battery.Plugged; }
            if (result == "dismissed" && stage >= 3) { due = now.AddMinutes(SnoozeMinutes(stage)); snoozes++; }
        }

        // The thank-you that is due when the charger changes after a visit has ended, or null
        public string TakeThanks(Battery battery)
        {
            if (thanks == null || battery.Plugged != thanksWhenPlugged) return null;
            string text = thanks; thanks = null; return text;
        }
        public bool ThanksWaiting { get { return thanks != null; } }
    }
}
