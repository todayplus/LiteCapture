using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LiteCapture
{
    // 이번에 찍은 캡처 목록 (왼쪽)
    class Strip : Control
    {
        public readonly List<Shot> Shots = new List<Shot>();
        public Shot Current;
        public Action<Shot> Pick, Remove;
        int scroll, hot = -1;
        bool hotX;

        public Strip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.FromArgb(240, 242, 244);
        }
        int Cell { get { return Ui.Px(94); } }
        Rectangle CellRect(int i) { return new Rectangle(Ui.Px(10), Ui.Px(8) + i * Cell - scroll, Width - Ui.Px(21), Cell - Ui.Px(8)); }
        Rectangle XRect(int i) { Rectangle r = CellRect(i); return new Rectangle(r.Right - Ui.Px(21), r.Y + Ui.Px(3), Ui.Px(18), Ui.Px(18)); }
        int At(Point p) { for (int i = 0; i < Shots.Count; i++) if (CellRect(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); bool x = h >= 0 && XRect(h).Contains(e.Location); if (h != hot || x != hotX) { hot = h; hotX = x; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i < 0 || e.Button != MouseButtons.Left) return;
            if (XRect(i).Contains(e.Location)) Remove(Shots[i]); else Pick(Shots[i]);
        }
        protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(scroll - e.Delta * Cell / 120); }
        void ScrollTo(int v) { scroll = Math.Max(0, Math.Min(Math.Max(0, Shots.Count * Cell + Ui.Px(16) - Height), v)); Invalidate(); }
        public void Reveal(Shot s) { int i = Shots.IndexOf(s); if (i < 0) return; int t = i * Cell; if (t < scroll) ScrollTo(t); else if (t + Cell + Ui.Px(8) > scroll + Height) ScrollTo(t + Cell + Ui.Px(8) - Height); else ScrollTo(scroll); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (Pen p = new Pen(Ui.Line)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            for (int i = 0; i < Shots.Count; i++)
            {
                Rectangle r = CellRect(i);
                if (r.Bottom < 0 || r.Y > Height) continue;
                bool on = Shots[i] == Current;
                Rectangle t = new Rectangle(r.X, r.Y, r.Width, r.Height - Ui.Px(20));
                Bitmap th = Shots[i].GetThumb(t.Width, t.Height);
                g.DrawImage(th, t.X, t.Y, t.Width, t.Height);
                using (Pen p = new Pen(on ? Ui.Accent : Color.FromArgb(198, 203, 210), on ? 2 * Ui.S : 1)) g.DrawRectangle(p, t);
                Ui.Text(g, Shots[i].Time.ToString("HH:mm:ss"), Ui.Font(11.5, on), on ? Ui.Accent : Ui.Sub, new Rectangle(r.X, t.Bottom + 1, r.Width, Ui.Px(18)), TextFormatFlags.HorizontalCenter);
                if (i == hot)
                {
                    Rectangle x = XRect(i);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (SolidBrush b = new SolidBrush(hotX ? Color.FromArgb(200, 45, 45) : Color.FromArgb(190, 28, 34, 44))) g.FillEllipse(b, x);
                    float q = Ui.Px(5.5);
                    using (Pen p = new Pen(Color.White, 1.5f * Ui.S)) { g.DrawLine(p, x.X + q, x.Y + q, x.Right - q, x.Bottom - q); g.DrawLine(p, x.Right - q, x.Y + q, x.X + q, x.Bottom - q); }
                    g.SmoothingMode = SmoothingMode.None;
                }
            }
        }
    }

    class Editor : Form
    {
        readonly ToolRow top = new ToolRow(), tools = new ToolRow(), opts = new ToolRow(), foot = new ToolRow();
        readonly Strip strip = new Strip();
        public readonly Canvas Canvas = new Canvas();
        readonly Timer noticeTimer = new Timer();
        BarItem info, notice, folder, zoomText;
        string savedPath;
        public Action<CaptureMode> StartCapture;
        public Action OpenSettings;
        public bool ReallyClose;
        public event Action HiddenToTray;

        static readonly object[][] Colors =
        {
            new object[] { "빨강", Color.FromArgb(229, 38, 38) }, new object[] { "파랑", Color.FromArgb(26, 98, 224) }, new object[] { "초록", Color.FromArgb(20, 150, 72) },
            new object[] { "주황", Color.FromArgb(243, 122, 18) }, new object[] { "노랑", Color.FromArgb(250, 204, 21) }, new object[] { "보라", Color.FromArgb(135, 62, 205) },
            new object[] { "검정", Color.FromArgb(20, 22, 26) }, new object[] { "흰색", Color.White }
        };

        public Editor()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = Program.AppName; Icon = Program.Icon;
            KeyPreview = true;
            Ui.S = Native.ScaleOf(Handle);
            StartPosition = FormStartPosition.CenterScreen;
            Canvas.InkColor = Settings.Ink; Canvas.HighColor = Settings.High; Canvas.Tell = Notice; Canvas.InkWidth = Settings.Width; Canvas.FontPx = Settings.FontPx;
            BuildBars();
            strip.Pick = Show; strip.Remove = Drop;
            Canvas.Dock = DockStyle.Fill; strip.Dock = DockStyle.Left; top.Dock = tools.Dock = opts.Dock = DockStyle.Top; foot.Dock = DockStyle.Bottom;
            Controls.Add(Canvas); Controls.Add(strip); Controls.Add(foot); Controls.Add(opts); Controls.Add(tools); Controls.Add(top);
            strip.Visible = false;
            Canvas.Changed += Sync;
            noticeTimer.Interval = 6000;
            noticeTimer.Tick += delegate { noticeTimer.Stop(); notice.Text = ""; savedPath = null; Sync(); };
            Rescale();
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(wa.Width, Math.Max(MinimumSize.Width, Ui.Px(1180))), Math.Min(wa.Height, Ui.Px(780)));
            Sync();
        }

        public static string KeyTip(string t, Keys k) { return k == Keys.None ? t : t + "  (" + Settings.KeyText(k) + ")"; }

        void BuildBars()
        {
            top.RowHeight = 50; tools.RowHeight = 44; opts.RowHeight = 42; foot.RowHeight = 34;
            top.Items.Add(B("region", "영역 캡처", null, delegate { StartCapture(CaptureMode.Region); }, true));
            top.Items.Add(B("doc", "문서 전체", null, delegate { StartCapture(CaptureMode.Document); }, true));
            top.Items.Add(B("screen", "전체 화면", null, delegate { StartCapture(CaptureMode.Screen); }, false));
            BarItem u = B("undo", null, "되돌리기  (Ctrl+Z)", delegate { Canvas.Undo(); }, false); u.Gap = true; u.Enabled = delegate { return Cur != null && Cur.CanUndo; }; top.Items.Add(u);
            BarItem r = B("redo", null, "다시 하기  (Ctrl+Y)", delegate { Canvas.Redo(); }, false); r.Enabled = delegate { return Cur != null && Cur.CanRedo; }; top.Items.Add(r);
            BarItem oc = B("ocr", "글자 인식", "캡처 속 글자를 읽어 복사할 수 있게", delegate { ReadText(); }, false); oc.Right = true; oc.Enabled = delegate { return Cur != null && !reading; }; top.Items.Add(oc);
            BarItem pi = B("pin", "화면에 고정", "늘 위에 떠 있는 창으로 띄워 두고 대조하기", delegate { PinIt(); }, false); pi.Right = true; pi.Enabled = Has; top.Items.Add(pi);
            BarItem c = B("copy", "복사", "표시까지 합쳐 클립보드에 복사  (Ctrl+C)", delegate { Copy(); }, false); c.Right = true; c.Gap = true; c.Enabled = Has; top.Items.Add(c);
            BarItem s = B("save", "저장", "PNG·JPG·PDF로 저장  (Ctrl+S)", delegate { Save(null); }, false); s.Right = true; s.Enabled = Has; top.Items.Add(s);
            BarItem pd = B("pdf", "PDF", "A4 크기로 나눠 PDF로 저장", delegate { Save("pdf"); }, false); pd.Right = true; pd.Enabled = Has; top.Items.Add(pd);
            BarItem g = B("gear", null, "설정", delegate { OpenSettings(); }, false); g.Right = true; g.Gap = true; top.Items.Add(g);

            Tl("select", "선택", "표시를 골라 옮기기·크기 조절  (1)", Tool.Select); Tl("rect", "직사각형", "직사각형  (2) · Shift를 누르면 정사각형", Tool.Rect);
            Tl("ellipse", "타원", "타원  (3)", Tool.Ellipse); Tl("circle", "원", "원  (4)", Tool.Circle); Tl("text", "글자", "글자 넣기  (5) · 넣은 글자는 두 번 클릭해 고침", Tool.Text);
            Tl("arrow", "화살표", "화살표  (6) · Shift를 누르면 반듯하게", Tool.Arrow); Tl("leader", "지시선", "가리킬 곳에서 끌어 놓고 도면부호나 이름 쓰기  (7)", Tool.Leader);
            Tl("number", "번호", "누를 때마다 1, 2, 3…  (8) · 가리킬 곳에서 끌면 선이 달린 번호", Tool.Number); Tl("high", "형광펜", "형광펜  (9)", Tool.Highlight);
            Tl("mosaic", "모자이크", "이름·개인정보 가리기  (0)", Tool.Mosaic); Tl("crop", "자르기", "남길 부분만 남기기", Tool.Crop);
            bool first = false;
            foreach (object[] o in Colors)
            {
                Color k = (Color)o[1];
                BarItem i = new BarItem(); i.Swatch = k; i.Tip = (string)o[0]; i.Gap = first; first = false;
                i.Checked = delegate { return Canvas.CurColor.ToArgb() == k.ToArgb(); };
                i.Click = delegate { SetColor(k); };
                opts.Items.Add(i);
            }
            opts.Items.Add(B("palette", null, "다른 색…", PickColor, false));
            first = true;
            foreach (float w0 in new float[] { 2, 3, 5, 8 })
            {
                float w = w0;
                BarItem i = new BarItem(); i.Dot = w; i.Tip = "선 굵기 " + w; i.Gap = first; first = false;
                i.Checked = delegate { return (Canvas.Selected != null && Canvas.Selected.HasLine ? Canvas.Selected.Width : Canvas.InkWidth) == w; };
                i.Click = delegate { Canvas.SetWidth(w); Settings.Width = w; };
                opts.Items.Add(i);
            }
            BarItem minus = B(null, "가－", "글자 작게", delegate { FontStep(-1); }, false); minus.Gap = true; opts.Items.Add(minus);
            BarItem size = new BarItem(); size.Text = "22"; size.Min = 34; size.Tip = "글자 크기"; opts.Items.Add(size); fontText = size;
            opts.Items.Add(B(null, "가＋", "글자 크게", delegate { FontStep(1); }, false));

            info = new BarItem(); info.Text = ""; foot.Items.Add(info);
            notice = new BarItem(); notice.Text = ""; foot.Items.Add(notice);
            folder = B(null, "폴더 열기", "저장한 폴더 열기", delegate { if (savedPath != null) try { Process.Start("explorer.exe", "/select,\"" + savedPath + "\""); } catch (Exception ex) { Program.Log(ex); } }, false);
            folder.Checked = delegate { return true; };
            BarItem fit = B(null, "폭에 맞춤", "창 너비에 맞춤  (Ctrl+9)", delegate { Canvas.FitWidth(); }, false); fit.Right = true; fit.Enabled = Has;
            BarItem zi = B(null, "＋", "크게  (Ctrl+휠)", delegate { Canvas.StepZoom(1, Mid()); }, false); zi.Right = true; zi.Enabled = Has;
            zoomText = B(null, "100%", "실제 크기로  (Ctrl+0)", delegate { Canvas.SetZoom(1, Mid()); }, false); zoomText.Right = true; zoomText.Min = 58; zoomText.Enabled = Has;
            BarItem zo = B(null, "－", "작게  (Ctrl+휠)", delegate { Canvas.StepZoom(-1, Mid()); }, false); zo.Right = true; zo.Enabled = Has;
            foot.Items.Add(zo); foot.Items.Add(zoomText); foot.Items.Add(zi); foot.Items.Add(fit);
        }
        BarItem fontText;

        static BarItem B(string icon, string text, string tip, Action a, bool primary) { BarItem i = new BarItem(); i.Icon = icon; i.Text = text; i.Tip = tip; i.Click = a; i.Primary = primary; return i; }
        void Tl(string icon, string text, string tip, Tool t) { BarItem i = B(icon, text, tip, delegate { Canvas.Tool = t; }, false); i.Checked = delegate { return Canvas.Tool == t; }; tools.Items.Add(i); }
        Point Mid() { return new Point(Canvas.Width / 2, Canvas.Height / 2); }
        bool Has() { return Cur != null; }
        Shot Cur { get { return Canvas.Shot; } }
        void SetColor(Color c) { Canvas.SetColor(c); Settings.Ink = Canvas.InkColor; Settings.High = Canvas.HighColor; }

        void PickColor()
        {
            using (ColorDialog d = new ColorDialog()) { d.FullOpen = true; d.Color = Canvas.CurColor; if (d.ShowDialog(this) == DialogResult.OK) SetColor(d.Color); }
        }

        void FontStep(int dir)
        {
            float[] a = { 12, 14, 16, 18, 22, 26, 32, 40, 52, 68, 90, 120 };
            float now = CurFont(), v = now;
            if (dir > 0) { foreach (float x in a) if (x > now + 0.5f) { v = x; break; } } else for (int i = a.Length - 1; i >= 0; i--) if (a[i] < now - 0.5f) { v = a[i]; break; }
            Canvas.SetFont(v); Settings.FontPx = v;
        }
        float CurFont() { return Canvas.Selected != null && Canvas.Selected.HasText ? Canvas.Selected.FontPx : Canvas.FontPx; }

        void Rescale()
        {
            top.Rescale(); tools.Rescale(); opts.Rescale(); foot.Rescale(); strip.Width = Ui.Px(124);
            int w = Math.Max(top.NeedWidth(), Math.Max(tools.NeedWidth(), opts.NeedWidth())) + (Width - ClientSize.Width);
            MinimumSize = new Size(Math.Min(w, Screen.FromControl(this).WorkingArea.Width), Ui.Px(420));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0)   // 배율이 다른 모니터로 옮김
            {
                Ui.S = (m.WParam.ToInt64() & 0xFFFF) / 96f;
                Rescale();
                Native.RECT r = (Native.RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                Native.SetWindowPos(Handle, IntPtr.Zero, r.L, r.T, r.R - r.L, r.B - r.T, 0x14);
                Sync();
                return;
            }
            base.WndProc(ref m);
        }

        // 단추 글자·상태 맞추기
        public void Sync()
        {
            top.Items[0].Tip = KeyTip("끌어서 영역 지정, 클릭하면 창 캡처", Settings.KeyRegion); top.Items[1].Tip = KeyTip("스크롤되는 문서 전체를 한 장으로", Settings.KeyDocument); top.Items[2].Tip = KeyTip("마우스가 있는 모니터 전체", Settings.KeyScreen);
            info.Text = Cur == null ? "v" + Program.Version : Cur.Image.Width.ToString("N0") + " × " + Cur.Image.Height.ToString("N0") + " px";
            zoomText.Text = Math.Round(Canvas.Zoom * 100) + "%";
            fontText.Text = Math.Round(CurFont()).ToString();
            foot.Items.Remove(folder); if (savedPath != null) foot.Items.Insert(2, folder);
            foreach (ToolRow t in new ToolRow[] { top, tools, opts, foot }) t.Rescale();
            strip.Invalidate();
            Canvas.Empty = new string[] { "캡처한 그림이 여기에 열립니다", "영역 캡처   " + Settings.KeyText(Settings.KeyRegion), "문서 전체   " + Settings.KeyText(Settings.KeyDocument), "전체 화면   " + Settings.KeyText(Settings.KeyScreen) };
        }

        public void Notice(string t) { notice.Text = t; savedPath = null; noticeTimer.Stop(); noticeTimer.Start(); Sync(); }

        // ---------- 캡처 목록 ----------
        public void Add(Shot s)
        {
            strip.Shots.Insert(0, s);
            // 오래된 것부터 비움 (약 500MB 또는 30장). 표시를 하고 아직 안 내보낸 것은 남김
            long sum = 0; int n = 0;
            foreach (Shot x in strip.Shots.ToArray())
            {
                sum += x.Bytes; n++;
                if (x != s && x != Cur && !x.Touched && (sum > 500L * 1024 * 1024 || n > 30)) { strip.Shots.Remove(x); x.Dispose(); }
            }
            Show(s);
        }
        void Show(Shot s) { strip.Current = s; strip.Visible = strip.Shots.Count > 0; Canvas.Shot = s; strip.Reveal(s); Canvas.Focus(); }
        void Drop(Shot s)
        {
            Canvas.CommitText();
            if (s.Unsaved && MessageBox.Show(this, "고친 뒤 아직 복사하거나 저장하지 않은 캡처입니다. 지울까요?", Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            int i = strip.Shots.IndexOf(s);
            strip.Shots.Remove(s);
            if (Cur == s) Show(strip.Shots.Count == 0 ? null : strip.Shots[Math.Min(i, strip.Shots.Count - 1)]); else strip.Invalidate();
            s.Dispose();
        }
        public int Count { get { return strip.Shots.Count; } }
        public bool Unsaved { get { Canvas.CommitText(); foreach (Shot s in strip.Shots) if (s.Unsaved) return true; return false; } }

        // ---------- 복사·저장 ----------
        public void Copy()
        {
            if (Cur == null) return;
            Canvas.CommitText();
            string err;
            using (Bitmap b = Cur.Flatten()) err = PutClipboard(b);
            if (err == null) { Cur.Touched = false; Notice("클립보드에 복사했습니다"); } else Notice(err);
        }

        public static string PutClipboard(Bitmap b)
        {
            try
            {
                DataObject d = new DataObject();
                d.SetData(DataFormats.Bitmap, true, b);
                Clipboard.SetDataObject(d, true, 6, 80);
                return null;
            }
            catch (Exception ex)
            {
                Program.Log(ex);
                return (long)b.Width * b.Height > 60000000L ? "그림이 너무 커서 복사하지 못했습니다. 저장을 이용해 주세요" : "복사하지 못했습니다. 다른 프로그램이 클립보드를 쓰는 중입니다";
            }
        }

        // ---------- 글자 인식·고정 ----------
        bool reading;
        void ReadText()
        {
            if (Cur == null || reading) return;
            Canvas.CommitText();
            reading = true;
            Notice("글자를 읽는 중…"); noticeTimer.Stop();
            Bitmap b = Cur.Flatten(true);        // 모자이크로 가린 곳은 읽지 않음
            System.Threading.SynchronizationContext ui = System.Threading.SynchronizationContext.Current;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string t = null; Exception err = null;
                try { t = Ocr.Read(b); } catch (Exception ex) { err = ex; }
                b.Dispose();
                ui.Post(delegate
                {
                    reading = false;
                    if (IsDisposed) return;
                    if (err != null)
                    {
                        Notice("");
                        if (!(err is NoOcrException)) Program.Log(err);
                        MessageBox.Show(this, (err is NoOcrException ? "" : "글자를 읽지 못했습니다.\n\n") + err.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    if (t.Length == 0) { Notice("읽을 글자를 찾지 못했습니다"); return; }
                    Notice("글자를 읽었습니다");
                    OcrForm f = new OcrForm(t); f.FormClosed += delegate { f.Dispose(); }; f.Show(this);
                }, null);
            });
        }

        void PinIt() { if (Cur == null) return; Canvas.CommitText(); new Pin(Cur.Flatten()).Show(); Notice("화면에 고정했습니다 · 두 번 클릭하면 닫힙니다"); }

        public void Save(string ext)
        {
            if (Cur == null) return;
            Canvas.CommitText();
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "PNG 그림 (*.png)|*.png|JPG 그림 (*.jpg)|*.jpg|PDF 문서, A4로 나눔 (*.pdf)|*.pdf";
                string want = ext ?? Settings.SaveExt;
                d.FilterIndex = want == "pdf" ? 3 : want == "jpg" ? 2 : 1;
                d.FileName = "캡처_" + Cur.Time.ToString("yyyy-MM-dd_HHmmss");
                d.InitialDirectory = Directory.Exists(Settings.SaveDir) ? Settings.SaveDir : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    int pages = 0;
                    using (Bitmap b = Cur.Flatten())
                        if (Path.GetExtension(d.FileName).ToLowerInvariant() == ".pdf") pages = Pdf.Save(b, d.FileName, Path.GetFileNameWithoutExtension(d.FileName)); else WriteImage(b, d.FileName);
                    Cur.Touched = false;
                    Settings.SaveDir = Path.GetDirectoryName(d.FileName); if (ext == null) Settings.SaveExt = d.FilterIndex == 3 ? "pdf" : d.FilterIndex == 2 ? "jpg" : "png"; Settings.Save();
                    Notice("저장했습니다: " + Path.GetFileName(d.FileName) + (pages > 0 ? " (" + pages + "쪽)" : "")); savedPath = d.FileName; Sync();
                }
                catch (Exception ex) { Program.Log(ex); MessageBox.Show(this, "저장하지 못했습니다.\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        public static void WriteImage(Bitmap b, string path)
        {
            string e = Path.GetExtension(path).ToLowerInvariant();
            if (e != ".jpg" && e != ".jpeg") { b.Save(path, ImageFormat.Png); return; }
            using (FileStream f = File.Create(path)) WriteJpeg(b, f, 93L);
        }

        public static void WriteJpeg(Bitmap b, Stream to, long quality)
        {
            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                if (c.FormatID == ImageFormat.Jpeg.Guid)
                {
                    using (EncoderParameters p = new EncoderParameters(1)) { p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality); b.Save(to, c, p); }
                    return;
                }
            b.Save(to, ImageFormat.Jpeg);
        }

        // ---------- 키 ----------
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (Canvas.Editing)
            {
                if (k == (Keys.Control | Keys.S)) { Save(null); return true; }
                return base.ProcessCmdKey(ref m, k);
            }
            switch (k)
            {
                case Keys.Control | Keys.Z: Canvas.Undo(); return true;
                case Keys.Control | Keys.Y: case Keys.Control | Keys.Shift | Keys.Z: Canvas.Redo(); return true;
                case Keys.Control | Keys.C: Copy(); return true;
                case Keys.Control | Keys.S: Save(null); return true;
                case Keys.Control | Keys.D0: Canvas.SetZoom(1, Mid()); return true;
                case Keys.Control | Keys.D9: Canvas.FitWidth(); return true;
                case Keys.Control | Keys.Oemplus: case Keys.Control | Keys.Add: Canvas.StepZoom(1, Mid()); return true;
                case Keys.Control | Keys.OemMinus: case Keys.Control | Keys.Subtract: Canvas.StepZoom(-1, Mid()); return true;
                case Keys.Delete: Canvas.DeleteSelected(); return true;
                case Keys.Escape: Canvas.ClearSelection(); return true;
                case Keys.D1: case Keys.NumPad1: Canvas.Tool = Tool.Select; return true;
                case Keys.D2: case Keys.NumPad2: Canvas.Tool = Tool.Rect; return true;
                case Keys.D3: case Keys.NumPad3: Canvas.Tool = Tool.Ellipse; return true;
                case Keys.D4: case Keys.NumPad4: Canvas.Tool = Tool.Circle; return true;
                case Keys.D5: case Keys.NumPad5: Canvas.Tool = Tool.Text; return true;
                case Keys.D6: case Keys.NumPad6: Canvas.Tool = Tool.Arrow; return true;
                case Keys.D7: case Keys.NumPad7: Canvas.Tool = Tool.Leader; return true;
                case Keys.D8: case Keys.NumPad8: Canvas.Tool = Tool.Number; return true;
                case Keys.D9: case Keys.NumPad9: Canvas.Tool = Tool.Highlight; return true;
                case Keys.D0: case Keys.NumPad0: Canvas.Tool = Tool.Mosaic; return true;
                case Keys.Enter: if (Canvas.Cropping) { Canvas.ApplyCrop(); return true; } break;
                case Keys.Left: Canvas.Nudge(-1, 0); return true;
                case Keys.Right: Canvas.Nudge(1, 0); return true;
                case Keys.Up: Canvas.Nudge(0, -1); return true;
                case Keys.Down: Canvas.Nudge(0, 1); return true;
            }
            return base.ProcessCmdKey(ref m, k);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            Canvas.CommitText();
            Settings.Save();
            if (!ReallyClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); if (HiddenToTray != null) HiddenToTray(); return; }
            base.OnFormClosing(e);
        }
    }
}
