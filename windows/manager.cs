// The settings window
using System;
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

        readonly App app; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); readonly ManualResetEvent ready = new ManualResetEvent(false);
        Dispatcher dispatcher; Window window; Portrait portrait; Settings settings;
        TextBlock headline, detail; ToggleButton power; RadioButton[] pace; Border pill; readonly System.Collections.Generic.List<LevelRow> unplugRows = new System.Collections.Generic.List<LevelRow>(), plugInRows = new System.Collections.Generic.List<LevelRow>();
        double saveAt = double.MaxValue, noteUntil; bool filling; int next, cap;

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
            headline = Find<TextBlock>("Headline"); detail = Find<TextBlock>("Detail"); power = Find<ToggleButton>("Power");
            pace = Enumerable.Range(0, 3).Select(i => Find<RadioButton>("Pace" + i)).ToArray();

            for (int i = 0; i < settings.UnplugAt.Length; i++) AddRow(unplugRows, "UnplugRows", s => s.UnplugAt, i, "Unplug");
            for (int i = 0; i < settings.PlugInAt.Length; i++) AddRow(plugInRows, "PlugInRows", s => s.PlugInAt, i, "Plug in");
            pill = Find<Border>("Pill"); Find<Grid>("Paces").SizeChanged += (s, a) => MovePill(false);
            foreach (var choice in pace)
            {
                var minutes = Paces[Array.IndexOf(pace, choice)];
                choice.Checked += (s, a) => { if (!filling) Change(settings.UnplugAt, minutes.Split(',').Select(int.Parse).ToArray(), settings.PlugInAt); };
            }
            power.Checked += (s, a) => Switch(true); power.Unchecked += (s, a) => Switch(false);
            Find<Button>("UseLimit").Click += (s, a) => Change(new[] { cap - 5, cap }, settings.RepeatMinutes, settings.PlugInAt);
            Find<Button>("Preview").Click += (s, a) => { app.Preview(next); next = (next + 1) % Stage.All.Length; }; // each click shows the next reminder in order
            Find<Button>("Close").Click += (s, a) => window.Close();
            Find<Button>("Minimize").Click += (s, a) => window.WindowState = WindowState.Minimized;
            window.MouseDown += (s, a) => Keyboard.ClearFocus(); // a click beside the box is the end of typing
            window.Closing += (s, a) => { foreach (var row in unplugRows.Concat(plugInRows)) row.Take(); if (saveAt < double.MaxValue) Save(); };
            window.ContentRendered += (s, a) => { window.Activate(); ready.Set(); };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
            timer.Tick += (s, a) => { if (clock.Elapsed.TotalSeconds >= saveAt) Save(); Refresh(); };
            timer.Start(); window.Closed += (s, a) => timer.Stop();
            ShowSettings(); Refresh();
        }

        void Note(string text, double seconds) { detail.Text = text; noteUntil = clock.Elapsed.TotalSeconds + seconds; }

        void Switch(bool on)
        {
            if (filling) return;
            try { app.Switch(on); if (on) Note("Starts when you sign in", 3); }
            catch (Exception e) { Note(e.Message, 6); }
            Refresh();
        }

        // --- Levels ---

        void ShowSettings()
        {
            for (int i = 0; i < unplugRows.Count && i < settings.UnplugAt.Length; i++) unplugRows[i].Show(settings.UnplugAt[i]);
            for (int i = 0; i < plugInRows.Count && i < settings.PlugInAt.Length; i++) plugInRows[i].Show(settings.PlugInAt[i]);
            filling = true;
            var minutes = settings.RepeatMinutes; for (int i = 0; i < 3; i++) pace[i].IsChecked = Paces[i] == string.Join(",", minutes);
            filling = false; MovePill(true);
            Find<TextBlock>("PaceTitle").Text = "If I stay plugged in at " + settings.UnplugAt.Last() + "%";
            Find<TextBlock>("PaceNote").Text = "Again after " + string.Join(", ", minutes) + " minutes, then every " + minutes.Last() + ".";
        }
        void Change(int[] unplugAt, int[] repeatMinutes, int[] plugInAt)
        {
            try { settings = new Settings(unplugAt, repeatMinutes, plugInAt); } catch (ArgumentException) { return; }
            saveAt = clock.Elapsed.TotalSeconds + 0.8; // once the moving stops
            ShowSettings(); Refresh();
        }
        void Save()
        {
            saveAt = double.MaxValue;
            try { app.Use(settings); Note("Saved", 2); } catch (Exception e) { Note("Could not save. " + e.Message, 6); }
        }

        void AddRow(System.Collections.Generic.List<LevelRow> rows, string panel, Func<Settings, int[]> list, int index, string about)
        {
            int[] all = list(settings); bool unplug = all == settings.UnplugAt; about += all.Length > 1 ? ", reminder " + (index + 1) : "";
            // Short lines are easier to aim on: the top half for unplugging, the bottom half for plugging in, unless a saved level lies outside
            int lowest = unplug ? Math.Min(50, all.Min()) : 1, highest = unplug ? 100 : Math.Max(50, all.Max());
            Func<int, int> allowed = to =>
            {
                int now = list(settings)[index]; var others = settings.PlugInAt.Concat(settings.UnplugAt);
                return Math.Max(others.Where(n => n < now).DefaultIfEmpty(0).Max() + 1, Math.Min(others.Where(n => n > now).DefaultIfEmpty(101).Min() - 1, to));
            };
            var row = new LevelRow(window, about, all[index], lowest, highest, allowed, to =>
            {
                int[] unplugAt = (int[])settings.UnplugAt.Clone(), plugInAt = (int[])settings.PlugInAt.Clone(); (unplug ? unplugAt : plugInAt)[index] = to;
                Change(unplugAt, settings.RepeatMinutes, plugInAt);
            });
            rows.Add(row); Find<StackPanel>(panel).Children.Add(row.View);
        }

        // The white pill slides under the chosen pace
        void MovePill(bool glide)
        {
            int chosen = Array.FindIndex(pace, p => p.IsChecked == true); double third = Find<Grid>("Paces").ActualWidth / 3; pill.Opacity = chosen < 0 ? 0 : 1;
            if (chosen < 0 || third < 9) return;
            pill.Width = third - 8; var move = (TranslateTransform)pill.RenderTransform;
            var time = TimeSpan.FromSeconds(glide && SystemParameters.ClientAreaAnimation ? 0.26 : 0);
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(third * chosen, time) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        // --- What is going on ---

        void Refresh()
        {
            var battery = Battery.Read(); bool on = Settings.On;
            filling = true; power.IsChecked = on; filling = false;
            headline.Text = on ? "On watch" : "Off duty";
            if (battery != null) portrait.Level = battery.Percent;
            portrait.Mood = !on ? "meh" : battery != null && !battery.Plugged && battery.Percent <= settings.PlugInAt[0] ? "worried" : "beam";

            // Some laptops stop charging early, so the first unplug level would never come
            bool held = battery != null && battery.Plugged && !battery.Charging && battery.Percent >= 50 && battery.Percent < settings.UnplugAt[0];
            Find<StackPanel>("Limit").Visibility = held ? Visibility.Visible : Visibility.Collapsed;
            if (held)
            {
                cap = battery.Percent / 5 * 5; Find<TextBlock>("LimitNote").Text = "Your laptop stops at " + battery.Percent + "%, so he would never come up.";
                Find<Button>("UseLimit").Content = "Use " + (cap - 5) + "% and " + cap + "%";
            }
            if (clock.Elapsed.TotalSeconds < noteUntil) return;
            detail.Text = battery == null ? "No battery found" : battery.Percent + "%, " + (battery.Plugged ? "plugged in" : "on battery");
        }
    }
}
