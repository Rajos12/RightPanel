using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RightPanel
{
    internal sealed class FullscreenCalibration : Form
    {
        private enum Edge { Left, Top, Right, Bottom }
        private readonly Size panel;
        private readonly Rectangle initial;
        private Edge edge = Edge.Left;
        private bool dragging;
        private Point origin, pointer;
        internal Rectangle Selection { get; private set; }

        internal static bool CanMap(Display display)
        {
            // A cropped, scaled or rotated desktop has no one-to-one mapping to the panel.
            return display.SignalWidth > 0 && display.SignalHeight > 0 && display.Rotation == 1 &&
                display.Width == display.SignalWidth && display.Height == display.SignalHeight &&
                display.RegionX == 0 && display.RegionY == 0 &&
                (display.RegionWidth == 0 || display.RegionWidth == display.SignalWidth) &&
                (display.RegionHeight == 0 || display.RegionHeight == display.SignalHeight) &&
                display.ClipX == 0 && display.ClipY == 0 &&
                (display.ClipWidth == 0 || display.ClipWidth == display.SignalWidth) &&
                (display.ClipHeight == 0 || display.ClipHeight == display.SignalHeight);
        }

        internal FullscreenCalibration(Size panel, Rectangle selection, Screen screen)
        {
            this.panel = panel;
            var full = new Rectangle(Point.Empty,panel);
            initial = Rectangle.Intersect(selection,full);
            if (initial.Width < 1 || initial.Height < 1) initial = full;
            Selection = initial;
            Text = L.Text("RightPanel — разметка экрана","RightPanel — screen calibration");
            AccessibleDescription = L.Text("Видимая область. Tab выбирает границу, стрелки двигают её, Enter подтверждает, Escape закрывает.",
                "Visible area. Tab selects an edge, arrow keys adjust it, Enter accepts, Escape cancels.");
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw,true);
            BackColor = Theme.Well;
            ForeColor = Theme.Ink;
            Cursor = Cursors.Cross;
            Bounds = screen.Bounds;
            Shown += delegate { pointer = PointToClient(System.Windows.Forms.Cursor.Position); Invalidate(); };
        }

        private RectangleF ScreenSelection()
        {
            float sx = (float)ClientSize.Width/panel.Width, sy = (float)ClientSize.Height/panel.Height;
            return new RectangleF(Selection.X*sx,Selection.Y*sy,Selection.Width*sx,Selection.Height*sy);
        }

        internal static Point PanelPoint(Point location,Size client,Size panel)
        {
            // Client coordinates may be DPI-virtualized. Both end points map to panel edges.
            return new Point(
                ScaleCoordinate(location.X,client.Width,panel.Width),
                ScaleCoordinate(location.Y,client.Height,panel.Height));
        }

        private static int ScaleCoordinate(int value,int length,int range)
        {
            if (length < 2 || value <= 0) return 0;
            if (value >= length-1) return range;
            return (int)Math.Round(value * (double)range/length);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            origin=PanelPoint(e.Location,ClientSize,panel);
            dragging=true;
            Capture=true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointer=e.Location;
            if (dragging)
            {
                var coordinate=PanelPoint(e.Location,ClientSize,panel);
                if (coordinate.X!=origin.X && coordinate.Y!=origin.Y)
                    Selection=Rectangle.FromLTRB(Math.Min(origin.X,coordinate.X),Math.Min(origin.Y,coordinate.Y),
                        Math.Max(origin.X,coordinate.X),Math.Max(origin.Y,coordinate.Y));
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button!=MouseButtons.Left) return;
            dragging=false;
            Capture=false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture) dragging=false;
        }

        private void MoveEdge(int coordinate)
        {
            int left=Selection.Left, top=Selection.Top, right=Selection.Right, bottom=Selection.Bottom;
            switch (edge)
            {
                case Edge.Left: left=Math.Max(0,Math.Min(right-1,coordinate)); break;
                case Edge.Top: top=Math.Max(0,Math.Min(bottom-1,coordinate)); break;
                case Edge.Right: right=Math.Min(panel.Width,Math.Max(left+1,coordinate)); break;
                case Edge.Bottom: bottom=Math.Min(panel.Height,Math.Max(top+1,coordinate)); break;
            }
            Selection=Rectangle.FromLTRB(left,top,right,bottom);
        }

        internal static int KeyboardStep(Keys keys)
        {
            if ((keys & Keys.Control)!=0) return 1;
            return (keys & Keys.Shift)!=0 ? 50 : 10;
        }

        internal static string KeyboardHint
        {
            get { return L.Text("Стрелки: 10 пкс   Shift: 50   Ctrl: 1","Arrows: 10 px   Shift: 50   Ctrl: 1"); }
        }

        protected override bool ProcessCmdKey(ref Message message,Keys keys)
        {
            Keys key=keys & Keys.KeyCode;
            int amount=KeyboardStep(keys);
            switch (key)
            {
                case Keys.Escape: DialogResult=DialogResult.Cancel; return true;
                case Keys.Enter:
                    if (!dragging && Selection.Width>0 && Selection.Height>0)
                        DialogResult=DialogResult.OK;
                    return true;
                case Keys.Home: Selection=initial; break;
                case Keys.Tab: edge=(Edge)(((int)edge+((keys & Keys.Shift)!=0 ? 3 : 1))%4); break;
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                    bool horizontal=edge==Edge.Left || edge==Edge.Right;
                    bool horizontalKey=key==Keys.Left || key==Keys.Right;
                    if (horizontal==horizontalKey)
                    {
                        int current=edge==Edge.Left ? Selection.Left : edge==Edge.Right ? Selection.Right :
                            edge==Edge.Top ? Selection.Top : Selection.Bottom;
                        MoveEdge(current+(key==Keys.Left || key==Keys.Up ? -amount : amount));
                    }
                    break;
                default: return base.ProcessCmdKey(ref message,keys);
            }
            Invalidate();
            return true;
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg==0x007e && Visible) DialogResult=DialogResult.Cancel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            RectangleF zone=ScreenSelection();
            using (var pattern=new HatchBrush(HatchStyle.ForwardDiagonal,Theme.Line,Theme.Well))
                g.FillRectangle(pattern,ClientRectangle);
            using (var fill=new SolidBrush(Theme.Selected)) g.FillRectangle(fill,zone);
            using (var border=new Pen(Theme.Accent,2))
            {
                g.DrawRectangle(border,zone.X,zone.Y,Math.Max(0,zone.Width-1),Math.Max(0,zone.Height-1));
                border.Width=4;
                if (edge==Edge.Left || edge==Edge.Right)
                {
                    float x=edge==Edge.Left ? zone.Left : zone.Right-1;
                    g.DrawLine(border,x,zone.Top,x,zone.Bottom);
                }
                else
                {
                    float y=edge==Edge.Top ? zone.Top : zone.Bottom-1;
                    g.DrawLine(border,zone.Left,y,zone.Right,y);
                }
            }

            string help=L.Text("Обведи часть экрана, которую видишь\nTab — выбрать границу\n",
                "Draw a box around the part you can see\nTab — select an edge\n")+KeyboardHint+"\n"+
                L.Text("Enter — продолжить   Esc — выйти","Enter — continue   Esc — exit");
            string dimensions=String.Format("{0} × {1}    X {2}    Y {3}",
                Selection.Width,Selection.Height,Selection.X,Selection.Y);
            using (var font=new Font("Segoe UI",11,FontStyle.Bold))
            using (var brush=new SolidBrush(Theme.Ink))
            using (var backdrop=new SolidBrush(Theme.Canvas))
            {
                var size=g.MeasureString(help+"\n"+dimensions,font);
                float x=Math.Max(6,Math.Min(ClientSize.Width-size.Width-26,pointer.X+22));
                float y=Math.Max(6,Math.Min(ClientSize.Height-size.Height-26,pointer.Y+26));
                g.FillRectangle(backdrop,x,y,size.Width+20,size.Height+14);
                g.DrawString(help+"\n"+dimensions,font,brush,x+10,y+7);
            }
        }
    }
}
