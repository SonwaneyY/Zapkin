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
        public static readonly Settings Default = new Settings(new[] { 100 }, new[] { 2, 5, 5, 10 }, new[] { 20 });

        public readonly int[] UnplugAt, RepeatMinutes, PlugInAt; // lowest first, in order, highest first

        public Settings(IEnumerable<int> unplugAt, IEnumerable<int> repeatMinutes, IEnumerable<int> plugInAt)
        {
            UnplugAt = unplugAt.Distinct().OrderBy(n => n).ToArray(); RepeatMinutes = repeatMinutes.ToArray(); PlugInAt = plugInAt.Distinct().OrderByDescending(n => n).ToArray();
            if (UnplugAt.Length == 0 || PlugInAt.Length == 0 || RepeatMinutes.Length == 0 || UnplugAt.Concat(PlugInAt).Any(n => n < 1 || n > 100)
                || RepeatMinutes.Any(n => n < 1 || n > 1440) || PlugInAt[0] >= UnplugAt[0]) throw new ArgumentException("These levels do not work together.");
        }

        // The stage for a level. The lowest plug-in level is the urgent one, unless it is the only one and not that low.
        public int PlugInStage(int level) { return level == PlugInAt.Last() && (PlugInAt.Length > 1 || level <= 10) ? 1 : 0; }
        public int UnplugStage(int level) { return level == UnplugAt.Last() ? 3 : 2; }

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
        public string Name, Mood; public string[] Lines, Thanks;
        // Small, dry and a bit dramatic. Polite while you listen, theatrical when you do not, and he forgives you at once.
        // Charging is eating. He always says what to do when it matters. From index 4 on: still plugged in when full, firmer each time.
        public static readonly Stage[] All = {
            new Stage { Name = "Low", Mood = "meh", Lines = new[] { "No pressure.", "I've had worse.", "Seen the charger?" }, // comes after the time left
                Thanks = new[] { "Oh, that's the good stuff.", "Finally, dinner.", "Nice one. I was starving." } },
            new Stage { Name = "Very low", Mood = "worried", Lines = new[] { "This is it. Time to plug me in.", "I can see the light. Plug me in.", "It's getting dark in here. Charger, please." },
                Thanks = new[] { "Great save. I owe you one.", "I knew you'd come. Mostly.", "Too close. Let's not do that again." } },
            new Stage { Name = "Nearly full", Mood = "beam", Lines = new[] { "Almost there, buddy.", "Nearly full. Don't wander off.", "A few more sips and I'm done." },
                Thanks = new[] { "Nice timing.", "Leaving room for dessert. Smart.", "That'll do nicely." } },
            new Stage { Name = "Full", Mood = "bliss", Lines = new[] { "I'm full. You can pull the plug.", "Fully charged. Unplug now.", "That was lovely. Unplug me, please." },
                Thanks = new[] { "Great job. We're good to go.", "Right on time. I'm impressed.", "Off we go." } },
            new Stage { Name = "Overdue 1", Mood = "meh", Lines = new[] { "Still full over here. Just saying.", "Hello? You can unplug me now.", "You forgot about me, didn't you?" },
                Thanks = new[] { "There we go.", "No harm done.", "I'll pretend that was quick." } },
            new Stage { Name = "Overdue 2", Mood = "worried", Lines = new[] { "I can't eat another bite. Unplug me.", "I've been full for a while. Please unplug me.", "I'm going to pop. Please unplug me." },
                Thanks = new[] { "Much better. I can breathe.", "Nice one. That was getting tight.", "I'll skip dinner tonight." } },
            new Stage { Name = "Overdue 3", Mood = "cross", Lines = new[] { "I'm aging as we speak. Unplug me.", "This is wearing me out. Unplug me.", "We talked about this. Unplug me." },
                Thanks = new[] { "Good call. No hard feelings.", "Apology accepted.", "Fine. We're friends again." } },
            new Stage { Name = "Overdue 4", Mood = "panic", Lines = new[] { "You're shortening my life. Unplug me now.", "Tell the charger it's over. Unplug me now.", "So this is how it ends. Unplug me now." },
                Thanks = new[] { "Phew. I was writing my will.", "You came back. I'd given up on you.", "My life flashed by. It was mostly cables." } },
        };

        static readonly Random chance = new Random(); static readonly Dictionary<string[], int> said = new Dictionary<string[], int>();
        // One of these, but never the one he used last time
        static string Pick(string[] options)
        {
            int last, now; if (!said.TryGetValue(options, out last)) now = chance.Next(options.Length);
            else { now = chance.Next(options.Length - 1); if (now >= last) now++; }
            said[options] = now; return options[now];
        }

        public static string LineFor(int stage, int percent, int secondsLeft)
        {
            if (stage == 0) return LowLine(secondsLeft);
            return stage == 3 && percent < 100 ? "That's plenty for me. Unplug now." : Pick(All[stage].Lines);
        }
        public static string ThanksFor(int stage) { return Pick(All[stage].Thanks); }
        // Uses Windows' own estimate of the time left, when it has one
        static string LowLine(int secondsLeft)
        {
            int minutes = (int)Math.Round(secondsLeft / 300.0) * 5;
            if (secondsLeft <= 0) return "I'm running low. Seen the charger?";
            if (minutes < 5) return "A few minutes left. This is not a drill.";
            return "About " + (minutes < 90 ? minutes + " minutes" : Math.Round(minutes / 60.0) + " hours") + " left. " + Pick(All[0].Lines);
        }
        // What he says when he is clicked away
        public static string SnoozeLine(int minutes) { return (minutes <= 10 ? "Rude." : minutes <= 20 ? "Again?" : "I felt that one.") + " Back in " + minutes + " minutes."; }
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
                plugInMark = low; return settings.PlugInStage(low);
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

        // Takes in how a visit ended, and the thank-you to keep if the charger changes later
        public void Complete(int stage, string result, string later, Battery battery, DateTime now)
        {
            thanks = null;
            if (result == "ignored") { thanks = later; thanksWhenPlugged = !battery.Plugged; }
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
