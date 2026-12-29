// Zapkin, his speech bubble and the glow, drawn straight onto the desktop.
// This is the Windows version of design/zapkin.html.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Zapkin
{
    // Pixels that can be drawn on. Colors are already multiplied by their transparency, the way Windows wants them.
    class Canvas : IDisposable
    {
        public readonly int Width, Height; public readonly int[] Pixels; public readonly Graphics Draw;
        readonly GCHandle pin; readonly Bitmap bitmap;

        public Canvas(int w, int h)
        {
            Width = w; Height = h; Pixels = new int[w * h]; pin = GCHandle.Alloc(Pixels, GCHandleType.Pinned);
            bitmap = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, pin.AddrOfPinnedObject());
            Draw = Graphics.FromImage(bitmap); Draw.SmoothingMode = SmoothingMode.AntiAlias; Draw.PixelOffsetMode = PixelOffsetMode.HighQuality; Draw.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }
        public void Clear() { Draw.Flush(FlushIntention.Sync); Array.Clear(Pixels, 0, Pixels.Length); }
        public void Dispose() { Draw.Dispose(); bitmap.Dispose(); pin.Free(); }

        // Lays another canvas over this one. part says how much of each pixel to use, from 0 to 1.
        public void Add(Canvas over, int left, int top, Func<int, int, double> part)
        {
            Draw.Flush(FlushIntention.Sync); over.Draw.Flush(FlushIntention.Sync);
            for (int y = Math.Max(0, -top); y < Math.Min(over.Height, Height - top); y++) for (int x = Math.Max(0, -left); x < Math.Min(over.Width, Width - left); x++)
                {
                    uint c = (uint)over.Pixels[y * over.Width + x]; if (c == 0) continue;
                    double a = part(x, y); if (a <= 0) continue;
                    int at = (y + top) * Width + x + left; uint old = (uint)Pixels[at], result = 0; double rest = 1 - (c >> 24) / 255.0 * a;
                    for (int s = 0; s < 32; s += 8) result |= (uint)Math.Min(255, Math.Round((c >> s & 255) * a + (old >> s & 255) * rest)) << s;
                    Pixels[at] = (int)result;
                }
        }
    }

    // How he holds himself at one moment. Look goes from -1 to 1, Open says how far his eyes are open.
    struct Pose { public double Y, Open, Squeeze, Lean, Slosh, Shift; public double? Look; public static Pose Rest { get { return new Pose { Open = 1, Squeeze = 1 }; } } }

    // One flat battery shape and two eyes. Sizes are in his own units: x is centered on 0, y = 0 is the ground and negative is up.
    static class Figure
    {
        public const double Tall = 31, Eyes = -16.2;
        const float W = 23, H = 28, Collar = 5, Round = 5, Gap = 4.7f;
        public static readonly Color Empty = Color.FromArgb(0x7A, 0x4F, 0xC0), Full = Color.FromArgb(0xFF, 0xB4, 0x31), Cap = Color.FromArgb(0xA8, 0x8B, 0xE0), Pale = Color.FromArgb(0xFF, 0xF6, 0xE6), Ink = Color.FromArgb(0x24, 0x12, 0x2E);

        public static double Clamp(double v, double a, double b) { return Math.Min(b, Math.Max(a, v)); }
        public static double Mix(double a, double b, double t) { return a + (b - a) * t; }
        public static double Span(double t, double a, double b) { return Clamp((t - a) / (b - a), 0, 1); }

        public static GraphicsPath Box(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath(); float d = 2 * r;
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        // Fills a shape with one color above the charge line and another below it
        static void Split(Graphics g, GraphicsPath path, double line, double slosh, Color above, Color below)
        {
            path.Flatten(null, 0.02f); var points = path.PathPoints; var types = path.PathTypes; double nx = -Math.Sin(slosh), ny = Math.Cos(slosh);
            using (var low = new GraphicsPath(FillMode.Winding)) using (var high = new GraphicsPath(FillMode.Winding)) using (var lower = new SolidBrush(below)) using (var upper = new SolidBrush(above))
            {
                for (int i = 0, end; i < points.Length; i = end)
                {
                    for (end = i + 1; end < points.Length && (types[end] & 7) != 0; ) end++;
                    Side(low, points, i, end, p => p.X * nx + (p.Y - line) * ny + 0.7); // reaches a little under the upper part, so no gap shows
                    Side(high, points, i, end, p => -p.X * nx - (p.Y - line) * ny);
                }
                g.FillPath(lower, low); g.FillPath(upper, high);
            }
        }
        // The part of a shape where inside is above 0
        static void Side(GraphicsPath to, PointF[] points, int from, int end, Func<PointF, double> inside)
        {
            var kept = new List<PointF>();
            for (int i = from; i < end; i++)
            {
                PointF a = points[i], b = points[i + 1 < end ? i + 1 : from]; double da = inside(a), db = inside(b);
                if (da >= 0) kept.Add(a);
                if (da >= 0 != db >= 0) { float f = (float)(da / (da - db)); kept.Add(new PointF(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f)); }
            }
            if (kept.Count > 2) to.AddPolygon(kept.ToArray());
        }

        // The canvas is already scaled to his units, with 0,0 where he stands
        public static void Draw(Graphics g, int level, string mood, double lookX, double lookY, Pose p)
        {
            var before = g.Save();
            g.TranslateTransform((float)p.Shift, 0); g.RotateTransform((float)(p.Lean * 180 / Math.PI)); g.ScaleTransform((float)(1 / Math.Sqrt(p.Squeeze)), (float)p.Squeeze);
            using (var cap = new SolidBrush(Cap)) foreach (float x in new[] { -8.8f, 2.2f }) using (var box = Box(x, -(float)Tall, 6.6f, 7, 1.2f)) g.FillPath(cap, box);
            // Body and eyes share one line between empty and full, so his eyes stay easy to see at any level. Full ends at the collar.
            double line = -(H - Collar) * Clamp(level / 100.0, 0.07, 1), slosh = level >= 95 ? 0 : p.Slosh;
            Action<GraphicsPath, Color, Color> fill = (path, above, below) => Split(g, path, line, slosh, above, below);
            using (var box = Box(-W / 2, -H, W, H, Round)) fill(box, Empty, Full);
            // The eyes slide over him toward what he looks at
            for (int side = -1; side < 2; side += 2) Eye(g, path => fill(path, Pale, Ink), mood, side, (float)(lookX * 3.2) + side * Gap, (float)(Eyes + lookY * 1.3), (float)p.Open);
            g.Restore(before);
        }

        static void Eye(Graphics g, Action<GraphicsPath> fill, string mood, int side, float x, float y, float open)
        {
            using (var path = new GraphicsPath()) using (var place = new Matrix())
            {
                place.Translate(x, y);
                if (mood == "dead" || mood == "happy" || mood == "bliss")
                {
                    if (mood == "dead") { path.AddLine(-1.9f, -1.9f, 1.9f, 1.9f); path.StartFigure(); path.AddLine(1.9f, -1.9f, -1.9f, 1.9f); }
                    else path.AddBezier(-2.5f, 1.1f, -0.833f, -1.7f, 0.833f, -1.7f, 2.5f, 1.1f);
                    path.Transform(place);
                    using (var pen = new Pen(Pale, mood == "dead" ? 1.9f : 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) path.Widen(pen, null, 0.02f);
                    fill(path); return;
                }
                if (mood == "panic")
                {
                    using (var white = new SolidBrush(Pale)) g.FillEllipse(white, x - 3.5f, y - 3.5f, 7, 7);
                    using (var ink = new SolidBrush(Ink)) g.FillEllipse(ink, x - 1.15f, y - 1.15f, 2.3f, 2.3f);
                    return;
                }
                if (mood == "worried")
                {
                    float s = Math.Max(0.2f, open); place.Rotate((float)(-side * 0.38 * 180 / Math.PI)); place.Scale(1, s);
                    using (var box = Box(-1.75f, -3.1f, 3.5f, 6.2f, 1.75f)) { box.Transform(place); fill(box); }
                    return;
                }
                // Half width, top at the inner and outer side, bottom. Unimpressed and annoyed eyes are cut off flat.
                bool flat = mood == "meh" || mood == "cross";
                float[] e = mood == "meh" ? new[] { 2.1f, -0.9f, -0.9f, 3.2f } : mood == "cross" ? new[] { 2.2f, 0.2f, -2.4f, 3.1f } : mood == "beam" ? new[] { 2, -3.8f, -3.8f, 3.4f } : new[] { 1.9f, -3.6f, -3.6f, 3.6f };
                float w = e[0], l = side < 0 ? e[2] : e[1], r = side < 0 ? e[1] : e[2], b = e[3], mid = (Math.Min(l, r) + b) / 2, tall = Math.Max(0.16f, open);
                if (flat) path.AddLine(-w, l, w, r); else path.AddBezier(-w, l + w, -w, l - w * 0.33f, w, r - w * 0.33f, w, r + w);
                path.AddBezier(w, b - w, w, b + w * 0.33f, -w, b + w * 0.33f, -w, b - w); path.CloseFigure();
                place.Translate(0, mid * (1 - tall)); place.Scale(1, tall); path.Transform(place); fill(path);
            }
        }

        // What he does while he waits, by mood
        public static Pose Idle(double t, string mood, bool still)
        {
            Pose p = Pose.Rest; if (still) return p;
            Func<double, double> s = speed => Math.Sin(t * speed); double at = t % 3.4, blink = at < 0.16 ? Math.Abs(at / 0.08 - 1) : 1;
            p.Slosh = 0.05 * s(1.9);
            if (mood == "panic") { p.Slosh = 0.12 * s(9); p.Shift = 0.45 * s(46); p.Squeeze = 1 + 0.012 * s(11); }
            else if (mood == "worried") { p.Open = blink; p.Lean = 0.03 * s(2.2); p.Squeeze = 0.985 + 0.012 * s(4.4); }
            else if (mood == "happy" || mood == "bliss") { p.Lean = 0.045 * s(2); p.Squeeze = 1 + 0.012 * s(4); }
            else if (mood == "cross") p.Squeeze = 0.97 + 0.012 * s(2.4);
            else { p.Open = blink; p.Squeeze = 1 + 0.014 * s(2.4); }
            return p;
        }
    }

    // One visit: come up, talk, leave. A click ends it with a sword.
    public class Show
    {
        const double Stay = 5, Thanks = 1.6, Death = 2.2, Exit = 0.6, Slope = 0.6, Middle = -8.5;
        public string Phase = "hidden", Mood;
        public double AimX, AimY; // where the mouse is, from -1 to 1
        public Action<string> On = name => { };
        public bool Calm;
        int level; double e, time, up, fromY, lookX, lookY; bool said, cut, gone;

        static double Mix(double a, double b, double t) { return Figure.Mix(a, b, t); }
        static double Span(double t, double a, double b) { return Figure.Span(t, a, b); }
        static double Out(double t) { return 1 - Math.Pow(1 - t, 3); }
        static double InOut(double t) { return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(2 - 2 * t, 3) / 2; }
        static double Settle(double t) { return 1 + 2.4 * Math.Pow(t - 1, 3) + 1.4 * Math.Pow(t - 1, 2); } // goes a little too far, then comes back

        public bool Here { get { return Phase == "enter" || Phase == "hold"; } }
        void Go(string phase) { Phase = phase; e = 0; }

        public void Play(int level, string mood)
        {
            this.level = level; Mood = mood; said = cut = gone = false; lookX = lookY = up = 0;
            Go("enter"); Step(0.0001);
        }
        public void Acknowledge() { if (!Here) return; Mood = "happy"; Go("ack"); On("ack"); }
        public void Slash() { if (!Here) return; fromY = Now().Y; Go("slain"); On("slain"); }

        Pose Now()
        {
            if (Phase == "slain") { Pose dead = Pose.Rest; dead.Y = Calm ? 0 : Mix(fromY, 0, Out(Span(e, 0.12, 0.42))); return dead; } // if caught on the way in, he still ends up in place
            Pose p = Figure.Idle(time, Mood, Calm); if (Calm) return p;
            if (Phase == "enter")
            {
                double peek = -Figure.Eyes - 4.6; // sunk until only his eyes show
                p.Y = e < 1 ? Mix(Figure.Tall + 2, peek, Out(Span(e, 0, 0.3))) : peek * (1 - Settle(Span(e, 1, 1.35)));
                p.Look = e < 0.3 || e >= 0.95 ? 0 : e < 0.62 ? -1 : 1; p.Lean = 0;
            }
            if (Phase == "ack" && e < 1) { double s = Math.Abs(Math.Sin(e * 6.283)), fade = 1 - e; p.Y = -4.5 * s * fade; p.Squeeze = 1 + 0.1 * (s - 0.5) * fade; }
            if (Phase == "exit") { p.Open = 1 - Span(e, 0, 0.12); p.Lean = 0; p.Y = (Figure.Tall + 2) * InOut(Span(e, 0.08, 0.55)); }
            return p;
        }

        public void Step(double dt)
        {
            if (Phase == "hidden") return;
            e += dt; time += dt; up += dt;
            if (Phase == "enter" && !said && e >= 1.3) { said = true; On("say"); }
            if (Phase == "enter" && e >= 1.5) Go("hold");
            if ((Phase == "hold" && up >= Stay) || (Phase == "ack" && e >= Thanks)) { Go("exit"); On("hush"); }
            if (Phase == "slain" && !cut && e >= 0.2) { cut = true; On("cut"); }
            if (Phase == "slain" && e >= Death) { gone = true; Go("exit"); e = Exit; On("hush"); }
            if (Phase == "exit" && e >= Exit) { Go("hidden"); On("done"); return; }
            double? look = Now().Look; double near = 1 - Math.Exp(-dt * 11);
            lookX = Mix(lookX, look ?? AimX, near); lookY = Mix(lookY, look == null ? AimY : 0, near);
        }

        // x and ground are where he stands, unit is the size of one of his units, all in screen pixels
        internal void Paint(Canvas to, double x, double ground, double unit)
        {
            if (Phase == "hidden" || gone) return;
            Pose p = Now(); if (Phase == "slain") { Slain(to, x, ground + p.Y * unit, unit); return; }
            Place(to.Draw, x, ground + p.Y * unit, unit); Figure.Draw(to.Draw, level, Mood, lookX, lookY, p); to.Draw.ResetTransform();
        }
        static void Place(Graphics g, double x, double y, double unit) { g.ResetTransform(); g.TranslateTransform((float)x, (float)y); g.ScaleTransform((float)unit, (float)unit); }

        // One stroke, a beat where nothing seems to have happened, then the top half slides off and both halves fade
        void Slain(Canvas to, double x, double y, double unit)
        {
            bool early = e < 0.12; string mood = early ? Mood : "dead"; double lx = early ? lookX : 0, ly = early ? lookY : 0;
            double slide = Calm ? 0 : 9 * Math.Pow(Span(e, 0.45, 1.15), 2), left = 1 - InOut(Span(e, 1.05, 1.6));
            if (left >= 1 && slide <= 0) { Place(to.Draw, x, y, unit); Figure.Draw(to.Draw, level, mood, lx, ly, Pose.Rest); to.Draw.ResetTransform(); }
            else if (left > 0)
                using (var half = new Canvas((int)(60 * unit), (int)(50 * unit))) // each half fades as one piece
                {
                    int x0 = (int)Math.Round(x - 34 * unit), y0 = (int)Math.Round(y - 40 * unit); double steep = Math.Sqrt(1 + Slope * Slope);
                    for (int side = 1; side > -2; side -= 2)
                    {
                        double hx = x - x0 - (side < 0 ? slide * unit : 0), hy = y - y0 + (side < 0 ? slide * Slope * unit : 0);
                        half.Clear(); Place(half.Draw, hx, hy, unit); Figure.Draw(half.Draw, level, mood, lx, ly, Pose.Rest);
                        to.Add(half, x0, y0, (px, py) => left * (Calm ? side > 0 ? 1 : 0 : Figure.Clamp(side * (py + 0.5 - hy - Middle * unit + Slope * (px + 0.5 - hx)) / steep + 0.5, 0, 1)));
                    }
                }
            // The blade: a thin crescent that is gone almost before you see it
            double head = Span(e, 0, 0.1), tail = Span(e, 0.07, 0.24); if (Calm || tail >= 1 || head <= tail) return;
            Place(to.Draw, x, y, unit);
            foreach (double wide in new[] { 2.1, 1.3 })
            {
                var edge = new PointF[50];
                for (int i = 0; i < 50; i++)
                {
                    double n = (i < 25 ? i : 49 - i) / 24.0, u = Mix(tail, head, n), bx = 32 - 64 * u;
                    edge[i] = new PointF((float)bx, (float)(Middle - Slope * bx - 5 * Math.Sin(Math.PI * u) + 2 + (i < 25 ? -wide : wide) * Math.Sin(Math.PI * n)));
                }
                using (var color = new SolidBrush(wide > 2 ? Figure.Cap : Color.White)) to.Draw.FillPolygon(color, edge);
            }
            to.Draw.ResetTransform();
        }
    }

    // The speech bubble, dark or light like the rest of Windows. k is the size of one design pixel (96 per inch) in screen pixels.
    class Bubble : IDisposable
    {
        const double Line = 18, MaxText = 192, Side = 12, Top = 8, Bottom = 9;
        public readonly int Width, Height;
        readonly List<string> lines; readonly Font font; readonly double k; Canvas drawn; int drawnTail = int.MinValue;
        static readonly StringFormat Plain = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip };

        static List<string> Wrap(string text, double max, Func<string, double> measure)
        {
            var rows = new List<string>(); string row = "";
            foreach (string word in text.Split(' '))
            {
                string longer = row == "" ? word : row + " " + word;
                if (row != "" && measure(longer) > max) { rows.Add(row); row = word; } else row = longer;
            }
            rows.Add(row); return rows;
        }

        public Bubble(string text, double k)
        {
            this.k = k; font = new Font("Segoe UI Semibold", (float)(13 * k), GraphicsUnit.Pixel);
            using (var pad = new Canvas(1, 1))
            {
                Func<string, double> measure = s => pad.Draw.MeasureString(s, font, 10000, Plain).Width / k;
                // Lines of about the same length: the narrowest width that does not add a line
                double max = MaxText; int count = Wrap(text, max, measure).Count;
                while (max > 40 && Wrap(text, max - 2, measure).Count == count) max -= 2;
                lines = Wrap(text, max, measure);
                double widest = 0; foreach (string s in lines) widest = Math.Max(widest, measure(s));
                Width = (int)Math.Ceiling((widest + 2 * Side) * k); Height = (int)Math.Round((Top + Bottom + Line * lines.Count) * k);
            }
        }
        public void Dispose() { font.Dispose(); if (drawn != null) drawn.Dispose(); }

        public static bool Light
        {
            get { try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return key == null || !(key.GetValue("AppsUseLightTheme") is int) || (int)key.GetValue("AppsUseLightTheme") != 0; } catch (Exception) { return true; } }
        }

        // left and bottom place the bubble, tail is where the pointer goes, all in screen pixels
        public void Paint(Canvas to, int left, int bottom, int tail, double alpha)
        {
            int edge = (int)Math.Ceiling(8 * k);
            if (drawn == null || tail - left != drawnTail) { if (drawn != null) drawn.Dispose(); drawnTail = tail - left; drawn = new Canvas(Width + 2 * edge, Height + 2 * edge); Fill(edge, edge + tail - left); }
            to.Add(drawn, left - edge, bottom - Height - edge, (x, y) => alpha);
        }
        void Fill(int edge, float tail)
        {
            bool light = Light; var g = drawn.Draw; float d = (float)(24 * k), x = edge, y = edge, w = Width, h = Height, t = (float)(6 * k);
            tail = Math.Max(x + d / 2 + t, Math.Min(x + w - d / 2 - t, tail));
            using (var shape = new GraphicsPath())
            {
                shape.AddArc(x, y, d, d, 180, 90); shape.AddArc(x + w - d, y, d, d, 270, 90); shape.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                shape.AddLine(tail + t, y + h, tail, y + h + t); shape.AddLine(tail, y + h + t, tail - t, y + h); shape.AddArc(x, y + h - d, d, d, 90, 90); shape.CloseFigure();
                using (var rim = new Pen(Color.FromArgb(light ? 0x2E : 0x30, light ? Color.Black : Color.White), (float)(2 * k)) { LineJoin = LineJoin.Round }) g.DrawPath(rim, shape);
                g.CompositingMode = CompositingMode.SourceOver;
                using (var paper = new SolidBrush(light ? Color.White : Color.FromArgb(0x1F, 0x1F, 0x22))) g.FillPath(paper, shape);
            }
            float high = font.GetHeight(g);
            using (var ink = new SolidBrush(light ? Color.FromArgb(0x18, 0x18, 0x1B) : Color.White))
                for (int n = 0; n < lines.Count; n++) g.DrawString(lines[n], font, ink, (float)Math.Round(x + Side * k), (float)Math.Round(y + (Top + n * Line + Line / 2) * k - high / 2), Plain);
        }
    }

    // The menu of the icon by the clock, in the manager's colors
    public class Menu : ToolStripProfessionalRenderer
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int attribute, ref int value, int size);
        static readonly Color Back = Color.FromArgb(0x0C, 0x0C, 0x0C), Hover = Color.FromArgb(0x2B, 0x2B, 0x2B), Text = Color.White;

        public static ContextMenuStrip Create()
        {
            var menu = new ContextMenuStrip { Renderer = new Menu(), ShowImageMargin = false, BackColor = Back, ForeColor = Text, Font = new Font("Segoe UI", 11) };
            menu.HandleCreated += (s, a) => { int round = 3; try { DwmSetWindowAttribute(menu.Handle, 33, ref round, 4); } catch (Exception) { } }; // Windows 11
            return menu;
        }
        public static ToolStripItem Add(ContextMenuStrip menu, string text)
        {
            float scale; using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96; Func<int, int> px = n => (int)(n * scale);
            var item = new ToolStripMenuItem(text) { AutoSize = false, Size = new Size(px(168), px(44)), Margin = new Padding(0) };
            menu.MinimumSize = new Size(px(172), 0); menu.Items.Add(item); return item;
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Back); }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { e.Graphics.Clear(e.Item.Selected ? Hover : Back); }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var all = new Rectangle(e.Item.Height * 2 / 5, 0, e.Item.Width, e.Item.Height);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, all, Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
    }

    // Zapkin for the windows and the icon
    public static class Picture
    {
        // His feet are in the middle, foot pixels above the bottom edge
        public static int[] Character(int width, int height, double unit, double foot, double time, int level, string mood, bool still, double lookX, double lookY)
        {
            using (var to = new Canvas(width, height))
            {
                to.Draw.TranslateTransform(width / 2f, (float)(height - foot)); to.Draw.ScaleTransform((float)unit, (float)unit);
                Figure.Draw(to.Draw, level, mood, lookX, lookY, Figure.Idle(time, mood, still)); to.Draw.Flush(FlushIntention.Sync);
                return to.Pixels;
            }
        }
    }

    // A thin ribbon of light around the charging corner, bottom left. Purple up the side, orange along the bottom, two slow breaths.
    class Glow
    {
        const double Length = 5, Share = 0.26;
        public readonly int Size; public readonly int[] Pixels;
        readonly double scale, reach; readonly bool calm;
        readonly double[] rim; readonly float[] grain = new float[64 * 64];
        static readonly double[] Soft = new double[2048], Fall = new double[2048]; // exp(-u^1.3) and exp(-u) for u from 0 to 8
        double e, t = 5, fade = 1; bool ending;

        static Glow() { for (int i = 0; i < 2048; i++) { double u = i / 256.0; Soft[i] = Math.Exp(-Math.Pow(u, 1.3)); Fall[i] = Math.Exp(-u); } }

        public Glow(int screenW, int screenH, double scale, bool calm)
        {
            this.scale = scale; this.calm = calm;
            reach = Math.Round((screenW + screenH) / scale / 2 * Share); Size = (int)Math.Round(reach * scale); Pixels = new int[Size * Size];
            rim = new double[Size]; for (int i = 0; i < Size; i++) rim[i] = 1 - Math.Exp(-(i + 0.5) / scale / 1.6);
            var random = new Random(9); for (int i = 0; i < grain.Length; i++) grain[i] = (float)((random.NextDouble() - 0.5) / 128);
        }

        public bool On { get { return e < Length; } }
        public void Stop() { ending = true; }
        public void Step(double dt) { e += dt; if (!calm) t += dt; if (ending && (fade -= dt / 0.9) <= 0) e = Length; }

        static double Hash(double x, double y) { double n = Math.Sin(x * 12.9898 + y * 78.233) * 43758.5453; return n - Math.Floor(n); }
        static double Mix(double a, double b, double f) { return a + (b - a) * f; }
        static double Noise(double x, double y)
        {
            double ix = Math.Floor(x), iy = Math.Floor(y), fx = Ease(x - ix), fy = Ease(y - iy);
            return Mix(Mix(Hash(ix, iy), Hash(ix + 1, iy), fx), Mix(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx), fy);
        }
        static double Ease(double x) { x = Math.Min(1, Math.Max(0, x)); return x * x * x * (x * (x * 6 - 15) + 10); }
        static double Look(double[] table, double u) { return u >= 7.99 ? 0 : table[(int)(u * 256)]; }

        public void Draw()
        {
            Array.Clear(Pixels, 0, Pixels.Length); if (!On) return;
            double breath = (1 - Math.Cos(4 * Math.PI * e / Length)) / 2, swell = calm ? 0.8 : breath;
            double power = fade * (calm ? (1 - Math.Cos(2 * Math.PI * e / Length)) / 2 : Ease(e / 1.25) * Ease((Length - e) / 1.25) * (0.5 + 0.5 * breath));
            double limit = reach * Mix(0.6, 1, swell); limit *= limit;
            // Color and drift only depend on how far along the ribbon a pixel is
            int span = 2 * Size - 1; var flow = new double[span]; var hue = new double[span, 3];
            double[] purple = { 0.50, 0.27, 0.92 }, orange = { 1.00, 0.62, 0.14 };
            for (int i = 0; i < span; i++)
            {
                double side = (i - Size + 1) / scale / reach; flow[i] = Noise(side * 1.8 + t * 0.22, t * 0.18);
                double m = (0.5 + 0.5 * Math.Cos(6.2832 * (side * 0.3 + 0.2 + t * 0.06 + 0.12 * flow[i])) - 0.15) / 0.7; m = Math.Min(1, Math.Max(0, m)); m = m * m * (3 - 2 * m);
                for (int c = 0; c < 3; c++) hue[i, c] = Math.Sqrt(Mix(purple[c] * purple[c], orange[c] * orange[c], m));
            }
            for (int row = 0; row < Size; row++)
            {
                double y = (Size - row - 0.5) / scale;
                for (int col = 0; col < Size; col++)
                {
                    double x = (col + 0.5) / scale, far = (x * x + y * y) / limit; if (far >= 1) break;
                    int at = col - (Size - 1 - row) + Size - 1;
                    double ends = (1 - far) * (1 - far), wide = Mix(0.65, 1, swell) * (0.75 + 0.5 * flow[at]) * (0.5 + 0.5 * ends), a = 1 / (10 * wide), b = 1 / (32 * wide), r = 1 / (58 * wide);
                    double bend = Look(Fall, (x * x + y * y) * r * r);
                    double light = 1 - rim[col] * rim[Size - 1 - row], body = 1 - (1 - Look(Soft, x * a)) * (1 - Look(Soft, y * a)) * (1 - 0.5 * bend), bloom = 1 - (1 - Look(Soft, x * b)) * (1 - Look(Soft, y * b)) * (1 - 0.75 * bend);
                    double alpha = (1 - (1 - 0.85 * light) * (1 - 0.7 * body) * (1 - 0.46 * bloom)) * ends * power;
                    if (alpha < 0.004) continue;
                    alpha = Math.Min(1, Math.Max(0, alpha + grain[(row & 63) * 64 + (col & 63)]));
                    double white = 0.42 * light + 0.06 * body, f = 255 * alpha;
                    Pixels[row * Size + col] = (int)(f + 0.5) << 24 | (int)(Mix(hue[at, 0], 1, white) * f + 0.5) << 16 | (int)(Mix(hue[at, 1], 1, white) * f + 0.5) << 8 | (int)(Mix(hue[at, 2], 1, white) * f + 0.5);
                }
            }
        }
    }

    // A window with no frame that shows exactly the pixels it is given. It never takes the keyboard.
    class Layer : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, Xppm, Yppm, Used, Important; }
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr w, IntPtr screen, ref Pt pos, ref Pt size, IntPtr dc, ref Pt source, int key, ref int blend, int flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr w);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr w, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header h, int usage, out IntPtr bits, IntPtr section, int offset);

        readonly bool clickThrough; readonly int w, h; Pt place; IntPtr dc, bitmap, before, bits;

        public Layer(int x, int y, int w, int h, bool clickThrough, string name)
        {
            this.clickThrough = clickThrough; this.w = w; this.h = h; place = new Pt { X = x, Y = y };
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            Location = new Point(x, y); Text = name; AccessibleName = name; if (!clickThrough) Cursor = Cursors.Hand;
            var head = new Header { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
            dc = CreateCompatibleDC(IntPtr.Zero); bitmap = CreateDIBSection(dc, ref head, 0, out bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) { DeleteDC(dc); throw new InvalidOperationException("Could not create the drawing surface."); }
            before = SelectObject(dc, bitmap);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x8 | 0x80 | 0x8000000 | (clickThrough ? 0x20 : 0); return p; } // layered, topmost, tool window, never active, click-through
        }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); } // a click does not activate it
        public void Raise() { SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40); } // on top and shown, without taking focus
        public void Present(int[] pixels)
        {
            Marshal.Copy(pixels, 0, bits, pixels.Length);
            var size = new Pt { X = w, Y = h }; var from = new Pt(); int blend = 0x01FF0000; IntPtr screen = GetDC(IntPtr.Zero);
            UpdateLayeredWindow(Handle, screen, ref place, ref size, dc, ref from, 0, ref blend, 2);
            ReleaseDC(IntPtr.Zero, screen);
        }
        protected override void Dispose(bool disposing)
        {
            if (dc != IntPtr.Zero) { SelectObject(dc, before); DeleteObject(bitmap); DeleteDC(dc); dc = IntPtr.Zero; }
            base.Dispose(disposing);
        }
    }

    public static class Visit
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect Screen, Work; public int Flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MonitorInfo info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out int x, out int y);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int size, out bool value, int flags);

        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);

        // The middle of the battery picture on the taskbar, or a good guess
        static int FindBatteryIcon(int right, double scale)
        {
            try
            {
                var bar = AutomationElement.RootElement.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ClassNameProperty, "Shell_TrayWnd"));
                double found = -1; bool named = false;
                foreach (AutomationElement item in bar.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon")))
                {
                    var info = item.Current; if (info.BoundingRectangle.IsEmpty || !info.ClassName.StartsWith("SystemTray.") || info.Name.StartsWith("Zapkin")) continue; // not our own icon
                    bool match = info.Name.IndexOf("battery", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool one = info.ClassName == "SystemTray.AccentButton"; // each status icon on its own; the battery is the last one in every language
                    if (!match && (!one || named)) continue;
                    double x = one ? info.BoundingRectangle.Left + Math.Min(info.BoundingRectangle.Width / 2, 13.5 * scale) : info.BoundingRectangle.Right - 14 * scale;
                    if (match && !named || x > found) found = x;
                    named |= match;
                }
                if (found > 0) return (int)found;
            }
            catch (Exception) { }
            return right - (int)(125 * scale);
        }

        // Shows one visit and says how it ended: "ignored", "dismissed" (clicked), "done" (the charger was plugged in or out) or "stopped".
        // thanks is what he says when the charger changes, or null for a visit that is only a thank-you.
        // snooze is what he says when clicked, or null.
        public static string Run(string line, string mood, int level, string thanks, string snooze, EventWaitHandle stop)
        {
            IntPtr oldDpi = IntPtr.Zero;
            try { oldDpi = SetThreadDpiAwarenessContext((IntPtr)(-4)); } catch (EntryPointNotFoundException) { }
            timeBeginPeriod(1); // short waits between frames, only while he is on screen
            try { return Perform(line, mood, level, thanks, snooze, stop); }
            finally { timeEndPeriod(1); if (oldDpi != IntPtr.Zero) SetThreadDpiAwarenessContext(oldDpi); }
        }

        const double Size = 1.5; // of one of his units, in design pixels

        static string Perform(string line, string mood, int level, string thanks, string snooze, EventWaitHandle stop)
        {
            IntPtr monitor = MonitorFromPoint(new Point(0, 0), 1); var info = new MonitorInfo { Size = 40 }; GetMonitorInfo(monitor, ref info);
            int dpi, dpiY; if (GetDpiForMonitor(monitor, 0, out dpi, out dpiY) != 0) dpi = 96;
            bool motion; if (!SystemParametersInfo(0x1042, 0, out motion, 0)) motion = true; // "Animation effects" in Windows settings
            double scale = dpi / 96.0, unit = scale * Size; // screen pixels per design pixel and per unit of his

            Rect screen = info.Screen, work = info.Work; int icon = FindBatteryIcon(screen.Right, scale);
            int room = (int)(200 * scale), left = Math.Max(screen.Left, icon - room), right = Math.Min(screen.Right, icon + room), W = right - left, H = (int)(140 * scale);
            var show = new Show { Calm = !motion }; var glow = new Glow(screen.Right - screen.Left, screen.Bottom - screen.Top, scale, !motion);
            Bubble bubble = null; double opacity = 0; bool open = false; string result = "ignored";
            Action<string> speak = text => { if (bubble != null) bubble.Dispose(); bubble = new Bubble(text, scale); opacity = 0; open = true; };

            using (var light = new Layer(screen.Left, screen.Bottom - glow.Size, glow.Size, glow.Size, true, "Battery glow"))
            using (var canvas = new Canvas(W, H))
            using (var actor = new Layer(left, work.Bottom - H, W, H, false, line))
            {
                show.On = name =>
                {
                    if (name == "say") speak(line);
                    if (name == "ack") { speak(thanks); glow.Stop(); result = "done"; }
                    if (name == "slain") { open = false; glow.Stop(); result = "dismissed"; }
                    if (name == "cut" && snooze != null) speak(snooze);
                    if (name == "hush") open = false;
                };
                actor.MouseDown += (s, a) => { if (a.Button == MouseButtons.Left) show.Slash(); };
                bool plugged = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
                show.Play(level, mood); light.Show(); actor.Show();
                var clock = Stopwatch.StartNew(); double last = 0, checkAt = 0; bool glowTurn = true;
                while (show.Phase != "hidden" || glow.On)
                {
                    double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.25, now - last); last = now;
                    if (now >= checkAt)
                    {
                        checkAt = now + 0.2; light.Raise(); actor.Raise();
                        if (stop != null && stop.WaitOne(0)) return "stopped";
                        if (thanks != null && (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online) != plugged) show.Acknowledge();
                    }
                    double mx = Cursor.Position.X - icon, my = Cursor.Position.Y - (work.Bottom + Figure.Eyes * unit), away = Math.Sqrt(mx * mx + my * my);
                    show.AimX = away < 15 * unit ? 0 : mx / away; show.AimY = away < 15 * unit ? 0 : my / away;
                    show.Step(dt); glow.Step(dt);
                    opacity = Math.Min(1, Math.Max(0, opacity + (open ? dt / 0.18 : -dt / 0.12)));

                    canvas.Clear();
                    show.Paint(canvas, icon - left, H, unit);
                    if (bubble != null && opacity > 0)
                    {
                        int bx = Math.Min(icon - left - bubble.Width / 2, screen.Right - left - (int)(14 * scale) - bubble.Width);
                        bubble.Paint(canvas, bx, H - (int)(Figure.Tall * unit + 14 * scale), icon - left, opacity);
                    }
                    canvas.Draw.Flush(FlushIntention.Sync); actor.Present(canvas.Pixels);
                    if (glowTurn || !glow.On) { glow.Draw(); light.Present(glow.Pixels); } // slow light needs half the frames
                    glowTurn = !glowTurn;
                    Application.DoEvents();
                    Thread.Sleep(Math.Max(1, 15 - (int)((clock.Elapsed.TotalSeconds - now) * 1000)));
                }
            }
            if (bubble != null) bubble.Dispose();
            return result;
        }
    }
}
