using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RightPanel
{
    internal enum ButtonStyle { Filled, Outlined, Text, SegmentLeft, SegmentRight, Swatch, CustomColor }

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
            Canvas = Tone(0x141d18,seed,.08);
            Surface = Tone(0x1d2922,seed,.12);
            Well = Tone(0x131e18,seed,.09);
            Field = Tone(0x27362d,seed,.16);
            Line = Tone(0x34433a,seed,.20);
            Ink = Tone(0xeef5ee,seed,.08);
            Muted = Tone(0xafc4b6,seed,.15);
            Tint = Tone(0x284d32,seed,.35);
            Selected = Tone(0x225935,seed,.40);
            OnAccent = Mix(Color.Black,Accent,.17);
        }

        private static Color Tone(int rgb, Color seed, double weight)
        {
            Color color = Color.FromArgb(rgb | unchecked((int)0xff000000));
            return Color.FromArgb(
                ShiftChannel(color.R,seed.R,Presets[0].R,weight),
                ShiftChannel(color.G,seed.G,Presets[0].G,weight),
                ShiftChannel(color.B,seed.B,Presets[0].B,weight));
        }

        private static int ShiftChannel(int original, int seed, int mint, double weight)
        {
            return Math.Max(0,Math.Min(255,original+(int)Math.Round((seed-mint)*weight)));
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
            using (var canvas = new SolidBrush(Theme.Canvas)) e.Graphics.FillRectangle(canvas,e.ClipRectangle);
            if (Width < 2 || Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outline = Theme.Round(ClientRectangle,19 * e.Graphics.DpiX / 96f))
            using (var brush = new SolidBrush(Theme.Surface))
                e.Graphics.FillPath(brush,outline);
        }
    }

    internal sealed class MaterialButton : Control
    {
        private readonly ButtonStyle style;
        private bool hovered, mousePressed, spacePressed;
        private Bitmap frame;
        internal bool Selected { get; set; }
        internal Color Swatch { get; set; }

        internal MaterialButton(ButtonStyle style)
        {
            this.style = style;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.Opaque | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, false);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            mousePressed = true;
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool click = mousePressed && ClientRectangle.Contains(e.Location);
            mousePressed = false;
            Capture = false;
            Invalidate();
            if (click) PerformClick();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) { mousePressed = false; Invalidate(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyData != Keys.Space) return;
            spacePressed = true;
            e.Handled = true;
            Invalidate();
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            if (e.KeyChar == ' ') e.Handled = true;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if (e.KeyCode != Keys.Space || !spacePressed) return;
            spacePressed = false;
            e.Handled = true;
            Invalidate();
            PerformClick();
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData != Keys.Enter) return base.ProcessDialogKey(keyData);
            PerformClick();
            return true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); spacePressed = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled) { mousePressed = spacePressed = false; Capture = false; }
            Invalidate();
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        internal void PerformClick()
        {
            if (Enabled && Visible) OnClick(EventArgs.Empty);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ButtonAccessibility(this);
        }

        private sealed class ButtonAccessibility : ControlAccessibleObject
        {
            private readonly MaterialButton button;
            internal ButtonAccessibility(MaterialButton button) : base(button) { this.button = button; }
            public override string DefaultAction { get { return L.Text("Нажать", "Press"); } }
            public override void DoDefaultAction()
            {
                if (button.InvokeRequired) button.BeginInvoke(new Action(button.PerformClick));
                else button.PerformClick();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 1 || Height < 1) return;

            // Render into pixels owned by this button. No shared WinForms buffer,
            // parent painting or native BUTTON painting participates.
            if (frame == null || frame.Width != Width || frame.Height != Height)
            {
                if (frame != null) frame.Dispose();
                frame = new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            }
            frame.SetResolution(e.Graphics.DpiX,e.Graphics.DpiY);
            using (Graphics surface = Graphics.FromImage(frame))
            {
                surface.Clear(Parent == null ? Theme.Canvas : Parent.BackColor);
                PaintFace(surface);
            }
            var state = e.Graphics.Save();
            try
            {
                e.Graphics.IntersectClip(ClientRectangle);
                e.Graphics.DrawImageUnscaled(frame,0,0);
            }
            finally { e.Graphics.Restore(state); }
        }

        private void PaintFace(Graphics graphics)
        {
            float dpi = graphics.DpiX / 96f;
            var bounds = new RectangleF(1,1,Width-3,Height-3);
            bool segment = style == ButtonStyle.SegmentLeft || style == ButtonStyle.SegmentRight;
            if (segment)
            {
                if (style == ButtonStyle.SegmentLeft) bounds.Width += bounds.Height / 2;
                else { bounds.X -= bounds.Height / 2; bounds.Width += bounds.Height / 2; }
            }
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
            if (segment && Selected) fill = Theme.Tint;
            if (style == ButtonStyle.Text || segment || style == ButtonStyle.CustomColor)
                foreground = Theme.Accent;
            if (swatch) { fill = Swatch; foreground = Theme.OnAccent; }
            bool pressed = spacePressed || (mousePressed && hovered);
            if (Enabled && (hovered || pressed))
                fill = Theme.Mix(fill.A == 0 ? (Parent == null ? Theme.Canvas : Parent.BackColor) : fill, foreground, pressed ? .17 : .09);
            if (!Enabled)
            {
                foreground = Theme.Muted;
                if (fill.A != 0) fill = Theme.Field;
            }

            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(bounds,bounds.Height/2))
            {
                if (fill.A != 0)
                    using (var brush = new SolidBrush(fill)) graphics.FillPath(brush,path);
                if (style == ButtonStyle.Outlined || segment || style == ButtonStyle.CustomColor)
                    using (var pen = new Pen(Theme.Line,dpi)) graphics.DrawPath(pen,path);
            }
            if ((circle && Selected) || (Focused && ShowFocusCues))
            {
                bounds.Inflate(circle ? 3*dpi : -2*dpi,circle ? 3*dpi : -2*dpi);
                using (var outline = Theme.Round(bounds,bounds.Height/2))
                using (var ring = new Pen(Theme.Accent,dpi)) graphics.DrawPath(ring,outline);
            }
            using (var brush = new SolidBrush(foreground))
            using (var format = new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center,
                Trimming=StringTrimming.EllipsisCharacter, FormatFlags=StringFormatFlags.NoWrap })
            {
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString(swatch && Selected ? "✓" : Text,Font,brush,ClientRectangle,format);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && frame != null) { frame.Dispose(); frame = null; }
            base.Dispose(disposing);
        }
    }

    internal sealed class MaterialNumber : Panel
    {
        private readonly TextBox input = new TextBox { BorderStyle=BorderStyle.None, MaxLength=10 };
        private readonly Label caption;
        private int value;
        private bool syncing;
        internal int Minimum { get; private set; }
        internal int Maximum { get; private set; }
        internal bool Valid { get; private set; }
        internal event EventHandler ValueChanged;

        internal int Value
        {
            get { return value; }
            set
            {
                if (value < Minimum || value > Maximum) throw new ArgumentOutOfRangeException("value");
                bool changed = this.value != value || !Valid;
                this.value = value;
                Valid = true;
                syncing = true;
                try { input.Text = value.ToString(CultureInfo.InvariantCulture); }
                finally { syncing = false; }
                RefreshPalette();
                if (changed) OnValueChanged();
            }
        }

        internal MaterialNumber(int minimum, int maximum, Label label)
        {
            Minimum = minimum;
            Maximum = maximum;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer,true);
            Dock = DockStyle.Fill;
            Margin = new Padding(3,1,3,1);
            caption = label;
            caption.Dock = DockStyle.None;
            caption.Margin = Padding.Empty;
            input.Margin = Padding.Empty;
            Controls.Add(caption);
            Controls.Add(input);
            Value = minimum;
            input.TextChanged += delegate {
                if (syncing) return;
                int parsed;
                Valid = Int32.TryParse(input.Text,NumberStyles.None,CultureInfo.InvariantCulture,out parsed) &&
                    parsed >= Minimum && parsed <= Maximum;
                if (Valid) value = parsed;
                RefreshPalette();
                OnValueChanged();
            };
            input.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) return;
                Value = (int)Math.Max(Minimum,Math.Min(Maximum,(long)value+(e.KeyCode == Keys.Up ? 1 : -1)));
                e.SuppressKeyPress = true;
            };
            input.Enter += delegate { Invalidate(); };
            input.Leave += delegate { Invalidate(); };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (caption == null) return;
            int inset = Math.Max(7,Font.Height/2);
            int width = Math.Max(1,ClientSize.Width-2*inset);
            int inputTop = (ClientSize.Height-input.PreferredHeight)/2+Font.Height/2;
            input.SetBounds(inset,inputTop,width,input.PreferredHeight);
            caption.SetBounds(inset,Math.Max(2,inputTop-caption.Font.Height-1),width,caption.Font.Height+1);
        }

        internal void RefreshPalette()
        {
            BackColor = Theme.Field;
            caption.BackColor = Theme.Field;
            input.BackColor = Theme.Field;
            input.ForeColor = Valid ? Theme.Ink : Color.Salmon;
            Invalidate();
        }

        internal void NameInput(string name) { input.AccessibleName = name; }

        private void OnValueChanged()
        {
            if (ValueChanged != null) ValueChanged(this,EventArgs.Empty);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var card = new SolidBrush(Theme.Surface)) e.Graphics.FillRectangle(card,e.ClipRectangle);
            if (Width < 2 || Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var outline = Theme.Round(new Rectangle(0,0,Width-1,Height-1),9*e.Graphics.DpiX/96f))
            using (var brush = new SolidBrush(Theme.Field))
            {
                e.Graphics.FillPath(brush,outline);
                if (ContainsFocus)
                    using (var pen=new Pen(Valid ? Theme.Accent : Color.Salmon)) e.Graphics.DrawPath(pen,outline);
            }
        }
    }

    internal sealed class MaterialBadge : Control
    {
        internal MaterialBadge()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,true);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3 || Text.Length == 0) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new Rectangle(1,1,Width-2,Height-2);
            using (var outline = Theme.Round(bounds,Height/2f))
            using (var background = new SolidBrush(Theme.Tint))
            using (var ink = new SolidBrush(Theme.Accent))
            using (var format = new StringFormat { Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center })
            {
                e.Graphics.FillPath(background,outline);
                e.Graphics.DrawString(Text,Font,ink,bounds,format);
            }
        }
    }

    internal sealed class DisplayGlyph : Control
    {
        private readonly bool logo;
        internal DisplayGlyph(bool logo)
        {
            this.logo = logo;
            Dock = DockStyle.Fill;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float unit = e.Graphics.DpiX/96f;
            float size = Math.Min(36*unit,Math.Min(Width,Height)-2);
            if (size < 3) return;
            var badge = new RectangleF((Width-size)/2,(Height-size)/2,size,size);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg=Theme.Round(badge,logo ? 12*unit : size/2))
            using (var brush=new SolidBrush(Theme.Tint))
            using (var line=new Pen(Theme.Accent,1.45f*unit))
            {
                e.Graphics.FillPath(brush,bg);
                var screen=new RectangleF(badge.X+size*.25f,badge.Y+size*.29f,size*.50f,size*.37f);
                using (var bezel=Theme.Round(screen,2*unit)) e.Graphics.DrawPath(line,bezel);
                if (logo)
                    e.Graphics.DrawRectangle(line,screen.X+screen.Width*.48f,screen.Y+2*unit,screen.Width*.37f,screen.Height-4*unit);
                else
                {
                    float center = badge.X+size/2;
                    e.Graphics.DrawLine(line,center,screen.Bottom,center,screen.Bottom+4*unit);
                    e.Graphics.DrawLine(line,center-4*unit,screen.Bottom+4*unit,center+4*unit,screen.Bottom+4*unit);
                }
            }
        }
    }

}
