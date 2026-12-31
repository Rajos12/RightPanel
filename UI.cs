using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;

namespace RightPanel
{
    // The preview represents the monitor's active timing in physical pixels.
    // All mode requests use the integer values; interpolation is visual only.
    internal sealed class MonitorPreview : Control
    {
        internal int PanelWidth = 2560, PanelHeight = 1080;
        internal Rectangle RegionPixels = new Rectangle(679, 0, 1881, 1080);
        internal event Action<Rectangle> Edited;
        private RectangleF panel;
        private Rectangle initial;
        private Point origin;
        private int grab;
        private const int LeftEdge = 1, RightEdge = 2, TopEdge = 4, BottomEdge = 8, MoveArea = 16;
        private readonly Timer fade = new Timer { Interval = 20 };
        private float highlight;
        private bool hovering;

        internal MonitorPreview()
        {
            DoubleBuffered = true;
            Dock = DockStyle.Fill;
            BackColor = Theme.Surface;
            TabStop = false;
            SetStyle(ControlStyles.ResizeRedraw, true);
            fade.Tick += delegate
            {
                float dest = hovering ? 1f : 0f;
                highlight += (dest - highlight) * 0.35f;
                if (Math.Abs(dest - highlight) < .02f) { highlight = dest; fade.Stop(); }
                Invalidate();
            };
        }

        private RectangleF ShownArea()
        {
            float scale = panel.Width / PanelWidth;
            return new RectangleF(panel.Left + RegionPixels.X * scale, panel.Top + RegionPixels.Y * scale,
                RegionPixels.Width * scale, RegionPixels.Height * scale);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float dpi = g.DpiX / 96f;
            using (var stage = Theme.Round(ClientRectangle,15*dpi))
            using (var background = new SolidBrush(Theme.Well))
                g.FillPath(background,stage);
            float inset = 13 * dpi;
            float scale = Math.Max(.001f, Math.Min((Width - 2*inset) / PanelWidth, (Height - 2*inset) / PanelHeight));
            if (PanelWidth >= PanelHeight) scale = Math.Min(scale,358*dpi/PanelWidth);
            float w = PanelWidth * scale, h = PanelHeight * scale;
            panel = new RectangleF((Width-w)/2, (Height-h)/2, w, h);
            using (var hatch = new HatchBrush(HatchStyle.ForwardDiagonal, Color.FromArgb(74, 55, 58), Color.FromArgb(44, 34, 39)))
                g.FillRectangle(hatch, panel);
            RectangleF actual = ShownArea();
            RectangleF visible = RectangleF.Intersect(panel, actual);
            using (var bg = new SolidBrush(Theme.Selected)) g.FillRectangle(bg, visible);
            using (var line = new Pen(Theme.Line, dpi)) g.DrawRectangle(line, panel.X, panel.Y, panel.Width, panel.Height);
            if (visible.Width <= 0 || visible.Height <= 0) return;
            using (var pen = new Pen(Theme.Accent, (1.2f + highlight) * dpi))
                g.DrawRectangle(pen, visible.X, visible.Y, visible.Width, visible.Height);
            string size = RegionPixels.Width + " × " + RegionPixels.Height;
            using (Font title = new Font("Segoe UI", 16, FontStyle.Bold))
            {
                SizeF measure = g.MeasureString(size, title);
                if (measure.Width + 6 < visible.Width && measure.Height + 4 < visible.Height)
                    using (var brush = new SolidBrush(Theme.Ink))
                        g.DrawString(size, title, brush, visible.X + (visible.Width-measure.Width)/2,
                            visible.Y + (visible.Height-measure.Height)/2);
            }
            using (var hintFont = new Font("Segoe UI",8))
            using (var hintBrush = new SolidBrush(Theme.Accent))
            {
                string hint = L.Text("Перетащите рамку", "Drag the frame");
                SizeF hintSize = g.MeasureString(hint,hintFont);
                if (Enabled && hintSize.Width + 8 < visible.Width && visible.Height > 62*dpi)
                    g.DrawString(hint,hintFont,hintBrush,visible.Left+(visible.Width-hintSize.Width)/2,
                        visible.Top+visible.Height/2+12*dpi);
            }
            if (!Enabled) return;
            float midX = visible.Left + visible.Width/2, midY = visible.Top + visible.Height/2;
            float dot = (2.5f + highlight) * dpi;
            using (var b = new SolidBrush(Theme.Accent))
                foreach (PointF p in new [] {new PointF(visible.Left,midY),new PointF(visible.Right,midY),
                    new PointF(midX,visible.Top),new PointF(midX,visible.Bottom)})
                    g.FillEllipse(b,p.X-dot,p.Y-dot,dot*2,dot*2);
        }

        private int Hit(Point pt)
        {
            RectangleF a = ShownArea();
            float margin = Math.Max(5, panel.Width * .014f);
            RectangleF bounds = a;
            bounds.Inflate(margin,margin);
            if (!bounds.Contains(pt)) return 0;
            int sides = 0;
            if (Math.Abs(pt.X-a.Left) < margin) sides |= LeftEdge;
            else if (Math.Abs(pt.X-a.Right) < margin) sides |= RightEdge;
            if (Math.Abs(pt.Y-a.Top) < margin) sides |= TopEdge;
            else if (Math.Abs(pt.Y-a.Bottom) < margin) sides |= BottomEdge;
            return sides == 0 ? MoveArea : sides;
        }

        private static Cursor CursorFor(int hit)
        {
            if (hit == MoveArea) return Cursors.SizeAll;
            if (hit == LeftEdge || hit == RightEdge) return Cursors.SizeWE;
            if (hit == TopEdge || hit == BottomEdge) return Cursors.SizeNS;
            if (hit == (LeftEdge | TopEdge) || hit == (RightEdge | BottomEdge)) return Cursors.SizeNWSE;
            return hit == 0 ? Cursors.Default : Cursors.SizeNESW;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || panel.Width <= 0) return;
            grab = Hit(e.Location);
            if (grab == 0) return;
            initial = RegionPixels;
            origin = e.Location;
            Capture = true;
        }

