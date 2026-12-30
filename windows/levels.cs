// One level in the settings: a slider that glides, a box to type the number in, and a button to remove it
using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Zapkin
{
    class LevelRow
    {
        const double Knob = 32;
        public readonly Grid View = new Grid { Height = 56 };
        readonly Slider slider; readonly TextBox box; readonly Button remove; readonly Func<LevelRow, int, int> allowed, free; readonly Action<LevelRow> changed;
        readonly bool still = !SystemParameters.ClientAreaAnimation; readonly Stopwatch clock = Stopwatch.StartNew();
        int level; public int Level { get { return level; } } double goal, grip, last; bool dragging, gliding, mine;

        // allowed gives the nearest number between the levels beside it, for sliding. free gives the nearest one that is not taken, for typing.
        public LevelRow(Window window, string about, int start, int lowest, int highest, Func<LevelRow, int, int> allowed, Func<LevelRow, int, int> free, Action<LevelRow> changed, Action<LevelRow> removed)
        {
            this.allowed = allowed; this.free = free; this.changed = changed; level = start; goal = start;
            slider = new Slider { Style = (Style)window.FindResource("LevelSlider"), Minimum = lowest, Maximum = highest, SmallChange = 1, LargeChange = 5, Value = start };
            box = new TextBox { Style = (Style)window.FindResource("Number"), Text = start.ToString() };
            AutomationProperties.SetName(slider, about + ", percent"); AutomationProperties.SetName(box, about + ", type a percentage");
            remove = new Button { Style = (Style)window.FindResource("Quiet"), Width = 40, Margin = new Thickness(4, 0, -14, 0), ToolTip = "Remove", Content = new System.Windows.Shapes.Path { Style = (Style)window.FindResource("Sign"), Data = Geometry.Parse("M1,1 L11,11 M11,1 L1,11") } };
            AutomationProperties.SetName(remove, "Remove " + about.ToLowerInvariant()); remove.Click += (s, a) => removed(this);
            View.ColumnDefinitions.Add(new ColumnDefinition()); View.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); View.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            slider.Margin = new Thickness(0, 0, 20, 0);
            Grid.SetColumn(box, 1); View.Children.Add(slider); View.Children.Add(box); Grid.SetColumn(remove, 2); View.Children.Add(remove); View.Unloaded += (s, a) => Rest();

            slider.PreviewMouseLeftButtonDown += (s, a) =>
            {
                double off = a.GetPosition(slider).X - Knob / 2 - Room * (slider.Value - slider.Minimum) / (slider.Maximum - slider.Minimum);
                grip = Math.Abs(off) <= Knob / 2 + 4 ? off : 0; // hold him where he was grabbed; anywhere else on the line he comes to the mouse
                slider.Focus(); dragging = slider.CaptureMouse(); a.Handled = true; Follow(a);
            };
            slider.PreviewMouseMove += (s, a) => { if (dragging) { Follow(a); a.Handled = true; } };
            slider.PreviewMouseLeftButtonUp += (s, a) => { if (dragging) { slider.ReleaseMouseCapture(); a.Handled = true; } };
            slider.LostMouseCapture += (s, a) => { if (!dragging) return; dragging = false; Go(level); };
            slider.PreviewKeyDown += (s, a) =>
            {
                int to = a.Key == Key.Left || a.Key == Key.Down ? level - 1 : a.Key == Key.Right || a.Key == Key.Up ? level + 1 : a.Key == Key.PageDown ? level - 5 : a.Key == Key.PageUp ? level + 5
                    : a.Key == Key.Home ? lowest : a.Key == Key.End ? highest : -1000;
                if (to == -1000) return; a.Handled = true; Set(to);
            };
            slider.ValueChanged += (s, a) => { if (!mine) Set((int)Math.Round(a.NewValue)); }; // moved by a screen reader

            box.PreviewMouseLeftButtonDown += (s, a) => { if (!box.IsKeyboardFocused) { box.Focus(); a.Handled = true; } };
            box.GotKeyboardFocus += (s, a) => box.SelectAll();
            box.LostKeyboardFocus += (s, a) => Take();
            box.PreviewTextInput += (s, a) => a.Handled = !a.Text.All(c => c >= '0' && c <= '9');
            DataObject.AddPastingHandler(box, (s, a) => { var text = a.DataObject.GetData(typeof(string)) as string; if (text == null || !text.All(c => c >= '0' && c <= '9')) a.CancelCommand(); });
            box.PreviewKeyDown += (s, a) =>
            {
                if (a.Key == Key.Space) a.Handled = true;
                if (a.Key == Key.Enter) { Take(); box.Focus(); box.SelectAll(); a.Handled = true; } // typing can move the row, and that takes the focus away
                if (a.Key == Key.Escape && box.Text != level.ToString()) { box.Text = level.ToString(); box.SelectAll(); a.Handled = true; }
                if (a.Key == Key.Up || a.Key == Key.Down) { Take(); Set(level + (a.Key == Key.Up ? 1 : -1)); box.SelectAll(); a.Handled = true; }
            };
        }

        double Room { get { return Math.Max(1, slider.ActualWidth - Knob); } }

        // The last level that is left cannot be removed
        public bool Removable { set { remove.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }
        public void Type() { View.BringIntoView(); box.Focus(); }
        public void Focus() { View.BringIntoView(); slider.Focus(); }
        // Takes over what was typed
        public void Take()
        {
            int typed; if (int.TryParse(box.Text, out typed) && typed != level)
            {
                typed = free(this, Math.Max((int)slider.Minimum, Math.Min((int)slider.Maximum, typed)));
                if (typed != level) { level = typed; box.Text = typed.ToString(); Go(typed); changed(this); }
            }
            box.Text = level.ToString();
        }
        void Set(int to)
        {
            to = allowed(this, Math.Max((int)slider.Minimum, Math.Min((int)slider.Maximum, to)));
            if (to != level) { level = to; box.Text = to.ToString(); changed(this); }
            Go(to);
        }

        void Follow(MouseEventArgs a)
        {
            double to = slider.Minimum + (a.GetPosition(slider).X - grip - Knob / 2) / Room * (slider.Maximum - slider.Minimum);
            to = Math.Max(slider.Minimum, Math.Min(slider.Maximum, to)); int whole = (int)Math.Round(to), fits = allowed(this, whole);
            if (fits != level) { level = fits; box.Text = fits.ToString(); changed(this); }
            Go(fits == whole ? to : fits); // between two numbers while dragging, so nothing jumps
        }

        // --- Movement ---

        void Go(double to)
        {
            goal = to; if (still) { Put(to); return; }
            if (gliding || Math.Abs(slider.Value - to) < 0.001) return;
            gliding = true; last = clock.Elapsed.TotalSeconds; CompositionTarget.Rendering += Glide;
        }
        void Glide(object sender, EventArgs e)
        {
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.05, now - last); last = now;
            double gap = goal - slider.Value; if (Math.Abs(gap) < 0.02) { Put(goal); if (!dragging) Rest(); return; }
            Put(slider.Value + gap * (1 - Math.Exp(-dt / (dragging ? 0.022 : 0.06))));
        }
        void Rest() { if (gliding) CompositionTarget.Rendering -= Glide; gliding = false; }
        void Put(double value) { mine = true; slider.Value = value; mine = false; }
    }
}
