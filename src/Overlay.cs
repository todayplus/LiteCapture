using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace LiteCapture
{
    enum CaptureMode { Region, Document, Screen }

    // 화면을 멈춰 두고 영역을 고르는 창 (모든 모니터를 덮음)
    class Overlay : Form
    {
        readonly Bitmap shot, dim;
        readonly Rectangle screen;
        readonly CaptureMode mode;
        readonly List<Native.Win> wins;
        readonly float s;
        Rectangle hover, sel;           // 창 안 좌표
        Point start, mouse;
        bool pressed, dragging;
        Rectangle lastDirty;
        public Rectangle Picked;        // 화면 좌표

        public Overlay(Bitmap frozen, Rectangle virtualScreen, CaptureMode m)
        {
            shot = frozen; screen = virtualScreen; mode = m;
            wins = Native.TopWindows();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false; TopMost = true; KeyPreview = true;
            Bounds = screen;
            Cursor = Cursors.Cross;
            Text = "캡처할 영역 고르기";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            dim = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dim))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(105, 12, 18, 28)))
            {
                g.DrawImage(shot, new Rectangle(0, 0, shot.Width, shot.Height), 0, 0, shot.Width, shot.Height, GraphicsUnit.Pixel);
                g.FillRectangle(b, 0, 0, shot.Width, shot.Height);
            }
            s = Ui.S;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = screen;
            if (Native.IsWindows) Native.SetForegroundWindow(Handle);
            Activate();
            mouse = PointToClient(Cursor.Position);
            FindHover();
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0) return;   // WM_DPICHANGED: 모니터 배율이 달라도 크기를 바꾸지 않음
            base.WndProc(ref m);
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Cancel(); }
        void Cancel() { DialogResult = DialogResult.Cancel; Close(); }

        void FindHover()
        {
            Point p = new Point(mouse.X + screen.X, mouse.Y + screen.Y);
            Rectangle r = Rectangle.Empty;
            foreach (Native.Win w in wins)
                if (w.R.Contains(p))
                {
                    r = mode == CaptureMode.Document ? Native.ContentAt(w, p, 160, 120) : w.R;
                    break;
                }
            r.Intersect(screen);
            if (!r.IsEmpty) r.Offset(-screen.X, -screen.Y);
            hover = r;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { if (dragging) { pressed = dragging = false; sel = Rectangle.Empty; Invalidate(); } else Cancel(); return; }
            if (e.Button != MouseButtons.Left) return;
            pressed = true; start = mouse = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.Location;
            if (pressed)
            {
                if (!dragging && (Math.Abs(mouse.X - start.X) > 5 * s || Math.Abs(mouse.Y - start.Y) > 5 * s)) { dragging = true; Invalidate(); }
                sel = Rectangle.FromLTRB(Math.Min(start.X, mouse.X), Math.Min(start.Y, mouse.Y), Math.Max(start.X, mouse.X), Math.Max(start.Y, mouse.Y));
                sel.Intersect(new Rectangle(0, 0, screen.Width, screen.Height));
            }
            else FindHover();
            // 바뀐 곳만 다시 그림 (큰 화면에서도 가볍게)
            Rectangle now = Dirty();
            if (!lastDirty.IsEmpty) Invalidate(lastDirty);
            if (!now.IsEmpty) Invalidate(now);
            lastDirty = now;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !pressed) return;
            pressed = false;
            Rectangle r = dragging ? sel : hover;
            dragging = false;
            if (r.Width < 3 || r.Height < 3) { sel = Rectangle.Empty; Invalidate(); return; }
            r.Offset(screen.X, screen.Y);
            Picked = r;
            DialogResult = DialogResult.OK;
            Close();
        }

        Rectangle Dirty()
        {
            Rectangle r = dragging ? sel : hover;
            r.Inflate((int)(6 * s), (int)(6 * s));
            r = Rectangle.Union(r, LensRect());
            Rectangle l = LabelRect(dragging ? sel : hover, new Size((int)(260 * s), (int)(28 * s)));
            l.Inflate(4, 4);
            return Rectangle.Intersect(Rectangle.Union(r, l), new Rectangle(0, 0, screen.Width, screen.Height));
        }

        Rectangle LensRect()
        {
            int w = (int)(118 * s), gap = (int)(22 * s);
            int x = mouse.X + gap, y = mouse.Y + gap;
            Rectangle mon = MonitorOf(mouse);
            if (x + w > mon.Right) x = mouse.X - gap - w;
            if (y + w > mon.Bottom) y = mouse.Y - gap - w;
            return new Rectangle(x, y, w, w);
        }

        Rectangle MonitorOf(Point p)
        {
            foreach (Screen c in Screen.AllScreens)
            {
                Rectangle b = c.Bounds; b.Offset(-screen.X, -screen.Y);
                if (b.Contains(p)) return b;
            }
            return new Rectangle(0, 0, screen.Width, screen.Height);
        }

        Rectangle LabelRect(Rectangle r, Size z)
        {
            int y = r.Y - z.Height - (int)(5 * s);
            if (y < 0) y = Math.Min(r.Y + (int)(6 * s), screen.Height - z.Height);
            return new Rectangle(Math.Max(0, Math.Min(r.X, screen.Width - z.Width)), y, z.Width, z.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = CompositingMode.SourceCopy;
            Rectangle c = Rectangle.Intersect(e.ClipRectangle, new Rectangle(0, 0, shot.Width, shot.Height));
            if (c.IsEmpty) return;
            g.DrawImage(dim, c, c, GraphicsUnit.Pixel);
            Rectangle r = dragging ? sel : hover;
            Rectangle lit = Rectangle.Intersect(r, c);
            if (!lit.IsEmpty) g.DrawImage(shot, lit, lit, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            if (r.Width > 0 && r.Height > 0)
            {
                float w = dragging ? Math.Max(1, (float)Math.Round(1.5 * s)) : 3 * s;
                using (Pen p = new Pen(Color.FromArgb(24, 198, 184), w)) g.DrawRectangle(p, r.X - w / 2, r.Y - w / 2, r.Width + w, r.Height + w);
                string t = r.Width.ToString("N0") + " × " + r.Height.ToString("N0") + (dragging ? "" : mode == CaptureMode.Document ? "  클릭: 이 문서 전체" : "  클릭: 이 창");
                Font f = Ui.Font(13, true);
                Rectangle l = LabelRect(r, new Size(TextRenderer.MeasureText(t, f).Width + (int)(10 * s), (int)(26 * s)));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Ui.Fill(g, Color.FromArgb(16, 24, 34), l, 8 * s);
                Ui.Text(g, t, f, Color.White, l, TextFormatFlags.HorizontalCenter);
                g.SmoothingMode = SmoothingMode.None;
            }
            if (!dragging) Hint(g);
            Lens(g);
        }

        void Hint(Graphics g)
        {
            string t = mode == CaptureMode.Document
                ? "문서 전체 캡처 — 문서 본문을 클릭하거나, 스크롤되는 부분을 끌어서 지정하세요 · Esc 취소"
                : "영역 캡처 — 끌어서 영역 지정 · 클릭하면 그 창만 캡처 · Esc 취소";
            Font f = Ui.Font(14, false);
            foreach (Screen c in Screen.AllScreens)
            {
                if (!c.Primary) continue;
                Rectangle m = c.Bounds; m.Offset(-screen.X, -screen.Y);
                int w = TextRenderer.MeasureText(t, f).Width + (int)(34 * s), h = (int)(38 * s);
                Rectangle r = new Rectangle(m.X + (m.Width - w) / 2, m.Y + (int)(26 * s), w, h);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Ui.Fill(g, Color.FromArgb(16, 24, 34), r, h);
                Ui.Text(g, t, f, Color.White, r, TextFormatFlags.HorizontalCenter);
                g.SmoothingMode = SmoothingMode.None;
            }
        }

        // 마우스 둘레를 6배로 보여 주는 돋보기
        void Lens(Graphics g)
        {
            Rectangle r = LensRect();
            const int n = 19;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.FillRectangle(Brushes.Black, r);
            g.DrawImage(shot, r, new Rectangle(mouse.X - n / 2, mouse.Y - n / 2, n, n), GraphicsUnit.Pixel);
            float q = (float)r.Width / n;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            using (Pen p = new Pen(Color.FromArgb(230, 24, 198, 184), 1))
            {
                g.DrawRectangle(p, r.X + q * (n / 2), r.Y + q * (n / 2), q, q);
                g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            }
        }

        protected override void Dispose(bool d) { if (d) dim.Dispose(); base.Dispose(d); }
    }

    // 문서 전체 캡처 중에 보이는 작은 안내. 클릭은 통과하고 캡처에는 찍히지 않음
    class Progress : Form
    {
        string text = "맨 위로 올리는 중…";
        public Progress(Rectangle region)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(16, 24, 34);
            Size = new Size(Ui.Px(330), Ui.Px(40));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            // 캡처 영역 밖에 놓을 자리를 먼저 찾고, 없으면 영역 위쪽 가운데
            Rectangle m = Screen.FromRectangle(region).WorkingArea;
            int x = Math.Max(m.X, Math.Min(m.Right - Width, region.X + (region.Width - Width) / 2)), gap = Ui.Px(8);
            if (region.Y - Height - gap >= m.Y) Location = new Point(x, region.Y - Height - gap);
            else if (region.Bottom + Height + gap <= m.Bottom) Location = new Point(x, region.Bottom + gap);
            else { Location = new Point(x, m.Y + gap); Inside = true; }
        }
        public readonly bool Inside;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x20 | 0x80000 | 0x80; return c; } }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Opacity = 0.96;
        }
        // 캡처에 안 찍히게 하지 못하는 옛 윈도우에서는 영역과 겹치면 보이지 않게
        public void Protect()
        {
            bool ok = false;
            try { ok = Native.IsWindows && Native.SetWindowDisplayAffinity(Handle, 0x11); } catch { }
            if (!ok && Inside) Visible = false;
        }
        public void Set(string t) { text = t; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e) { Ui.Text(e.Graphics, text, Ui.Font(14, false), Color.White, ClientRectangle, TextFormatFlags.HorizontalCenter); }
    }
}