        private static int Clamp(int v, int lo, int hi) { return Math.Min(hi, Math.Max(lo, v)); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = grab == 0 ? Hit(e.Location) : grab;
            Cursor = CursorFor(hit);
            if (hovering != (hit != 0)) { hovering = hit != 0; fade.Start(); }
            if (grab == 0 || panel.Width <= 0) return;
            int dx = (int)Math.Round((e.X-origin.X) * PanelWidth/panel.Width);
            int dy = (int)Math.Round((e.Y-origin.Y) * PanelHeight/panel.Height);
            int l = initial.Left, t = initial.Top, r = Math.Min(PanelWidth,initial.Right), b = Math.Min(PanelHeight,initial.Bottom);
            if (grab == MoveArea)
            {
                dx = Clamp(dx,-l,PanelWidth-r);
                dy = Clamp(dy,-t,PanelHeight-b);
                l += dx; r += dx; t += dy; b += dy;
            }
            else
            {
                if ((grab & LeftEdge) != 0) l = Clamp(l+dx,0,r-1);
                if ((grab & RightEdge) != 0) r = Clamp(r+dx,l+1,PanelWidth);
                if ((grab & TopEdge) != 0) t = Clamp(t+dy,0,b-1);
                if ((grab & BottomEdge) != 0) b = Clamp(b+dy,t+1,PanelHeight);
            }
            if (Edited != null) Edited(Rectangle.FromLTRB(l,t,r,b));
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Capture = false; grab = 0; }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) grab = 0; }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = false; fade.Start(); }
        protected override void Dispose(bool disposing) { if (disposing) fade.Dispose(); base.Dispose(disposing); }
    }

    internal sealed class MainWindow : Form
    {
        private const int EmergencyId = 0x5241;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "RightPanel";
        [DllImport("user32.dll", SetLastError=true)]
        private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int key,ref int value,int size);
        private readonly MaterialNumber[] numbers = new MaterialNumber[5];
        private readonly TextBox profiles = new TextBox { BorderStyle=BorderStyle.None,MaxLength=100 };
        private readonly ContextMenuStrip profileMenu = new ContextMenuStrip();
        private MaterialBadge frequency;
        private readonly Dictionary<string,int[]> saved = new Dictionary<string,int[]>(StringComparer.OrdinalIgnoreCase);
        private readonly MonitorPreview preview = new MonitorPreview();
        private readonly CheckBox startup = new CheckBox();
        private readonly MaterialButton replayButton=Theme.Button("",ButtonStyle.Text);
        private readonly ToolStripMenuItem replayTray=new ToolStripMenuItem();
        private readonly ContextMenuStrip replayMenu=new ContextMenuStrip();
        private Replays replays;
        private string replayFolder;
        private readonly Label actual = Theme.Label("",Theme.Ink,9.5f);
        private readonly Label signal = Theme.Label("",Theme.Muted,9f);
        private readonly Label note = Theme.Label("",Theme.Muted,9f);
        private readonly Label hotkey = Theme.Label("",Theme.Muted,9f);
        private readonly NotifyIcon icon = new NotifyIcon();
        private readonly Icon panelIcon = CreatePanelIcon();
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly ToolTip tips = new ToolTip();
        private readonly MaterialButton wizard = Theme.Button("",ButtonStyle.Outlined);
        private Display detectedDisplay;
        private string selectedTarget;
        private readonly MaterialButton chooseDisplay = Theme.Button("",ButtonStyle.Outlined);
        private readonly ContextMenuStrip displayMenu = new ContextMenuStrip();
        private readonly Label physical = Theme.Label("",Theme.Muted,8.5f);
        private readonly MaterialButton test = Theme.Button("",ButtonStyle.Filled);
        private readonly MaterialButton restore = Theme.Button("",ButtonStyle.Outlined);
        private readonly MaterialButton diag = Theme.Button("",ButtonStyle.Text);
        private readonly MaterialButton save = Theme.Button("",ButtonStyle.Outlined);
        private readonly List<Action> themed = new List<Action>();
        private readonly MaterialButton[] languageButtons = {
            Theme.Button("RU",ButtonStyle.SegmentLeft), Theme.Button("EN",ButtonStyle.SegmentRight)
        };
        private readonly Timer tick = new Timer { Interval = 350 };
        private bool startupSync, uiSync, busy, pending, registered, quitting, refreshing, refreshAgain;
        private bool canConfirm;
        private string notice = "";
        private Func<string> noticeText;
        private readonly List<Action> localized = new List<Action>();
        private bool hotkeyAttempted, wizardOpen;

        private void Style(Action update)
        {
            themed.Add(update);
            update();
        }

        private void SelectAccent(Color accent)
        {
            try { Theme.Save(accent); }
            catch (Exception ex) {
                ShowError(L.Text("Не удалось сохранить цвет. ", "Could not save the accent color. ") + ex.Message);
                return;
            }
            foreach (var update in themed) update();
            Poll();
            Invalidate(true);
        }

        private void SelectLanguage(bool english)
        {
            if (L.English == english) return;
            try { L.Save(english); }
            catch (Exception ex) {
                ShowError(L.Text("Язык не удалось сохранить. ", "Could not save language. ") + ex.Message);
                return;
            }
            UpdateLanguage();
        }

        private void Translate(Action action)
        {
            localized.Add(action);
            action();
        }

        private Label Caption(string ru, string en, Color color, float size)
        {
            var label = Theme.Label("", color, size);
            Translate(delegate { label.Text = L.Text(ru, en); });
            if (color == Theme.Accent) Style(delegate { label.ForeColor = Theme.Accent; });
            else if (color == Theme.Muted) Style(delegate { label.ForeColor = Theme.Muted; });
            else Style(delegate { label.ForeColor = Theme.Ink; });
            return label;
        }

        private void UpdateLanguage()
        {
            SuspendLayout();
            try {
                foreach (var update in localized) update();
                UpdateHotkey();
                preview.Invalidate();
                if (noticeText != null) Notice(noticeText);
                Poll();
                RefreshActual();
            } finally { ResumeLayout(true); }
        }

        private readonly string profileFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RightPanel","profiles.xml");

        internal MainWindow(bool tray)
        {
            Text = "RightPanel";
            Icon = panelIcon;
            BackColor = Theme.Canvas;
            ForeColor = Theme.Ink;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96,96);
            Font = new Font("Segoe UI",10);
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(650,704);
            MinimumSize = new Size(590,608);
            StartPosition = FormStartPosition.Manual;
            var screen = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(Width,screen.Width),Math.Min(Height,screen.Height));
            Location = new Point(Math.Max(screen.Left,screen.Left + (screen.Width-Width)*2/3),
                Math.Max(screen.Top,screen.Top + (screen.Height-Height)/2));
            DiagnosticLog.Write("Reading the display at startup.");
            try {
                selectedTarget=Engine.SavedTarget();
                detectedDisplay=FindDisplay(Ccd.Read());
                selectedTarget=detectedDisplay.TargetPath;
            }
            catch (Exception ex) { DiagnosticLog.Failure("Initial display detection failed",ex); }
            if (detectedDisplay != null && detectedDisplay.SignalWidth > 0 && detectedDisplay.SignalHeight > 0)
            {
                preview.PanelWidth = detectedDisplay.SignalWidth;
                preview.PanelHeight = detectedDisplay.SignalHeight;
            }
            DiagnosticLog.Write("Building the main window.");
            SuspendLayout();
            try
            {
                LayoutControls();
                LoadProfiles();
            }
            finally { ResumeLayout(true); }
            startupSync = true;
            try { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) startup.Checked = key != null && key.GetValue(RunName) != null; }
            catch (Exception ex) { Notice(ex.Message); }
            startupSync = false;
            icon.Text = "RightPanel";
            icon.Icon = panelIcon;
            var openItem = menu.Items.Add("",null,delegate { Reveal(); });
            var setupItem = menu.Items.Add("",null,delegate { Reveal(); OpenWizard(); });
            menu.Items.Add(replayTray);
            replayTray.Click+=delegate { ToggleReplays(); };
            try {
                replayFolder=Replays.SavedFolder();
                if(Replays.Auto) ConfigureReplays(true,replayFolder,false);
            } catch(Exception ex) { Notice(ex.Message); }
            Translate(UpdateReplays);
            var restoreItem = menu.Items.Add("",null,delegate { Emergency(); });
            menu.Items.Add(new ToolStripSeparator());
            var quitItem = menu.Items.Add("",null,delegate { quitting = true; Close(); });
            Translate(delegate {
                openItem.Text = L.Text("Открыть RightPanel", "Open RightPanel");
                setupItem.Text = L.Text("Мастер настройки", "Setup wizard");
                restoreItem.Text = L.Text("Восстановить исходный режим", "Restore original mode");
                quitItem.Text = L.Text("Выход", "Exit");
            });
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += delegate { Reveal(); };
            icon.Visible = true;
            Shown += delegate
            {
                DiagnosticLog.Write(tray ? "Main window initialized in tray mode." : "Main window shown.");
                if (tray) BeginInvoke(new Action(Hide));
                RefreshActual();
                Poll();
                tick.Start();
            };
            Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
            tick.Tick += delegate { Poll(); };
        }

        private void LayoutControls()
        {
            Style(delegate {
                BackColor = Theme.Canvas;
                ForeColor = Theme.Ink;
                actual.ForeColor = Theme.Ink;
                signal.ForeColor = Theme.Muted;
                startup.ForeColor = Theme.Ink;
                profiles.BackColor = Theme.Field;
                profiles.ForeColor = Theme.Ink;
                UpdateHotkey();
            });
            var layout = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(22,0,22,14),
                Margin=Padding.Empty,ColumnCount=1,RowCount=8 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach (float height in new float[] {75,76,-1,49,69,48,28,36})
                layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,height));
            Controls.Add(layout);

            var header = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=6, RowCount=1, Margin=Padding.Empty };
            header.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,41));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,127));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,90));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,33));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,26));
            var mark = new DisplayGlyph(true);
            header.Controls.Add(mark,0,0);
            var heading = Theme.Label("RightPanel",Theme.Ink,19);
            heading.Font = new Font("Segoe UI",19,FontStyle.Bold);
            Style(delegate { heading.ForeColor = Theme.Ink; });
            header.Controls.Add(heading,1,0);
            header.MouseDown += DragTitleBar;
            mark.MouseDown += DragTitleBar;
            heading.MouseDown += DragTitleBar;

            var languages = Columns(2);
            languages.Margin = new Padding(0,20,5,20);
            for (int i=0;i<languageButtons.Length;i++)
            {
                bool english = i == 1;
                var button = languageButtons[i];
                button.Margin = Padding.Empty;
                button.Click += delegate { SelectLanguage(english); };
                Translate(delegate {
                    button.Selected = L.English == english;
                    button.AccessibleName = english ? L.Text("Английский", "English") : L.Text("Русский", "Russian");
                    button.Invalidate();
                });
                languages.Controls.Add(button,i,0);
            }
            wizard.Margin = new Padding(0,20,5,20);
            Translate(delegate {
                wizard.Text = L.Text("Мастер настройки", "Setup wizard");
                tips.SetToolTip(wizard,L.Text("Открыть мастер настройки (Ctrl + Shift + S)", "Open setup wizard (Ctrl + Shift + S)"));
            });
            wizard.Click += delegate { OpenWizard(); };
            header.Controls.Add(wizard,2,0);
            header.Controls.Add(languages,3,0);
            var minimize = Theme.Button("−",ButtonStyle.Text);
            var close = Theme.Button("×",ButtonStyle.Text);
            minimize.Margin = close.Margin = new Padding(0,20,0,20);
            Translate(delegate {
                minimize.AccessibleName = L.Text("Свернуть в трей","Minimize to tray");
                close.AccessibleName = L.Text("Закрыть окно","Close window");
            });
            minimize.Click += delegate { WindowState=FormWindowState.Minimized; };
            close.Click += delegate { Close(); };
            header.Controls.Add(minimize,4,0);
            header.Controls.Add(close,5,0);
            layout.Controls.Add(header,0,0);

            var statusCard = new MaterialCard { Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,
                Padding=new Padding(12,7,12,7),Margin=new Padding(0,0,0,12) };
            Style(delegate { statusCard.BackColor = Theme.Surface; });
            statusCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,48));
            statusCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            statusCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,77));
            statusCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,122));
            statusCard.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            statusCard.Controls.Add(new DisplayGlyph(false),0,0);
            var readings = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,
                Margin=Padding.Empty,Padding=new Padding(1,4,1,4) };
            readings.RowStyles.Add(new RowStyle(SizeType.Percent,53));
            readings.RowStyles.Add(new RowStyle(SizeType.Percent,47));
            actual.Font = new Font("Segoe UI",10.5f,FontStyle.Bold);
            actual.Margin = signal.Margin = Padding.Empty;
            signal.Font = new Font("Segoe UI",8.5f);
            actual.Text = L.Text("Чтение параметров дисплея…", "Reading display settings…");
            Translate(delegate { actual.AccessibleName = L.Text("Параметры активного дисплея", "Active display settings"); });
            readings.Controls.Add(actual,0,0);
            readings.Controls.Add(signal,0,1);
            statusCard.Controls.Add(readings,1,0);
            frequency = new MaterialBadge { Dock=DockStyle.Fill,Margin=new Padding(3,9,0,9),
                Font=new Font("Segoe UI",9,FontStyle.Bold) };
            statusCard.Controls.Add(frequency,2,0);
            chooseDisplay.Margin=new Padding(9,5,0,5);
            chooseDisplay.Click+=delegate { ShowDisplays(); };
            Translate(delegate {
                chooseDisplay.Text=L.Text("Монитор ▾","Monitor ▾");
                chooseDisplay.AccessibleName=L.Text("Выбрать монитор","Choose monitor");
                tips.SetToolTip(chooseDisplay,chooseDisplay.AccessibleName);
            });
            statusCard.Controls.Add(chooseDisplay,3,0);
            layout.Controls.Add(statusCard,0,1);

            var area = new MaterialCard { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,
                Padding=new Padding(12,6,12,11),Margin=new Padding(0,0,0,7) };
            Style(delegate { area.BackColor = Theme.Surface; preview.BackColor = Theme.Surface; });
            foreach (float height in new float[] {35,-1,55})
                area.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,height));
            var areaHeader = Columns(2);
            var areaTitle = Caption("Рабочая область", "Working area", Theme.Ink,12);
            areaTitle.Font = new Font("Segoe UI",12,FontStyle.Bold);
            areaHeader.Controls.Add(areaTitle,0,0);
            Style(delegate { physical.ForeColor=Theme.Muted; });
            Translate(UpdatePanelLabel);
            physical.TextAlign = ContentAlignment.MiddleRight;
            areaHeader.Controls.Add(physical,1,0);
            area.Controls.Add(areaHeader,0,0);
            preview.Margin = new Padding(3,0,3,0);
            Translate(delegate { preview.AccessibleName = L.Text("Схема рабочей области монитора", "Monitor working area diagram"); });
            area.Controls.Add(preview,0,1);
            TableLayoutPanel fields = Columns(5);
            string[] russianFields = {"X, пкс","Y, пкс","Ширина, пкс","Высота, пкс","Частота, Гц"};
            string[] englishFields = {"X, px","Y, px","Width, px","Height, px","Refresh, Hz"};
            int[] minima = {0,0,1,1,1}, maxima = {preview.PanelWidth-1,preview.PanelHeight-1,preview.PanelWidth,preview.PanelHeight,1000};
            for (int i=0;i<5;i++)
            {
                int field = i;
                var label = Caption(russianFields[i],englishFields[i],Theme.Muted,8);
                var n = new MaterialNumber(minima[i],maxima[i],label);
                Translate(delegate { n.NameInput(L.Text(russianFields[field], englishFields[field])); });
                Style(n.RefreshPalette);
                numbers[i] = n;
                fields.Controls.Add(n,i,0);
                n.ValueChanged += delegate { UpdatePreview(); };
            }
            fields.Margin = new Padding(0,8,0,1);
            area.Controls.Add(fields,0,2);
            layout.Controls.Add(area,0,2);
            preview.Edited += delegate(Rectangle rect) { SetValues(new[]{rect.X,rect.Y,rect.Width,rect.Height,numbers[4].Value}); };

            var row = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,2,0,7) };
            row.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,110));
            var profileCard = new MaterialCard { Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,
                Margin=new Padding(0,2,7,2),Padding=new Padding(11,1,10,1) };
            Style(delegate { profileCard.BackColor = Theme.Surface; });
            profileCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,67));
            profileCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            profileCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,30));
            profileCard.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            profileCard.Controls.Add(Caption("Профиль", "Profile",Theme.Muted,9),0,0);
            profiles.Font = new Font("Segoe UI",10,FontStyle.Bold);
            profiles.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            Style(delegate { profiles.BackColor = Theme.Surface; });
            Translate(delegate { profiles.AccessibleName = L.Text("Название профиля", "Profile name"); });
            profileCard.Controls.Add(profiles,1,0);
            var choose = Theme.Button("⌄",ButtonStyle.Text);
            choose.Margin = Padding.Empty;
            Translate(delegate { choose.AccessibleName = L.Text("Выбрать профиль","Choose a profile"); });
            choose.Click += delegate { ShowProfiles(profileCard); };
            profiles.KeyDown += delegate(object sender,KeyEventArgs e) {
                if (e.Alt && e.KeyCode == Keys.Down) { ShowProfiles(profileCard); e.SuppressKeyPress = true; }
            };
            profileCard.Controls.Add(choose,2,0);
            row.Controls.Add(profileCard,0,0);
            row.Controls.Add(save,1,0);
            layout.Controls.Add(row,0,3);
            layout.Controls.Add(CreatePalette(),0,4);
            var actions = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty };
            actions.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            foreach (float width in new float[] {40,32,28}) actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,width));
            actions.Controls.Add(test,0,0); actions.Controls.Add(restore,1,0); actions.Controls.Add(diag,2,0);
            layout.Controls.Add(actions,0,5);
            startup.Dock = DockStyle.Fill; startup.AutoSize = true;
            startup.CheckedChanged += delegate { SetStartup(); };
            var options=Columns(2);
            options.ColumnStyles[0].Width=64;
            options.ColumnStyles[1].Width=36;
            startup.Margin=Padding.Empty;
            options.Controls.Add(startup,0,0);
            replayButton.Margin=Padding.Empty;
            replayButton.Click+=delegate { ShowReplayMenu(); };
            options.Controls.Add(replayButton,1,0);
            layout.Controls.Add(options,0,6);
            var footer = Columns(2);
            footer.ColumnStyles[0].Width = 64;
            footer.ColumnStyles[1].Width = 36;
            hotkey.TextAlign = ContentAlignment.MiddleRight;
            footer.Controls.Add(note,0,0);
            footer.Controls.Add(hotkey,1,0);
            layout.Controls.Add(footer,0,7);
            Translate(delegate {
                restore.Text = L.Text("Восстановить", "Restore");
                diag.Text = L.Text("Диагностика", "Diagnostics");
                save.Text = L.Text("Сохранить", "Save");
                startup.Text = L.Text("Запускать в трее при входе в Windows", "Start in the tray at Windows sign-in");
                tips.SetToolTip(restore,L.Text("Вернуть исходные параметры монитора", "Restore the original display settings"));
                tips.SetToolTip(save,L.Text("Сохранить значения под именем из поля «Профиль»", "Save these values under the name in the Profile field"));
                tips.SetToolTip(test,L.Text("После проверки подтвердите изображение за 15 секунд", "Confirm the picture within 15 seconds after testing"));
            });
            save.Click += delegate { SaveProfile(); };
            diag.Click += async delegate { await Report(); };
            restore.Click += delegate { Emergency(); };
            test.Click += async delegate
            {
                if (canConfirm) { await Command(Engine.Confirm,delegate { return L.Text("Пробный режим подтверждён.","Trial mode confirmed."); }); return; }
                if (!ValidBounds()) { Notice(delegate { return L.Text("Рабочая область выходит за границы матрицы.","The working area is outside the panel bounds."); }); return; }
                int[] v = Values();
                Display display=detectedDisplay;
                await Command(delegate { Engine.StartTrial(display.TargetPath,v[0],v[1],v[2],v[3],v[4],display.SignalWidth,display.SignalHeight); },delegate { return L.Text("Проверка отправлена драйверу.","Trial request sent to the driver."); });
            };
            UpdateHotkey();
            Notice(delegate { return L.Text("Пробный режим требует подтверждения в течение 15 секунд.","Confirm the trial within 15 seconds to keep the new mode."); });
        }

        private void UpdateReplays()
        {
            bool on=replays!=null;
            replayTray.Checked=on;
            replayTray.Text=L.Text("Откаты NVIDIA в 16:9","NVIDIA replays in 16:9");
            replayButton.Text=L.Text("Откаты 16:9 · ","Replays 16:9 · ")+
                (on ? L.Text("вкл.","on") : L.Text("выкл.","off"))+" ▾";
            tips.SetToolTip(replayButton,L.Text("Исправлять новые откаты NVIDIA на месте","Fix new NVIDIA replays in place"));
        }

        private void ConfigureReplays(bool enabled,string folder,bool persist)
        {
            Replays next=null;
            try {
                if(enabled) {
                    next=new Replays();
                    next.Status+=delegate(string message) {
                        if(IsHandleCreated && !IsDisposed) {
                            try { BeginInvoke(new Action(delegate { if(!IsDisposed && replays==next) Notice(message); })); }
                            catch(InvalidOperationException) {}
                        }
                    };
                    next.Start(folder);
                }
                if(persist) Replays.Save(enabled,folder);
            } catch {
                if(next!=null) next.Dispose();
                throw;
            }
            if(replays!=null) replays.Dispose();
            replays=next;
            replayFolder=folder;
            UpdateReplays();
            Notice(enabled ? L.Text("Новые откаты NVIDIA будут заменены на месте.","New NVIDIA replays will be replaced in place.")
                           : L.Text("Автообработка откатов выключена.","Replay processing is off."));
        }

        private void ToggleReplays()
        {
            try { ConfigureReplays(replays==null,replayFolder ?? Replays.DefaultFolder(),true); }
            catch(Exception ex) { ShowError(ex.Message); }
        }

        private void ShowReplayMenu()
        {
            while(replayMenu.Items.Count>0) replayMenu.Items[0].Dispose();
            replayMenu.BackColor=Theme.Surface;
            replayMenu.ForeColor=Theme.Ink;
            var toggle=new ToolStripMenuItem(L.Text("Заменять новые откаты NVIDIA на месте · 16:9",
                "Replace new NVIDIA replays in place · 16:9")) { Checked=replays!=null };
            toggle.Click+=delegate { ToggleReplays(); };
            replayMenu.Items.Add(toggle);
            replayMenu.Items.Add(L.Text("Папка записей…","Recording folder…"),null,delegate {
                using(var dialog=new FolderBrowserDialog { SelectedPath=replayFolder ?? "",ShowNewFolderButton=false,
                    Description=L.Text("Папка NVIDIA с записями игр и рабочего стола","NVIDIA game and desktop recording folder") }) {
                    if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                    try { ConfigureReplays(replays!=null,dialog.SelectedPath,true); }
                    catch(Exception ex) { ShowError(ex.Message); }
                }
            });
            replayMenu.Items.Add(new ToolStripMenuItem((replayFolder ?? "").Replace("&","&&")) { Enabled=false });
            replayMenu.Show(replayButton,new Point(0,replayButton.Height));
        }

        private Control CreatePalette()
        {
            var card = new MaterialCard { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,
                Padding=new Padding(13,1,9,1),Margin=new Padding(0,2,0,8) };
            Style(delegate { card.BackColor = Theme.Surface; });
            card.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,237));

            var captions = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty };
            captions.RowStyles.Add(new RowStyle(SizeType.Percent,54));
            captions.RowStyles.Add(new RowStyle(SizeType.Percent,46));
            var title = Caption("Акцентный цвет","Accent color",Theme.Ink,10);
            title.Font = new Font("Segoe UI",10,FontStyle.Bold);
            title.TextAlign = ContentAlignment.BottomLeft;
            var hint = Caption("Меняет оттенок окна, кнопок и рамки","Tints the window, buttons and frame",Theme.Muted,8.5f);
            hint.TextAlign = ContentAlignment.TopLeft;
            captions.Controls.Add(title,0,0);
            captions.Controls.Add(hint,0,1);
            card.Controls.Add(captions,0,0);

            var colors = Columns(Theme.Presets.Length+1);
            colors.Margin = new Padding(0,9,0,9);
            card.Controls.Add(colors,1,0);
            string[] ru = {"Мята","Лаванда","Голубой","Персик","Розовый"};
            string[] en = {"Mint","Lavender","Blue","Peach","Pink"};
            for (int i=0;i<Theme.Presets.Length;i++)
            {
                int index = i;
                Color accent = Theme.Presets[index];
                var swatch = Theme.Button("",ButtonStyle.Swatch);
                swatch.Margin = new Padding(0);
                swatch.Swatch = accent;
                swatch.Click += delegate { SelectAccent(accent); };
                Translate(delegate { swatch.AccessibleName = L.Text(ru[index],en[index]); tips.SetToolTip(swatch,swatch.AccessibleName); });
                Style(delegate { swatch.Selected = Theme.Seed.ToArgb() == accent.ToArgb(); });
                colors.Controls.Add(swatch,index,0);
            }
            var custom = Theme.Button("+",ButtonStyle.CustomColor);
            custom.Margin = new Padding(0);
            custom.Click += delegate {
                using (var dialog = new ColorDialog { Color=Theme.Seed, FullOpen=true })
                    if (dialog.ShowDialog(this) == DialogResult.OK) SelectAccent(dialog.Color);
            };
            Translate(delegate {
                custom.AccessibleName = L.Text("Выбрать свой цвет","Choose a custom color");
                tips.SetToolTip(custom,custom.AccessibleName);
            });
            Style(delegate {
                custom.Selected = Array.FindIndex(Theme.Presets,delegate(Color color) {
                    return color.ToArgb() == Theme.Seed.ToArgb();
                }) < 0;
            });
            colors.Controls.Add(custom,Theme.Presets.Length,0);
            return card;
        }

        private static TableLayoutPanel Columns(int count)
        {
            var p = new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=count,RowCount=1,Margin=Padding.Empty };
            p.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            for (int i=0;i<count;i++) p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/count));
            return p;
        }

        private static Icon CreatePanelIcon()
        {
            using (var bitmap = new Bitmap(32,32))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                using (var bg = new SolidBrush(Theme.Canvas)) g.FillRectangle(bg,1,5,30,22);
                using (var edge = new Pen(Theme.Muted,2)) g.DrawRectangle(edge,2,6,28,20);
                using (var zone = new SolidBrush(Theme.Accent)) g.FillRectangle(zone,12,9,15,14);
                IntPtr handle = bitmap.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        private int[] Values() { return Array.ConvertAll(numbers,delegate(MaterialNumber n){return n.Value;}); }
        private void SetValues(int[] values)
        {
            uiSync = true;
            try { for(int i=0;i<numbers.Length;i++) numbers[i].Value=values[i]; }
            finally { uiSync = false; }
            UpdatePreview();
        }
        private bool ValidBounds()
        {
            int[] v = Values();
            return Array.TrueForAll(numbers,delegate(MaterialNumber n) { return n.Valid; }) && FitsDisplay(v);
        }
        private void UpdatePreview()
        {
            if (uiSync) return;
            int[] v = Values();
            preview.RegionPixels = new Rectangle(v[0],v[1],v[2],v[3]);
            preview.Invalidate();
            RefreshButtons();
        }
        private void Notice(Func<string> getText)
        {
            noticeText = getText;
            notice = getText();
            note.Text = notice;
            tips.SetToolTip(note,notice);
        }

        private void Notice(string message) { Notice(delegate { return message; }); }
        private void Reveal() { Show(); WindowState=FormWindowState.Normal; Activate(); }

        private void RefreshButtons()
        {
            test.Text = canConfirm ? L.Text("Подтвердить", "Confirm") : L.Text("Проверить режим", "Test mode");
            chooseDisplay.Enabled = !busy && !pending && !wizardOpen;
            test.Enabled = !busy && (canConfirm || (!pending && detectedDisplay!=null && ValidBounds()));
            wizard.Enabled = !busy && !pending && detectedDisplay!=null;
            restore.Enabled = !busy;
            diag.Enabled = !busy;
            foreach (var n in numbers) n.Enabled = !pending && !busy;
            preview.Enabled = profiles.Enabled = !pending && !busy;
            save.Enabled = !pending && !busy && ValidBounds();
        }

        private Display FindDisplay(Display[] displays)
        {
            if(selectedTarget==null)
            {
                Display primary=Array.Find(displays,d=>d.DesktopX==0 && d.DesktopY==0);
                if(primary!=null) selectedTarget=primary.TargetPath;
            }
            Display display=displays[Ccd.UniqueDisplay(displays,selectedTarget)];
            if(display.SignalWidth<=0 || display.SignalHeight<=0)
                throw new InvalidOperationException(L.Text("Нет сигнала монитора.","No display signal."));
            return display;
        }

        private void UpdatePanelLabel()
        {
            physical.Text=L.Text("Матрица ","Panel ")+preview.PanelWidth+" × "+preview.PanelHeight;
        }

        private void ShowDisplays()
        {
            if(pending || busy || wizardOpen) return;
            try {
                while(displayMenu.Items.Count>0) displayMenu.Items[0].Dispose();
                displayMenu.BackColor=Theme.Surface;
                displayMenu.ForeColor=Theme.Ink;
                foreach(Display display in Ccd.Read())
                {
                    string caption=String.Format("{0}   ·   {1} × {2}   ·   {3:0.##} {4}",
                        display.Caption,display.SignalWidth,display.SignalHeight,display.Hz,L.Text("Гц","Hz"));
                    if(display.DesktopX==0 && display.DesktopY==0) caption+=L.Text("   (основной)","   (primary)");
                    var item=new ToolStripMenuItem(caption.Replace("&","&&"));
                    item.Checked=StringComparer.OrdinalIgnoreCase.Equals(display.TargetPath,selectedTarget);
                    item.Enabled=!display.Cloned && display.Rotation==1 && !String.IsNullOrEmpty(display.TargetPath);
                    item.Click+=delegate {
                        if(pending || busy || wizardOpen) return;
                        if(!item.Checked) detectedDisplay=null;
                        selectedTarget=display.TargetPath;
                        RefreshButtons();
                        RefreshActual();
                    };
                    displayMenu.Items.Add(item);
                }
                displayMenu.Show(chooseDisplay,new Point(0,chooseDisplay.Height));
            } catch(Exception ex) { ShowError(ex.Message); }
        }

        private void UpdateDisplay(Display display)
        {
            bool reset=detectedDisplay==null || !StringComparer.OrdinalIgnoreCase.Equals(detectedDisplay.TargetPath,display.TargetPath)
                || preview.PanelWidth!=display.SignalWidth || preview.PanelHeight!=display.SignalHeight;
            detectedDisplay=display;
            if(reset)
            {
                preview.PanelWidth=display.SignalWidth;
                preview.PanelHeight=display.SignalHeight;
                numbers[0].Maximum=preview.PanelWidth-1;
                numbers[1].Maximum=preview.PanelHeight-1;
                numbers[2].Maximum=preview.PanelWidth;
                numbers[3].Maximum=preview.PanelHeight;
                UpdatePanelLabel();
                LoadProfiles();
            }
            actual.Text=display.Caption;
            signal.Text=String.Format(L.Text("Стол {0} × {1}  ·  Сигнал {2} × {3}",
                "Desktop {0} × {1}  ·  Signal {2} × {3}"),
                display.Width,display.Height,display.SignalWidth,display.SignalHeight);
            frequency.Text=String.Format(L.Text("{0:0.##} Гц","{0:0.##} Hz"),display.Hz);
            tips.SetToolTip(actual,actual.Text);
            tips.SetToolTip(signal,signal.Text);
            RefreshButtons();
        }

        private async void RefreshActual()
        {
            if (refreshing) { refreshAgain = true; return; }
            refreshing = true;
            try
            {
                do {
                    refreshAgain = false;
                    Display[] displays = await Task.Run(new Func<Display[]>(Ccd.Read));
                    if (IsDisposed) return;
                    UpdateDisplay(FindDisplay(displays));
                } while (refreshAgain);
            }
            catch(Exception ex) {
                if (!IsDisposed) {
                    detectedDisplay=null;
                    RefreshButtons();
                    actual.Text = ex.Message;
                    signal.Text = frequency.Text = "";
                    tips.SetToolTip(actual,ex.Message);
                    tips.SetToolTip(signal,null);
                }
            }
            finally { refreshing = false; }
        }

        private void Poll()
        {
            try {
                string state = Engine.TrialStatus() ?? "";
                bool oldPending = pending;
                canConfirm = Engine.IsConfirmable(state);
                pending = state.Length > 0;
                string message = pending ? Engine.LocalizeTrialStatus(state) : notice;
                note.ForeColor = pending ? Theme.Accent : Theme.Muted;
                if (note.Text != message) { note.Text = message; tips.SetToolTip(note,message); }
                if (pending != oldPending) {
                    RefreshActual();
                    if(!pending) {
                        string error=Engine.TrialError();
                        if(error.Length>0) Notice(error.Split('\r','\n')[0]);
                    }
                }
                RefreshButtons();
            } catch (Exception ex) { canConfirm=false; pending=false; Notice(ex.Message); RefreshButtons(); }
        }

        private async Task Command(Action operation,Func<string> success)
        {
            if (busy) return;
            busy = true;
            RefreshButtons();
            try { await Task.Run(operation); if (!IsDisposed) Notice(success); }
            catch(Exception ex) { if (!IsDisposed) { Notice(ex.Message); ShowError(ex.Message); } }
            finally { busy = false; if (!IsDisposed) { Poll(); RefreshActual(); } }
        }

        private bool restoring;
        private async void Emergency()
        {
            if (restoring) return;
            restoring = true;
            try
            {
                if (!busy) { await Command(Engine.Restore,delegate { return L.Text("Восстановление запрошено.","Restore requested."); }); }
                else { await Task.Run(new Action(Engine.Restore)); if (!IsDisposed) RefreshActual(); }
            } catch(Exception ex) { if (!IsDisposed) ShowError(ex.Message); }
            finally { restoring=false; }
        }

        private void ShowError(string s)
        {
            if (!Visible) { icon.ShowBalloonTip(5000,Text,s,ToolTipIcon.Warning); return; }
            MessageBox.Show(this,s,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }

        private async Task Report()
        {
            if (busy) return;
            busy = true; RefreshButtons();
            try {
                string s = await Task.Run(new Func<string>(Engine.Diagnose));
                if (IsDisposed) return;
                using (var f = new Form { Text=L.Text("Диагностика RightPanel", "RightPanel diagnostics"),StartPosition=FormStartPosition.CenterParent,
                    BackColor=Theme.Canvas,ForeColor=Theme.Ink,Size=new Size(680,460),MinimizeBox=false,Padding=new Padding(12) })
                using (var box = new TextBox { Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,WordWrap=false,
                    ScrollBars=ScrollBars.Both,BackColor=Theme.Surface,ForeColor=Theme.Ink,Font=new Font("Consolas",9.5f),
                    BorderStyle=BorderStyle.FixedSingle,Text=s.Replace("\r\n","\n").Replace("\n",Environment.NewLine) })
                {
                    var copy=Theme.Button(L.Text("Скопировать отчёт и журнал", "Copy report and log"),ButtonStyle.Outlined);
                    copy.Dock=DockStyle.Bottom; copy.Height=36;
                    copy.Click += delegate { try { Clipboard.SetText(box.Text); copy.Text=L.Text("Скопировано", "Copied"); } catch(Exception ex) { ShowError(ex.Message); } };
                    f.Controls.Add(box); f.Controls.Add(copy); f.ShowDialog(this);
                }
            } catch(Exception ex) { if (!IsDisposed) ShowError(ex.Message); }
            finally { busy=false; if (!IsDisposed) Poll(); }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1, rounded = 2;
                DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
                DwmSetWindowAttribute(Handle,33,ref rounded,sizeof(int));
            }
            catch (DllNotFoundException ex) { DiagnosticLog.Failure("Window styling unavailable",ex); }
            catch (EntryPointNotFoundException ex) { DiagnosticLog.Failure("Window styling unavailable",ex); }
            registered = RegisterHotKey(Handle,EmergencyId,0x4003,(uint)Keys.F11);
            hotkeyAttempted = true;
            UpdateHotkey();
        }

        private void UpdateHotkey()
        {
            bool unavailable = hotkeyAttempted && !registered;
            hotkey.Text = unavailable
                ? L.Text("Горячая клавиша занята. Восстановление доступно в трее.", "Hotkey unavailable. Restore from the tray menu.")
                : "Ctrl + Alt + F11";
            hotkey.ForeColor = unavailable ? Color.SandyBrown : Theme.Muted;
            tips.SetToolTip(hotkey,unavailable ? hotkey.Text : L.Text("Аварийное восстановление","Emergency restore"));
        }
        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        private void DragTitleBar(object sender,MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle,0x00a1,new IntPtr(2),IntPtr.Zero);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == EmergencyId) { Emergency(); return; }
            base.WndProc(ref m);
            if (m.Msg == 0x0084 && m.Result == new IntPtr(1))
            {
                long packed = m.LParam.ToInt64();
                Point point = PointToClient(new Point(unchecked((short)packed),unchecked((short)(packed >> 16))));
                bool left = point.X < 6, right = point.X >= Width-6;
                bool top = point.Y < 6, bottom = point.Y >= Height-6;
                if (top) m.Result = new IntPtr(left ? 13 : right ? 14 : 12);
                else if (bottom) m.Result = new IntPtr(left ? 16 : right ? 17 : 15);
                else if (left || right) m.Result = new IntPtr(left ? 10 : 11);
            }
            if (m.Msg == 0x007e && !IsDisposed && IsHandleCreated)
                BeginInvoke(new Action(RefreshActual));
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (registered) { UnregisterHotKey(Handle,EmergencyId); registered=false; }
            base.OnHandleDestroyed(e);
        }

        private void SetStartup()
        {
            if (startupSync) return;
            try { using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) {
                if (startup.Checked) key.SetValue(RunName,"\""+Application.ExecutablePath+"\" --tray");
                else key.DeleteValue(RunName,false);
            } }
            catch(Exception ex) {
                startupSync = true; startup.Checked=!startup.Checked; startupSync=false; ShowError(ex.Message);
            }
        }

        private bool FitsDisplay(int[] values)
        {
            return (long)values[0] + values[2] <= preview.PanelWidth &&
                   (long)values[1] + values[3] <= preview.PanelHeight;
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData != (Keys.Control | Keys.Shift | Keys.S)) return base.ProcessCmdKey(ref message,keyData);
            OpenWizard();
            return true;
        }

        private void OpenWizard()
        {
            Poll();
            if (busy || pending || wizardOpen) return;
            wizardOpen = true;
            try
            {
                Display display = Ccd.SelectedDisplay(selectedTarget);
                if (display.SignalWidth != preview.PanelWidth || display.SignalHeight != preview.PanelHeight)
                    throw new InvalidOperationException(L.Text("Режим дисплея изменился. Перезапустите RightPanel.",
                        "The display mode has changed. Restart RightPanel."));
                Rectangle initial = ValidBounds() ? preview.RegionPixels : new Rectangle(0,0,preview.PanelWidth,preview.PanelHeight);
                using (var setup = new SetupWizard(display,initial))
                {
                    setup.ShowDialog(this);
                    if (setup.Applied)
                    {
                        Rectangle region = setup.SelectedRegion;
                        SetValues(new[] { region.X,region.Y,region.Width,region.Height,setup.RefreshRate });
                    }
                }
                Poll();
                RefreshActual();
            }
            catch (Exception ex) { DiagnosticLog.Failure("Setup wizard could not open",ex); ShowError(ex.Message); }
            finally { wizardOpen = false; }
        }

        private void LoadProfiles()
        {
            saved.Clear();
            string name = L.Text("Весь экран","Full display");
            int initialHz = detectedDisplay == null ? 60 : Math.Max(1,Math.Min(1000,(int)Math.Round(detectedDisplay.Hz)));
            if (preview.PanelWidth == 2560 && preview.PanelHeight == 1080)
            {
                name = "Titan Army · 1881";
                saved[name] = new[] {679,0,1881,1080,initialHz};
                saved["Titan Army · 1880"] = new[] {680,0,1880,1080,initialHz};
            }
            else saved[name] = new[] {0,0,preview.PanelWidth,preview.PanelHeight,initialHz};
            try {
                if (File.Exists(profileFile)) {
                    var doc=new XmlDocument { XmlResolver=null };
                    using(var r=XmlReader.Create(profileFile,new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit,
                        MaxCharactersInDocument=512000,XmlResolver=null })) doc.Load(r);
                    foreach(XmlElement el in doc.SelectNodes("/profiles/p")) {
                        int[] v = new int[5];
                        string[] fields=el.GetAttribute("values").Split(new[] { ',' },StringSplitOptions.None);
                        if(fields.Length!=5) continue;
                        bool valid=true;
                        for(int i=0;i<5;i++) {
                            if(!Int32.TryParse(fields[i],out v[i]) || v[i]<numbers[i].Minimum || (i==4 && v[i]>1000)) valid=false;
                        }
                        string key=el.GetAttribute("name").Trim();
                        if(valid && key.Length>0 && key.Length<=100)
                            saved[key]=v;
                    }
                    var selected=doc.DocumentElement.GetAttribute("selected");
                    if(saved.ContainsKey(selected) && FitsDisplay(saved[selected])) name=selected;
                }
            } catch(Exception ex) { Notice(delegate { return L.Text("Ошибка чтения профилей. ", "Could not read profiles. ") + ex.Message; }); }
            if (FitsDisplay(saved[name])) SelectProfile(name);
            else SetValues(new[] {0,0,preview.PanelWidth,preview.PanelHeight,initialHz});
        }

        private void SelectProfile(string name)
        {
            profiles.Text = name;
            SetValues(saved[name]);
        }

        private void ShowProfiles(Control anchor)
        {
            if (pending || busy) return;
            while (profileMenu.Items.Count > 0) profileMenu.Items[0].Dispose();
            profileMenu.BackColor = Theme.Surface;
            profileMenu.ForeColor = Theme.Ink;
            foreach (var entry in saved)
            {
                if (!FitsDisplay(entry.Value)) continue;
                string name = entry.Key;
                profileMenu.Items.Add(name.Replace("&","&&"),null,delegate { SelectProfile(name); });
            }
            profileMenu.Show(anchor,new Point(0,anchor.Height));
        }

        private void SaveProfile()
        {
            string name=profiles.Text.Trim();
            if(name.Length==0 || !ValidBounds()) { Notice(delegate { return L.Text("Введите имя профиля и допустимые координаты.","Enter a profile name and valid coordinates."); }); return; }
            string tmp=null;
            try {
                var next=new Dictionary<string,int[]>(saved,StringComparer.OrdinalIgnoreCase);
                next[name]=Values();
                Directory.CreateDirectory(Path.GetDirectoryName(profileFile));
                tmp=profileFile+"."+Guid.NewGuid().ToString("N")+".tmp";
                using(var writer=XmlWriter.Create(tmp,new XmlWriterSettings { Indent=true })) {
                    writer.WriteStartElement("profiles"); writer.WriteAttributeString("selected",name);
                    foreach(var pair in next) {
                        writer.WriteStartElement("p"); writer.WriteAttributeString("name",pair.Key);
                        writer.WriteAttributeString("values",String.Join(",",pair.Value)); writer.WriteEndElement();
                    }
                    writer.WriteEndElement();
                }
                if(File.Exists(profileFile)) File.Replace(tmp,profileFile,null); else File.Move(tmp,profileFile);
                saved[name]=next[name];
                Notice(delegate { return L.Text("Профиль «"+name+"» сохранён.", "Profile “"+name+"” saved."); });
            } catch(Exception ex) { ShowError(ex.Message); }
            finally { if(tmp!=null && File.Exists(tmp)) try { File.Delete(tmp); } catch(IOException) {} }
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing) {
                if(replays!=null) replays.Dispose();
                replayMenu.Dispose();
                tick.Dispose(); tips.Dispose(); icon.Visible=false; icon.Dispose(); menu.Dispose(); profileMenu.Dispose(); displayMenu.Dispose(); panelIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

