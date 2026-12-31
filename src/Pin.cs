using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LiteCapture
{
    // 화면에 붙여 두는 캡처. 늘 위에 보이고, 끌어서 옮김
    class Pin : Form
    {
        static readonly List<Pin> all = new List<Pin>();
        readonly Bitmap img;
        double zoom = 1;
        int scroll;
        Point from; bool moving;
        readonly ToolTip tip = new ToolTip();

        public Pin(Bitmap b)
        {
            img = b;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; KeyPreview = true;
            StartPosition = FormStartPosition.Manual; Text = "고정한 캡처"; Icon = Program.Icon;
            BackColor = Color.White; Cursor = Cursors.SizeAll;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Rectangle wa = Screen.FromPoint(Cursor_()).WorkingArea;
            zoom = Math.Min(1, wa.Width * 0.6 / img.Width);
            Size = Fit(wa);
            int n = all.Count % 6;
            Location = new Point(wa.Right - Width - Ui.Px(30) - n * Ui.Px(26), wa.Y + Ui.Px(40) + n * Ui.Px(26));
            ContextMenuStrip m = new ContextMenuStrip();
            Add(m, "복사", delegate { Editor.PutClipboard(img); });
            Add(m, "실제 크기", delegate { SetZoom(1); });
            m.Items.Add(new ToolStripSeparator());
            foreach (int p0 in new int[] { 100, 80, 60, 40 }) { int p = p0; Add(m, "진하기 " + p + "%", delegate { Opacity = p / 100.0; }); }
            m.Items.Add(new ToolStripSeparator());
            Add(m, "닫기  (두 번 클릭)", Close);
            Add(m, "고정한 캡처 모두 닫기", CloseAll);
            ContextMenuStrip = m;
            tip.SetToolTip(this, "끌어서 옮기기 · 휠로 크기(긴 그림은 스크롤, Ctrl+휠로 크기) · 두 번 클릭하면 닫기 · 오른쪽 클릭 메뉴");
            all.Add(this);
        }
        static Point Cursor_() { return System.Windows.Forms.Cursor.Position; }
        static void Add(ContextMenuStrip m, string t, Action a) { ToolStripMenuItem i = new ToolStripMenuItem(t); i.Click += delegate { a(); }; m.Items.Add(i); }

        public static int Count { get { return all.Count; } }
        public static void CloseAll() { foreach (Pin p in all.ToArray()) p.Close(); }
        public static void ShowAll(bool on) { foreach (Pin p in all.ToArray()) p.Visible = on; }

        // 화면보다 긴 그림은 창 높이를 줄이고 스크롤
        Size Fit(Rectangle wa) { return new Size(Math.Max(24, (int)(img.Width * zoom)) + 2, Math.Max(24, Math.Min((int)(wa.Height * 0.8), (int)(img.Height * zoom))) + 2); }
        int MaxScroll { get { return Math.Max(0, (int)(img.Height * zoom) - (Height - 2)); } }

        void SetZoom(double z)
        {
            double at = (scroll + Height / 2.0) / zoom;
            zoom = Math.Max(0.1, Math.Min(5, z));
            Point mid = new Point(Left + Width / 2, Top);
            Size s = Fit(Screen.FromControl(this).WorkingArea);
            Bounds = new Rectangle(mid.X - s.Width / 2, mid.Y, s.Width, s.Height);
            scroll = Math.Max(0, Math.Min(MaxScroll, (int)(at * zoom - Height / 2.0)));
            Invalidate();
        }

        protected override CreateParams CreateParams { get { CreateParams c = base.CreateParams; c.ClassStyle |= 0x20000; c.ExStyle |= 0x80; return c; } }   // 그림자, Alt+Tab 목록에서 뺌
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { moving = true; from = e.Location; } }
        protected override void OnMouseMove(MouseEventArgs e) { if (moving) Location = new Point(Left + e.X - from.X, Top + e.Y - from.Y); }
        protected override void OnMouseUp(MouseEventArgs e) { moving = false; }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Close(); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (MaxScroll > 0 && (ModifierKeys & Keys.Control) == 0) { scroll = Math.Max(0, Math.Min(MaxScroll, scroll - e.Delta * Ui.Px(90) / 120)); Invalidate(); }
            else SetZoom(zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12));
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); else if (e.Control && e.KeyCode == Keys.C) Editor.PutClipboard(img); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x02E0) return; base.WndProc(ref m); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = Math.Abs(zoom - 1) < 0.001 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            RectangleF src = new RectangleF(0, (float)(scroll / zoom), img.Width, (float)((Height - 2) / zoom));
            g.DrawImage(img, new RectangleF(1, 1, Width - 2, Height - 2), src, GraphicsUnit.Pixel);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            if (MaxScroll > 0)
            {
                float h = Height - 8, t = Math.Max(20, h * (Height - 2) / (float)(img.Height * zoom));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, Ui.Accent))) g.FillRectangle(b, Width - Ui.Px(6), 4 + (h - t) * scroll / MaxScroll, Ui.Px(3), t);
            }
            using (Pen p = new Pen(Ui.Accent)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }

        protected override void Dispose(bool d) { if (d) { all.Remove(this); img.Dispose(); tip.Dispose(); } base.Dispose(d); }
    }
}
