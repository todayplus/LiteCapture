using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LiteCapture
{
    // 색·글꼴·배율
    static class Ui
    {
        public static float S = 1f;
        public static readonly Color Ink = Color.FromArgb(28, 34, 44), Sub = Color.FromArgb(98, 107, 120),
            Line = Color.FromArgb(221, 225, 230), Bar = Color.FromArgb(250, 250, 251), Desk = Color.FromArgb(214, 218, 224),
            Accent = Color.FromArgb(11, 117, 110), AccentSoft = Color.FromArgb(221, 241, 238), Hover = Color.FromArgb(236, 239, 242);
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static string family;

        public static int Px(double v) { return (int)Math.Round(v * S); }

        public static string Family
        {
            get
            {
                if (family != null) return family;
                foreach (string n in new string[] { "맑은 고딕", "Malgun Gothic", "NanumGothic", "NanumSquareRound" })
                    try { using (FontFamily f = new FontFamily(n)) { family = n; return n; } } catch { }
                return family = FontFamily.GenericSansSerif.Name;
            }
        }

        public static Font Font(double px, bool bold)
        {
            string k = Math.Round(px * S * 4) + (bold ? "b" : "");
            Font f;
            if (!fonts.TryGetValue(k, out f)) fonts[k] = f = new Font(Family, (float)(px * S), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }

        public static GraphicsPath Round(RectangleF r, float d)
        {
            GraphicsPath p = new GraphicsPath();
            d = Math.Max(1, Math.Min(d, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, Color c, RectangleF r, float d)
        {
            using (GraphicsPath p = Round(r, d)) using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void Text(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags fl)
        {
            TextRenderer.DrawText(g, s, f, r, c, fl | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        }

        public static int TextWidth(string s, Font f) { return TextRenderer.MeasureText(s, f, new Size(4000, 100), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width; }
    }

    class BarItem
    {
        public string Icon, Text, Tip;
        public Color Swatch = Color.Empty;
        public float Dot;                    // 굵기 단추의 점 크기
        public bool Gap, Right, Primary;
        public Func<bool> Checked, Enabled;
        public Action Click;
        public Rectangle R;
        public int Min;
    }

    // 직접 그리는 가벼운 도구 줄
    class ToolRow : Control
    {
        public readonly List<BarItem> Items = new List<BarItem>();
        readonly ToolTip tip = new ToolTip();
        BarItem hot, down;
        public int RowHeight = 44;

        public ToolRow()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Ui.Bar;
            tip.InitialDelay = 350;
        }

        public void Rescale() { Height = Ui.Px(RowHeight); Arrange(); Invalidate(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        int WidthOf(BarItem i)
        {
            if (i.Swatch != Color.Empty) return Ui.Px(28);
            int w = 0;
            if (i.Icon != null) w += Ui.Px(20);
            if (i.Dot > 0) w += Ui.Px(20);
            if (i.Text != null) w += Ui.TextWidth(i.Text, Ui.Font(13, false)) + (w > 0 ? Ui.Px(6) : 0);
            return Math.Max(Ui.Px(i.Min), w + Ui.Px(i.Text != null ? 20 : 14));
        }

        public int NeedWidth()
        {
            int w = Ui.Px(20);
            foreach (BarItem i in Items) w += WidthOf(i) + Ui.Px(i.Gap ? 17 : 2);
            return w;
        }

        void Arrange()
        {
            int x = Ui.Px(10), h = Ui.Px(32), y = (Height - h) / 2;
            int right = Width - Ui.Px(10);
            for (int k = Items.Count - 1; k >= 0; k--)
            {
                BarItem i = Items[k];
                if (!i.Right) continue;
                int w = WidthOf(i);
                right -= w; i.R = new Rectangle(right, y, w, h); right -= Ui.Px(i.Gap ? 16 : 4);
            }
            foreach (BarItem i in Items)
            {
                if (i.Right) continue;
                if (i.Gap) x += Ui.Px(15);
                int w = WidthOf(i);
                i.R = new Rectangle(x, y, w, h);
                x += w + Ui.Px(2);
            }
        }

        BarItem At(Point p) { foreach (BarItem i in Items) if (i.R.Contains(p) && i.Click != null && (i.Enabled == null || i.Enabled())) return i; return null; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            BarItem i = At(e.Location);
            if (i != hot) { hot = i; tip.SetToolTip(this, i == null ? null : i.Tip); Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { hot = null; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = At(e.Location); Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            BarItem d = down; down = null; Invalidate();
            if (d != null && At(e.Location) == d) { tip.Hide(this); d.Click(); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(Ui.Line)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            foreach (BarItem i in Items)
            {
                bool on = i.Checked != null && i.Checked(), en = i.Enabled == null || i.Enabled();
                if (i.Gap && !i.Right) using (Pen p = new Pen(Ui.Line)) g.DrawLine(p, i.R.X - Ui.Px(9), i.R.Y + Ui.Px(5), i.R.X - Ui.Px(9), i.R.Bottom - Ui.Px(5));
                if (i.Swatch != Color.Empty)
                {
                    float d = Ui.Px(18);
                    RectangleF c = new RectangleF(i.R.X + (i.R.Width - d) / 2, i.R.Y + (i.R.Height - d) / 2, d, d);
                    using (SolidBrush b = new SolidBrush(i.Swatch)) g.FillEllipse(b, c);
                    if (i.Swatch.GetBrightness() > 0.9f) using (Pen p = new Pen(Color.FromArgb(170, 176, 184))) g.DrawEllipse(p, c);
                    if (on || i == hot)
                    {
                        c.Inflate(Ui.Px(3), Ui.Px(3));
                        using (Pen p = new Pen(on ? Ui.Ink : Ui.Line, on ? 2f * Ui.S : 1.5f * Ui.S)) g.DrawEllipse(p, c);
                    }
                    continue;
                }
                Color ink = !en ? Color.FromArgb(178, 184, 192) : i.Primary ? Color.White : on ? Ui.Accent : Ui.Ink;
                if (i.Primary) Ui.Fill(g, i == down ? Color.FromArgb(7, 92, 86) : i == hot ? Color.FromArgb(14, 132, 124) : Ui.Accent, i.R, Ui.Px(10));
                else if (on) Ui.Fill(g, Ui.AccentSoft, i.R, Ui.Px(10));
                else if (i == hot && en) Ui.Fill(g, i == down ? Ui.Line : Ui.Hover, i.R, Ui.Px(10));
                int x = i.R.X + Ui.Px(i.Text != null ? 10 : 7);
                if (i.Icon == null && i.Dot <= 0) { Ui.Text(g, i.Text, Ui.Font(13, on), ink, i.R, TextFormatFlags.HorizontalCenter); continue; }
                RectangleF ir = new RectangleF(x, i.R.Y + (i.R.Height - Ui.Px(20)) / 2f, Ui.Px(20), Ui.Px(20));
                if (i.Dot > 0) using (Pen p = new Pen(ink, i.Dot * Ui.S)) { p.StartCap = p.EndCap = LineCap.Round; g.DrawLine(p, ir.X + 3 * Ui.S, ir.Y + ir.Height / 2, ir.Right - 3 * Ui.S, ir.Y + ir.Height / 2); }
                else Icons.Draw(g, i.Icon, ir, ink);
                if (i.Text != null) Ui.Text(g, i.Text, Ui.Font(13, false), ink, new Rectangle((int)ir.Right + Ui.Px(4), i.R.Y, i.R.Right - (int)ir.Right - Ui.Px(4), i.R.Height), TextFormatFlags.Left);
            }
        }
    }

    // 20×20 격자에 그리는 아이콘
    static class Icons
    {
        public static void Draw(Graphics g, string n, RectangleF r, Color c)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 20f, r.Height / 20f);
            using (Pen p = new Pen(c, 1.6f))
            using (SolidBrush b = new SolidBrush(c))
            {
                p.StartCap = p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (n)
                {
                    case "region":
                        p.DashPattern = new float[] { 1.8f, 1.9f };
                        g.DrawRectangle(p, 2.5f, 4, 15, 12); break;
                    case "doc":
                        g.DrawRectangle(p, 4, 2, 12, 16);
                        g.DrawLine(p, 10, 5.5f, 10, 14); g.DrawLines(p, new PointF[] { new PointF(7.2f, 11.4f), new PointF(10, 14.2f), new PointF(12.8f, 11.4f) }); break;
                    case "screen":
                        g.DrawRectangle(p, 2, 3.5f, 16, 10.5f); g.DrawLine(p, 7, 17, 13, 17); g.DrawLine(p, 10, 14, 10, 17); break;
                    case "select":
                        g.DrawPolygon(p, new PointF[] { new PointF(5, 2.5f), new PointF(5, 15.5f), new PointF(8.4f, 12.4f), new PointF(10.8f, 17.4f), new PointF(13, 16.3f), new PointF(10.7f, 11.5f), new PointF(15, 11) }); break;
                    case "rect": g.DrawRectangle(p, 2.5f, 4.5f, 15, 11); break;
                    case "ellipse": g.DrawEllipse(p, 1.5f, 4.5f, 17, 11); break;
                    case "circle": g.DrawEllipse(p, 3, 3, 14, 14); break;
                    case "text": g.DrawLine(p, 4, 4, 16, 4); g.DrawLine(p, 4, 4, 4, 6.5f); g.DrawLine(p, 16, 4, 16, 6.5f); g.DrawLine(p, 10, 4, 10, 16.5f); g.DrawLine(p, 7.5f, 16.5f, 12.5f, 16.5f); break;
                    case "arrow": g.DrawLine(p, 3.5f, 16.5f, 15.5f, 4.5f); g.DrawLines(p, new PointF[] { new PointF(8.5f, 4), new PointF(16, 4), new PointF(16, 11.5f) }); break;
                    case "leader": g.DrawLine(p, 2.5f, 16.5f, 9.5f, 8.5f); using (Font f = new Font(FontFamily.GenericSansSerif, 9.5f, FontStyle.Bold, GraphicsUnit.Pixel)) g.DrawString("10", f, b, 8.2f, 0.5f); break;
                    case "number": g.DrawEllipse(p, 2.5f, 2.5f, 15, 15); g.DrawLines(p, new PointF[] { new PointF(8, 7.5f), new PointF(10.4f, 6), new PointF(10.4f, 14) }); break;
                    case "high": g.DrawPolygon(p, new PointF[] { new PointF(12, 2.5f), new PointF(17, 7.5f), new PointF(10, 13.5f), new PointF(6, 9.5f) }); g.DrawLine(p, 6, 9.5f, 5, 13.5f); g.DrawLine(p, 5, 13.5f, 10, 13.5f); g.DrawLine(p, 3, 17.5f, 17, 17.5f); break;
                    case "mosaic": for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) if ((i + j) % 2 == 0) g.FillRectangle(b, 2 + i * 4, 2 + j * 4, 4, 4); g.DrawRectangle(p, 2, 2, 16, 16); break;
                    case "crop": g.DrawLines(p, new PointF[] { new PointF(5.5f, 1.5f), new PointF(5.5f, 14.5f), new PointF(18.5f, 14.5f) }); g.DrawLines(p, new PointF[] { new PointF(1.5f, 5.5f), new PointF(14.5f, 5.5f), new PointF(14.5f, 18.5f) }); break;
                    case "ocr": g.DrawLines(p, new PointF[] { new PointF(2, 6), new PointF(2, 2), new PointF(6, 2) }); g.DrawLines(p, new PointF[] { new PointF(14, 2), new PointF(18, 2), new PointF(18, 6) }); g.DrawLines(p, new PointF[] { new PointF(18, 14), new PointF(18, 18), new PointF(14, 18) }); g.DrawLines(p, new PointF[] { new PointF(6, 18), new PointF(2, 18), new PointF(2, 14) }); g.DrawLine(p, 6, 6.5f, 14, 6.5f); g.DrawLine(p, 10, 6.5f, 10, 14); break;
                    case "pin": g.DrawLine(p, 7, 2.5f, 13, 2.5f); g.DrawLine(p, 8, 2.5f, 7.5f, 8.5f); g.DrawLine(p, 12, 2.5f, 12.5f, 8.5f); g.DrawLines(p, new PointF[] { new PointF(7.5f, 8.5f), new PointF(4.5f, 12), new PointF(15.5f, 12), new PointF(12.5f, 8.5f) }); g.DrawLine(p, 10, 12, 10, 18); break;
                    case "pdf": g.DrawLines(p, new PointF[] { new PointF(12, 1.5f), new PointF(3.5f, 1.5f), new PointF(3.5f, 18.5f), new PointF(16.5f, 18.5f), new PointF(16.5f, 6), new PointF(12, 1.5f), new PointF(12, 6), new PointF(16.5f, 6) }); g.DrawLine(p, 6.5f, 10, 13.5f, 10); g.DrawLine(p, 6.5f, 14, 13.5f, 14); break;
                    case "undo": case "redo":
                        if (n == "redo") { g.TranslateTransform(20, 0); g.ScaleTransform(-1, 1); }
                        g.DrawLines(p, new PointF[] { new PointF(6.5f, 3.5f), new PointF(3, 7), new PointF(6.5f, 10.5f) });
                        g.DrawLine(p, 3, 7, 12, 7); g.DrawArc(p, 7.5f, 7, 9, 9, -90, 180); g.DrawLine(p, 12, 16, 7, 16); break;
                    case "copy": g.DrawRectangle(p, 7, 6.5f, 9.5f, 11); g.DrawLines(p, new PointF[] { new PointF(4, 13), new PointF(3.5f, 13), new PointF(3.5f, 2.5f), new PointF(12.5f, 2.5f), new PointF(12.5f, 3.5f) }); break;
                    case "save": g.DrawLine(p, 10, 2.5f, 10, 12); g.DrawLines(p, new PointF[] { new PointF(6, 8.4f), new PointF(10, 12.4f), new PointF(14, 8.4f) }); g.DrawLines(p, new PointF[] { new PointF(3, 13), new PointF(3, 17), new PointF(17, 17), new PointF(17, 13) }); break;
                    case "gear":
                        g.DrawEllipse(p, 7, 7, 6, 6);
                        for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(p, 10 + (float)Math.Cos(a) * 5.6f, 10 + (float)Math.Sin(a) * 5.6f, 10 + (float)Math.Cos(a) * 7.8f, 10 + (float)Math.Sin(a) * 7.8f); }
                        g.DrawEllipse(p, 4.4f, 4.4f, 11.2f, 11.2f); break;
                    case "palette":
                        using (LinearGradientBrush l = new LinearGradientBrush(new RectangleF(2, 2, 16, 16), Color.Red, Color.Blue, 45f))
                        {
                            ColorBlend cb = new ColorBlend(); cb.Colors = new Color[] { Color.FromArgb(230, 60, 60), Color.FromArgb(240, 190, 40), Color.FromArgb(50, 170, 90), Color.FromArgb(50, 110, 220) }; cb.Positions = new float[] { 0, 0.35f, 0.65f, 1 };
                            l.InterpolationColors = cb; g.FillEllipse(l, 2, 2, 16, 16);
                        }
                        break;
                }
            }
            g.Restore(st);
        }
    }
}
