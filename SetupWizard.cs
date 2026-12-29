using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RightPanel
{
    internal sealed class SetupWizard : Form
    {
        private enum Page { Area, Review, Trial, Finished }

        private readonly Display display;
        private readonly MonitorPreview diagram;
        private readonly Label step = Theme.Label("",Theme.Accent,9);
        private readonly Label title = Theme.Label("",Theme.Ink,20);
        private readonly Label detail = Theme.Label("",Theme.Muted,10);
        private readonly Label summary = Theme.Label("",Theme.Ink,10);
        private readonly MaterialButton reset = Theme.Button("",ButtonStyle.Text);
        private readonly MaterialButton back = Theme.Button("",ButtonStyle.Outlined);
        private readonly MaterialButton next = Theme.Button("",ButtonStyle.Filled);
        private readonly Timer timer = new Timer { Interval = 200 };
        private Page page;
        private bool busy, confirmSent, cancelling, trialVisible;
        private string status = "";
        private string result = "";

        internal Rectangle SelectedRegion { get { return diagram.RegionPixels; } }
        internal int RefreshRate { get; private set; }
        internal bool Applied { get; private set; }

        internal SetupWizard(Display display, Rectangle initial)
        {
            this.display = display;
            RefreshRate = (int)Math.Round(display.Hz);
            Text = L.Text("Мастер настройки RightPanel","RightPanel setup wizard")+" · "+display.Caption;
            BackColor = Theme.Canvas;
            ForeColor = Theme.Ink;
            Font = new Font("Segoe UI",10);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96,96);
            ClientSize = new Size(580,465);
            MinimumSize = new Size(465,385);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;

            var layout = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=1, RowCount=6, Padding=new Padding(20,12,20,12) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            foreach (float height in new float[] {24,48,63,-1,41,52})
                layout.RowStyles.Add(height < 0 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,height));
            Controls.Add(layout);

            title.Font = new Font("Segoe UI",20,FontStyle.Bold);
            layout.Controls.Add(step,0,0);
            layout.Controls.Add(title,0,1);
            layout.Controls.Add(detail,0,2);
            var card = new MaterialCard { Dock=DockStyle.Fill, ColumnCount=1, RowCount=1, Padding=new Padding(10) };
            card.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            diagram = new MonitorPreview {
                PanelWidth=display.SignalWidth, PanelHeight=display.SignalHeight, RegionPixels=initial,
                AccessibleName=L.Text("Границы видимой части экрана","Visible part of display")
            };
            diagram.Edited += delegate(Rectangle region) { diagram.RegionPixels = region; Render(); };
            card.Controls.Add(diagram,0,0);
            layout.Controls.Add(card,0,3);
            layout.Controls.Add(summary,0,4);

            var actions = new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=3, RowCount=1, Margin=Padding.Empty };
            actions.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            foreach (float width in new float[] {32,30,38}) actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,width));
            actions.Controls.Add(reset,0,0);
            actions.Controls.Add(back,1,0);
            actions.Controls.Add(next,2,0);
            layout.Controls.Add(actions,0,5);
            reset.Text = L.Text("Разметка на экране","Calibrate full screen");
            reset.Click += delegate { Calibrate(); };
            back.Click += Back;
            next.Click += Next;
            timer.Tick += delegate { ReadTrial(); };
            Shown += delegate {
                CenterOnDesktop();
                if (FullscreenCalibration.CanMap(display)) BeginInvoke(new Action(Calibrate));
            };
            Render();
        }

        internal static Screen ScreenFor(Display display)
        {
            return Array.Find(Screen.AllScreens,s=>StringComparer.OrdinalIgnoreCase.Equals(s.DeviceName,display.Device));
        }

        private void Calibrate()
        {
            if (!FullscreenCalibration.CanMap(display) || page != Page.Area) return;
            Screen screen;
            try {
                Display current=Ccd.SelectedDisplay(display.TargetPath);
                screen=ScreenFor(current);
                if(screen==null || !FullscreenCalibration.CanMap(current) ||
                    current.SignalWidth!=display.SignalWidth || current.SignalHeight!=display.SignalHeight)
                    throw new InvalidOperationException(L.Text("Режим изменился. Откройте мастер заново.","Display mode changed. Reopen the wizard."));
            } catch(Exception ex) {
                MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return;
            }
            using (var calibration=new FullscreenCalibration(new Size(display.SignalWidth,display.SignalHeight),
                SelectedRegion,screen))
            {
                if (calibration.ShowDialog(this) == DialogResult.OK)
                {
                    diagram.RegionPixels=calibration.Selection;
                    if (SelectedRegion.Width!=display.SignalWidth || SelectedRegion.Height!=display.SignalHeight)
                    {
                        page=Page.Review;
                        PlaceReviewInSelection(screen);
                    }
                }
            }
            Render();
        }

        private void PlaceReviewInSelection(Screen screen)
        {
            Rectangle bounds=screen.Bounds, working=screen.WorkingArea;
            Rectangle area=SelectedRegion;
            int x=bounds.Left+(int)Math.Round((area.Left+area.Width/2d)*bounds.Width/display.SignalWidth)-Width/2;
            int y=bounds.Top+(int)Math.Round((area.Top+area.Height/2d)*bounds.Height/display.SignalHeight)-Height/2;
            Location=new Point(Math.Max(working.Left,Math.Min(working.Right-Width,x)),
                Math.Max(working.Top,Math.Min(working.Bottom-Height,y)));
        }

        private void Render()
        {
            int number = page == Page.Area ? 1 : page == Page.Review ? 2 : 3;
            step.Text = String.Format(L.Text("НАСТРОЙКА  ·  ШАГ {0} ИЗ 3","SETUP  ·  STEP {0} OF 3"),number);
            diagram.Enabled = page == Page.Area;
            diagram.Invalidate();
            reset.Visible = page == Page.Area && FullscreenCalibration.CanMap(display);
            back.Visible = page != Page.Finished;
            back.Enabled = !busy && !cancelling && !confirmSent;
            next.Enabled = !busy;
            Rectangle region = SelectedRegion;
            summary.Text = String.Format(L.Text("{0} × {1}  ·  X: {2}  ·  Y: {3}  ·  {4} Гц",
                "{0} × {1}  ·  X: {2}  ·  Y: {3}  ·  {4} Hz"),
                region.Width,region.Height,region.X,region.Y,RefreshRate);

            switch (page)
            {
                case Page.Area:
                    title.Text = L.Text("Где видно изображение?","Where can you see the picture?");
                    detail.Text = (FullscreenCalibration.CanMap(display)
                        ? L.Text("Перетащите границы на схеме или откройте полноэкранную разметку.",
                            "Drag the edges in the diagram or open full-screen calibration.")
                        : L.Text("Рабочий стол уже смещён. Для разметки на весь экран восстановите исходный режим.",
                            "The desktop is already shifted. Restore the original mode before full-screen calibration."))+
                        Environment.NewLine+L.Text("Сдвиг окна · ","Move window · ")+FullscreenCalibration.KeyboardHint;
                    back.Text = L.Text("Закрыть","Close");
                    next.Text = L.Text("Далее","Next");
                    next.Enabled = region.Width != display.SignalWidth || region.Height != display.SignalHeight;
                    break;
                case Page.Review:
                    title.Text = L.Text("Проверка режима","Test the display mode");
                    detail.Text = L.Text("Если изображение видно, подтвердите его за 15 секунд. Если ничего не нажать, RightPanel попробует восстановить прежний режим.",
                        "If you can see the picture, confirm within 15 seconds. If you do nothing, RightPanel will try to restore the previous mode.");
                    back.Text = L.Text("Назад","Back");
                    next.Text = L.Text("Начать проверку","Start test");
                    break;
                case Page.Trial:
                    title.Text = L.Text("Видно изображение?","Can you see the picture?");
                    detail.Text = L.Text("Подтверждайте только если выбранная область целиком видна. При потере изображения дождитесь отката.",
                        "Confirm only if you can see the whole selected area. If the picture is lost, wait for the rollback.");
                    back.Text = L.Text("Отменить проверку","Cancel test");
                    next.Text = L.Text("Да, оставить","Yes, keep it");
                    next.Enabled = !busy && !cancelling && !confirmSent && Engine.IsConfirmable(status);
                    summary.Text = cancelling ? L.Text("Запрошен откат…","Rollback requested…") :
                        confirmSent ? L.Text("Сохранение режима…","Saving mode…") :
                        status.Length == 0 ? L.Text("Подготовка пробного режима…","Preparing trial mode…") : Engine.LocalizeTrialStatus(status);
                    break;
                case Page.Finished:
                    step.Text = L.Text("РЕЗУЛЬТАТ НАСТРОЙКИ","SETUP RESULT");
                    title.Text = Applied ? L.Text("Режим сохранён","Mode saved") : L.Text("Проверка завершена","Test finished");
                    detail.Text = result;
                    next.Text = L.Text("Готово","Done");
                    break;
            }
        }

        private async void Next(object sender, EventArgs e)
        {
            switch (page)
            {
                case Page.Area:
                    page = Page.Review;
                    break;
                case Page.Review:
                    page = Page.Trial;
                    Rectangle area = SelectedRegion;
                    if (await Run(delegate {
                        Engine.StartTrial(display.TargetPath,area.X,area.Y,area.Width,area.Height,RefreshRate,display.SignalWidth,display.SignalHeight);
                    })) {
                        timer.Start();
                        ReadTrial();
                    }
                    else page = Page.Review;
                    break;
                case Page.Trial:
                    confirmSent = await Run(Engine.Confirm);
                    ReadTrial();
                    break;
                case Page.Finished:
                    Close();
                    return;
            }
            Render();
        }

        private async void Back(object sender, EventArgs e)
        {
            if (page == Page.Trial)
            {
                cancelling = await Run(Engine.Restore);
                ReadTrial();
            }
            else if (page == Page.Review) page = Page.Area;
            else Close();
            if (!IsDisposed) Render();
        }

        private async Task<bool> Run(Action command)
        {
            busy = true;
            Render();
            try { await Task.Run(command); return true; }
            catch (Exception ex) {
                MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return false;
            }
            finally { busy = false; }
        }

        private void ReadTrial()
        {
            if (busy || page != Page.Trial) return;
            status = Engine.TrialStatus();
            if (status.Length == 0)
            {
                timer.Stop();
                string error = Engine.TrialError();
                Applied = confirmSent && error.Length == 0 && Engine.HasSavedConfiguration();
                result = error.Length != 0 ? error.Split(new[] { '\r','\n' },StringSplitOptions.RemoveEmptyEntries)[0] :
                    Applied ? L.Text("Выбранная область используется на рабочем столе.","The desktop now uses the selected area.") :
                    L.Text("Пробный режим завершён. Исходные параметры восстановлены.","The trial ended. The original display settings were restored.");
                page = Page.Finished;
                CenterOnDesktop();
            }
            else if (!trialVisible && Engine.IsConfirmable(status))
            {
                trialVisible = true;
                CenterOnDesktop();
            }
            Render();
        }

        private void CenterOnDesktop()
        {
            Screen screen=null;
            try { screen=ScreenFor(Ccd.SelectedDisplay(display.TargetPath)); }
            catch(Exception ex) { DiagnosticLog.Failure("Wizard monitor unavailable",ex); }
            var bounds = (screen ?? Screen.FromControl(this)).WorkingArea;
            Location = new Point(bounds.Left+Math.Max(0,(bounds.Width-Width)/2),bounds.Top+Math.Max(0,(bounds.Height-Height)/2));
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            var position = Location;
            int amount = FullscreenCalibration.KeyboardStep(keyData);
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: position.X -= amount; break;
                case Keys.Right: position.X += amount; break;
                case Keys.Up: position.Y -= amount; break;
                case Keys.Down: position.Y += amount; break;
                default: return base.ProcessCmdKey(ref message,keyData);
            }
            Rectangle bounds = SystemInformation.VirtualScreen;
            position.X = Math.Max(bounds.Left-Width+80,Math.Min(bounds.Right-80,position.X));
            position.Y = Math.Max(bounds.Top,Math.Min(bounds.Bottom-80,position.Y));
            Location = position;
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && (busy || page == Page.Trial))
            {
                e.Cancel = true;
                if (!busy && !cancelling && !confirmSent) Back(this,EventArgs.Empty);
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
