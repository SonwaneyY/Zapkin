// The settings window
using System;
using System.Collections.Generic;
using Stream = System.IO.Stream;
using StreamReader = System.IO.StreamReader;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Animation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Zapkin
{
    static class Look
    {
        static Stream Open(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
        static string Read(string name) { using (var text = new StreamReader(Open(name))) return text.ReadToEnd(); }
        // The picture for the title bar, twice its size so it stays sharp when the display is scaled
        public static ImageSource Logo() { return BitmapDecoder.Create(Open("app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderBy(f => f.PixelWidth).First(f => f.PixelWidth >= 40); }
        public static Window Load(string name)
        {
            string page = Read(name).Replace("<!--STYLES-->", Read("styles.xaml"));
            if (!SystemParameters.ClientAreaAnimation) page = System.Text.RegularExpressions.Regex.Replace(page, "Duration=\"[^\"]*\"", "Duration=\"0:0:0\""); // animations are off in Windows
            var window = (Window)XamlReader.Parse(page);
            // On a small screen everything gets a little smaller, so it never needs to scroll
            var content = (FrameworkElement)window.Content; double shown = 1;
            content.SizeChanged += (s, a) =>
            {
                double fits = Math.Min(1, (SystemParameters.WorkArea.Height - 16) / content.ActualHeight);
                if (Math.Abs(fits - shown) > 0.005) { shown = fits; content.LayoutTransform = new ScaleTransform(fits, fits); }
            };
            window.Icon = BitmapFrame.Create(Open("app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return window;
        }
    }

    // Zapkin inside a window. He looks at the mouse.
    class Portrait
    {
        readonly Window window; readonly Image image; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        readonly bool still = !SystemParameters.ClientAreaAnimation; WriteableBitmap bitmap; int[] shown; double scale = 1, last, lookX, lookY;
        const double Wide = 56, High = 72, Unit = 2.2, Foot = 1;
        public string Mood = "beam"; public int Level = 100;

        public Portrait(Window window, Image image)
        {
            this.window = window; this.image = image; image.Width = Wide; image.Height = High;
            window.SourceInitialized += (s, a) => Fit(PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice.M11);
            window.DpiChanged += (s, a) => Fit(a.NewDpi.DpiScaleX);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; timer.Tick += (s, a) => Draw(); timer.Start();
            window.Closed += (s, a) => timer.Stop();
        }
        // Drawn at the size of the screen's own pixels, so he is sharp at any display scaling
        void Fit(double now) { scale = now; shown = null; Draw(); }
        void Draw()
        {
            if (window.WindowState == WindowState.Minimized) return;
            var mouse = Mouse.GetPosition(image); double x = mouse.X - Wide / 2, y = mouse.Y - (High - Foot + Figure.Eyes * Unit), far = Math.Sqrt(x * x + y * y);
            double now = clock.Elapsed.TotalSeconds, near = 1 - Math.Exp((last - now) * 11); last = now;
            lookX += ((far < 30 ? 0 : x / far) - lookX) * near; lookY += ((far < 30 ? 0 : y / far) - lookY) * near;
            int w = (int)Math.Round(Wide * scale), h = (int)Math.Round(High * scale);
            var pixels = Picture.Character(w, h, Unit * scale, Foot * scale, now, Level, Mood, still, lookX, lookY);
            if (shown != null && shown.SequenceEqual(pixels)) return;
            if (shown == null) image.Source = bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
            bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0); shown = pixels;
        }
    }

    public class Manager
    {
        static readonly string[] Paces = { "10,15,20,30", "2,5,5,10", "1,2,2,5" }; // relaxed, steady, pushy
        static readonly string[] Asks = { "Remind me to unplug at", "Remind me to plug in at", "Remind me again if I forget to unplug" };
        static readonly int[][] Next = { new[] { 90, 80, 95, 85, 70, 100, 75, 60, 65, 55 }, new[] { 10, 30, 5, 15, 25, 20, 40, 35, 45, 50 } }; // what Add tries first
        const int Most = 10;

        readonly App app; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); readonly ManualResetEvent ready = new ManualResetEvent(false);
        Dispatcher dispatcher; Window window; Portrait portrait; Settings settings;
        TextBlock headline, detail; ToggleButton power; Button undo, add; RadioButton[] tabs, pace; Border pill; ScrollViewer list; StackPanel body; StackPanel[] panels;
        readonly List<LevelRow>[] rows = { new List<LevelRow>(), new List<LevelRow>() }; // unplug at, plug in at
        double saveAt = double.MaxValue, noteUntil; bool filling; int tab, cap, undoTab; int[] before; readonly int[] shows = new int[3];

        // Opens the window on its own thread, so a visit on the desktop never slows it down
        public Manager(App app, Action closed)
        {
            this.app = app;
            var thread = new Thread(() => { try { Open(); window.ShowDialog(); } finally { ready.Set(); closed(); Dispatcher.CurrentDispatcher.InvokeShutdown(); } });
            thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.WaitOne(10000);
        }

        // False if it is closing already
        public bool BringForward()
        {
            if (dispatcher == null || dispatcher.HasShutdownStarted || window == null) return false;
            dispatcher.BeginInvoke(new Action(() => { window.WindowState = WindowState.Normal; window.Topmost = true; window.Topmost = false; window.Activate(); }));
            return true;
        }
        public void Close() { if (dispatcher != null && !dispatcher.HasShutdownStarted) dispatcher.Invoke(new Action(() => window.Close()), TimeSpan.FromSeconds(3)); }

        T Find<T>(string name) { return (T)window.FindName(name); }

        void Open()
        {
            dispatcher = Dispatcher.CurrentDispatcher; settings = Settings.Load(); window = Look.Load("manager.xaml"); portrait = new Portrait(window, Find<Image>("Character"));
            headline = Find<TextBlock>("Headline"); detail = Find<TextBlock>("Detail"); power = Find<ToggleButton>("Power"); undo = Find<Button>("Undo"); add = Find<Button>("Add");
            body = Find<StackPanel>("Body"); list = Find<ScrollViewer>("List"); pill = Find<Border>("Pill"); Find<Image>("Logo").Source = Look.Logo();
            tabs = Enumerable.Range(0, 3).Select(i => Find<RadioButton>("Tab" + i)).ToArray(); pace = Enumerable.Range(0, 3).Select(i => Find<RadioButton>("Pace" + i)).ToArray();
            panels = Enumerable.Range(0, 3).Select(i => Find<StackPanel>("Rows" + i)).ToArray();

            Fill(0, settings.UnplugAt); Fill(1, settings.PlugInAt);
            for (int i = 0; i < 3; i++) pace[i].IsChecked = Paces[i] == string.Join(",", settings.RepeatMinutes);
            Find<Grid>("Tabs").SizeChanged += (s, a) => MovePill(false);
            for (int i = 0; i < 3; i++)
            {
                int at = i; tabs[i].Checked += (s, a) => ShowTab(at);
                pace[i].Checked += (s, a) => Change(Paces[at].Split(',').Select(int.Parse).ToArray());
            }
            power.Checked += (s, a) => Switch(true); power.Unchecked += (s, a) => Switch(false);
            add.Click += (s, a) => Add(); undo.Click += (s, a) => Undo();
            Find<Button>("UseLimit").Click += (s, a) => { Keep(0); Fill(0, new[] { cap }); Note(cap + "% it is.", 6); Change(settings.RepeatMinutes); };
            Find<Button>("Preview").Click += (s, a) => Preview();
            Find<Button>("Close").Click += (s, a) => window.Close();
            Find<Button>("Minimize").Click += (s, a) => window.WindowState = WindowState.Minimized;
            window.MouseDown += (s, a) => Keyboard.ClearFocus(); // a click beside the box is the end of typing
            window.Closing += (s, a) => { foreach (var row in rows[0].Concat(rows[1]).ToArray()) row.Take(); if (saveAt < double.MaxValue) Save(); };
            window.ContentRendered += (s, a) => { window.Activate(); ready.Set(); };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
            timer.Tick += (s, a) => { if (clock.Elapsed.TotalSeconds >= saveAt) Save(); Refresh(); };
            timer.Start(); window.Closed += (s, a) => timer.Stop();
            ShowTab(0); Refresh();
        }

        // A line beside him for a while. While there is something to undo, it stays.
        void Note(string text, double seconds) { detail.Text = text; noteUntil = clock.Elapsed.TotalSeconds + seconds; undo.Visibility = before != null ? Visibility.Visible : Visibility.Collapsed; }

        void Switch(bool on)
        {
            if (filling) return; before = null; noteUntil = 0;
            try { app.Switch(on); if (on) Note("I'll start when you sign in", 3); }
            catch (Exception e) { Note(e.Message, 6); }
            Refresh();
        }

        // --- Tabs ---

        void ShowTab(int now)
        {
            tab = now; for (int i = 0; i < 3; i++) panels[i].Visibility = i == tab ? Visibility.Visible : Visibility.Collapsed;
            Find<TextBlock>("Ask").Text = Asks[tab]; list.ScrollToTop(); MovePill(true); Refresh();
        }
        // The pill slides under the chosen tab
        void MovePill(bool glide)
        {
            double third = Find<Grid>("Tabs").ActualWidth / 3; if (third < 9) return;
            pill.Width = third - 8; var move = (TranslateTransform)pill.RenderTransform;
            var time = TimeSpan.FromSeconds(glide && SystemParameters.ClientAreaAnimation ? 0.26 : 0);
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(third * tab, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        // Each click shows the next reminder of the tab that is open
        void Preview()
        {
            var all = tab == 0 ? settings.UnplugAt.Select(n => new[] { settings.UnplugStage(n), n }).ToArray() : tab == 1 ? settings.PlugInAt.Select(n => new[] { settings.PlugInStage(n), n }).ToArray()
                : Enumerable.Range(4, Stage.All.Length - 4).Select(n => new[] { n, settings.UnplugAt.Last() }).ToArray();
            var one = all[shows[tab]++ % all.Length]; app.Preview(one[0], one[1]);
        }

        // --- Levels ---

        int[] Levels(int of) { return rows[of].Select(r => r.Level).ToArray(); }

        void Fill(int of, int[] levels)
        {
            rows[of].Clear(); panels[of].Children.Clear();
            foreach (int level in levels) rows[of].Add(Row(of, level, levels));
            Sort(of);
        }
        LevelRow Row(int of, int level, int[] all)
        {
            // Short lines are easier to aim on: the top half for unplugging, the bottom half for plugging in, unless a saved level lies outside
            int lowest = of == 0 ? Math.Min(50, all.Min()) : 1, highest = of == 0 ? 100 : Math.Max(50, all.Max());
            return new LevelRow(window, of == 0 ? "Unplug reminder" : "Plug in reminder", level, lowest, highest, Beside, (row, to) => Free(of, row, to),
                row => { before = null; if (Unsorted(of)) dispatcher.BeginInvoke(new Action(() => Sort(of))); Change(settings.RepeatMinutes); }, row => Remove(of, row));
        }
        // As far as the levels beside it allow
        int Beside(LevelRow row, int to)
        {
            var others = rows[0].Concat(rows[1]).Where(r => r != row).Select(r => r.Level).ToArray();
            return Math.Max(others.Where(n => n < row.Level).DefaultIfEmpty(0).Max() + 1, Math.Min(others.Where(n => n > row.Level).DefaultIfEmpty(101).Min() - 1, to));
        }
        // The nearest number that is not taken, or 0. Unplug levels stay above the plug-in levels.
        int Free(int of, LevelRow row, int to)
        {
            int low = of == 0 ? Levels(1).Max() + 1 : 1, high = of == 0 ? 100 : Levels(0).Min() - 1; var taken = rows[of].Where(r => r != row).Select(r => r.Level).ToArray();
            return Enumerable.Range(low, Math.Max(0, high - low + 1)).Where(n => !taken.Contains(n)).OrderBy(n => Math.Abs(n - to)).DefaultIfEmpty(row == null ? 0 : row.Level).First();
        }
        bool Unsorted(int of) { var now = Levels(of); return !now.SequenceEqual(Order(of, now)); }
        static IEnumerable<int> Order(int of, IEnumerable<int> levels) { return of == 0 ? levels.OrderBy(n => n) : levels.OrderByDescending(n => n); }
        void Sort(int of)
        {
            var sorted = Order(of, Levels(of)).Select(n => rows[of].First(r => r.Level == n)).ToArray(); rows[of].Clear(); rows[of].AddRange(sorted);
            for (int i = 0; i < sorted.Length; i++)
            {
                sorted[i].Removable = sorted.Length > 1; var children = panels[of].Children;
                if (i < children.Count && children[i] == sorted[i].View) continue;
                children.Remove(sorted[i].View); children.Insert(i, sorted[i].View);
            }
        }

        void Add()
        {
            if (tab > 1 || rows[tab].Count >= Most) return;
            int level = Next[tab].FirstOrDefault(n => Free(tab, null, n) == n); if (level == 0) level = Free(tab, null, 50); if (level == 0) return;
            before = null; var row = Row(tab, level, Levels(tab).Concat(new[] { level }).ToArray()); rows[tab].Add(row); Sort(tab); Change(settings.RepeatMinutes);
            if (SystemParameters.ClientAreaAnimation) row.View.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.24)));
            window.UpdateLayout(); row.Type();
        }
        void Remove(int of, LevelRow row)
        {
            if (rows[of].Count < 2) return; Keep(of); int at = rows[of].IndexOf(row);
            rows[of].Remove(row); panels[of].Children.Remove(row.View); Sort(of); rows[of][Math.Min(at, rows[of].Count - 1)].Focus();
            Note(row.Level + "% is gone.", 6); Change(settings.RepeatMinutes);
        }
        void Keep(int of) { before = Levels(of); undoTab = of; }
        void Undo()
        {
            if (before == null) return; var back = before; before = null; noteUntil = 0;
            tabs[undoTab].IsChecked = true; Fill(undoTab, back); Change(settings.RepeatMinutes);
        }

        void Change(int[] repeatMinutes)
        {
            try { settings = new Settings(Levels(0), repeatMinutes, Levels(1)); } catch (ArgumentException) { return; }
            saveAt = clock.Elapsed.TotalSeconds + 0.8; // once the moving stops
            Refresh();
        }
        void Save()
        {
            saveAt = double.MaxValue;
            try { app.Use(settings); if (before == null) Note("Got it. Saved.", 2); } catch (Exception e) { Note("I couldn't save that. " + e.Message, 6); }
        }

        // --- What is going on ---

        void Refresh()
        {
            var battery = Battery.Read(); bool on = Settings.On;
            filling = true; power.IsChecked = on; filling = false;
            headline.Text = on ? "On watch" : "Off duty";
            if (body.IsEnabled != on || body.Opacity == 1 != on)
            {
                body.IsEnabled = on; body.BeginAnimation(UIElement.OpacityProperty, null); body.Opacity = on ? 1 : 0.32;
            }
            if (battery != null) portrait.Level = battery.Percent;
            portrait.Mood = !on ? "meh" : battery != null && !battery.Plugged && battery.Percent <= settings.PlugInAt[0] ? "worried" : "beam";
            add.Visibility = tab < 2 ? Visibility.Visible : Visibility.Collapsed; add.IsEnabled = tab < 2 && rows[tab].Count < Most; add.Opacity = tab < 2 && rows[tab].Count >= Most ? 0.4 : 1;

            // Some laptops stop charging early, so the first unplug level would never come
            bool held = battery != null && battery.Plugged && !battery.Charging && battery.Percent >= 50 && battery.Percent < settings.UnplugAt[0];
            Find<Border>("Limit").Visibility = held && tab == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (held)
            {
                cap = battery.Percent / 5 * 5; Find<TextBlock>("LimitNote").Text = "Your laptop stops charging at " + battery.Percent + "%, so I'd never show up.";
                Find<Button>("UseLimit").Content = "Use " + cap + "%";
            }
            if (clock.Elapsed.TotalSeconds < noteUntil) return;
            before = null; undo.Visibility = Visibility.Collapsed;
            detail.Text = !on ? "I'm resting. No reminders." : battery == null ? "No battery in here. Awkward." : battery.Percent + "%, " + (battery.Plugged ? "plugged in" : "on battery");
        }
    }
}
