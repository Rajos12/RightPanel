using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RightPanel
{
    internal enum ButtonStyle { Filled, Outlined, Text, Segment, Swatch, CustomColor }

    internal static class Theme
    {
        private const string KeyPath = @"Software\RightPanel";
        internal static readonly Color[] Presets = {
            Color.FromArgb(171,238,174), Color.FromArgb(221,196,255),
            Color.FromArgb(164,217,250), Color.FromArgb(255,199,160), Color.FromArgb(255,195,214)
        };

        internal static Color Seed { get; private set; }
        internal static Color Accent { get; private set; }
        internal static Color Canvas { get; private set; }
        internal static Color Surface { get; private set; }
        internal static Color Well { get; private set; }
        internal static Color Field { get; private set; }
        internal static Color Line { get; private set; }
        internal static Color Ink { get; private set; }
        internal static Color Muted { get; private set; }
        internal static Color Tint { get; private set; }
        internal static Color Selected { get; private set; }
        internal static Color OnAccent { get; private set; }

        static Theme()
        {
            Color accent = Presets[0];
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    string value = key == null ? null : key.GetValue("Accent") as string;
                    int rgb;
                    if (value != null && value.Length == 6 &&
                        Int32.TryParse(value,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out rgb))
                        accent = Color.FromArgb(rgb | unchecked((int)0xff000000));
                }
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.IO.IOException) { }
            Apply(accent);
        }

        internal static void Save(Color accent)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
                key.SetValue("Accent",(accent.ToArgb() & 0xffffff).ToString("X6",CultureInfo.InvariantCulture));
            Apply(accent);
        }

        private static void Apply(Color seed)
        {
            Seed = seed;
            Accent = Luminance(seed) < .38 ? Mix(seed,Color.White,.67) : seed;
            Canvas = Mix(Color.FromArgb(14,15,18),seed,.065);
            Surface = Mix(Color.FromArgb(19,20,24),seed,.105);
            Well = Mix(Color.FromArgb(11,12,15),seed,.07);
            Field = Mix(Color.FromArgb(24,25,28),seed,.145);
            Line = Mix(Canvas,Accent,.22);
            Ink = Mix(Color.White,Accent,.10);
            Muted = Mix(Color.LightGray,Accent,.20);
            Tint = Mix(Canvas,Accent,.23);
            Selected = Mix(Well,Accent,.25);
            OnAccent = Mix(Color.Black,Accent,.18);
        }

        private static double Luminance(Color color)
        {
            return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        }

        private static double Linear(int channel)
        {
            double value = channel / 255d;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }

        internal static Color Mix(Color from, Color to, double weight)
        {
            return Color.FromArgb(
                (int)Math.Round(from.R + (to.R - from.R) * weight),
                (int)Math.Round(from.G + (to.G - from.G) * weight),
                (int)Math.Round(from.B + (to.B - from.B) * weight));
        }

        internal static GraphicsPath Round(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(rect.Width,rect.Height));
            path.AddArc(rect.X,rect.Y,d,d,180,90);
            path.AddArc(rect.Right-d,rect.Y,d,d,270,90);
            path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);
            path.AddArc(rect.X,rect.Bottom-d,d,d,90,90);
            path.CloseFigure();
            return path;
        }

        internal static MaterialButton Button(string caption, ButtonStyle style)
        {
            return new MaterialButton(style) { Text = caption, Dock = DockStyle.Fill };
        }

        internal static Label Label(string value, Color color, float size)
        {
            return new Label { Text = value, ForeColor = color, Font = new Font("Segoe UI", size),
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        }
    }

    internal sealed class MaterialCard : TableLayoutPanel
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Canvas);
            if (Width < 2 || Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outline = Theme.Round(ClientRectangle,19 * e.Graphics.DpiX / 96f))
            using (var brush = new SolidBrush(Theme.Surface))
                e.Graphics.FillPath(brush,outline);
        }
    }

    internal sealed class MaterialButton : Button
    {
        private readonly ButtonStyle style;
        private bool hovered, pressed;
        internal bool Selected { get; set; }
        internal Color Swatch { get; set; }

        internal MaterialButton(ButtonStyle style)
        {
            this.style = style;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) { pressed = false; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            float dpi = e.Graphics.DpiX / 96f;
            var bounds = new RectangleF(1,1,Width-3,Height-3);
            bool swatch = style == ButtonStyle.Swatch;
            bool circle = swatch || style == ButtonStyle.CustomColor;
            if (circle)
            {
                float size = Math.Min(bounds.Width,bounds.Height)-8*dpi;
                bounds = new RectangleF((Width-size)/2,(Height-size)/2,size,size);
            }
            if (bounds.Width < 2 || bounds.Height < 2) return;

            Color foreground = Theme.Ink;
            Color fill = Color.Transparent;
            if (style == ButtonStyle.Filled) { fill = Theme.Accent; foreground = Theme.OnAccent; }
            if (style == ButtonStyle.Segment && Selected) fill = Theme.Tint;
            if (style == ButtonStyle.Text || style == ButtonStyle.Segment || style == ButtonStyle.CustomColor)
                foreground = Theme.Accent;
            if (swatch) { fill = Swatch; foreground = Theme.OnAccent; }
            if (Enabled && (hovered || pressed))
                fill = Theme.Mix(fill.A == 0 ? Theme.Canvas : fill, foreground, pressed ? .17 : .09);
            if (!Enabled)
            {
                foreground = Theme.Muted;
                if (fill.A != 0) fill = Theme.Field;
            }

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(bounds,bounds.Height/2))
            {
                if (fill.A != 0)
                    using (var brush = new SolidBrush(fill)) e.Graphics.FillPath(brush,path);
                if (style == ButtonStyle.Outlined || style == ButtonStyle.Segment || style == ButtonStyle.CustomColor)
                    using (var pen = new Pen(Theme.Line,dpi)) e.Graphics.DrawPath(pen,path);
            }
            if ((circle && Selected) || (Focused && ShowFocusCues))
            {
                bounds.Inflate(circle ? 3*dpi : -2*dpi,circle ? 3*dpi : -2*dpi);
                using (var outline = Theme.Round(bounds,bounds.Height/2))
                using (var ring = new Pen(Theme.Accent,dpi)) e.Graphics.DrawPath(ring,outline);
            }
            TextRenderer.DrawText(e.Graphics,swatch && Selected ? "✓" : Text,Font,ClientRectangle,foreground,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}
