using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace LiteCapture
{
    enum Tool { Select, Rect, Ellipse, Circle, Text, Arrow, Leader, Number, Highlight, Mosaic, Crop }

    // 캡처 위에 얹는 표시 하나 (좌표는 캡처 이미지 픽셀 기준)
    class Mark
    {
        public Tool Kind;
        public RectangleF R;              // 도형·글자·번호가 차지하는 칸
        public PointF A, B;               // 화살표: 꼬리→머리, 지시선·번호: 가리키는 곳→이름표 쪽
        public bool Lead;                 // 번호에 지시선이 있는지
        public Color Color;
        public float Width = 3;
        public string Text = "";
        public float FontPx = 22;
        Bitmap fx; Bitmap fxOf; Rectangle fxR; int fxC;     // 형광펜·모자이크를 만들어 둔 그림

        public Mark Clone() { return (Mark)MemberwiseClone(); }

        public bool HasText { get { return Kind == Tool.Text || Kind == Tool.Leader || Kind == Tool.Number; } }
        public bool HasLine { get { return Kind == Tool.Rect || Kind == Tool.Ellipse || Kind == Tool.Circle || Kind == Tool.Arrow || Kind == Tool.Leader || Kind == Tool.Number; } }
        public bool Filled { get { return Kind == Tool.Highlight || Kind == Tool.Mosaic; } }
        public bool HasLead { get { return Kind == Tool.Arrow || Kind == Tool.Leader || (Kind == Tool.Number && Lead); } }

        static readonly StringFormat Fmt = MakeFormat();
        static StringFormat MakeFormat()
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            return f;
        }

        public static Font TextFont(float px) { return new Font(Ui.Family, Math.Max(4, px), FontStyle.Bold, GraphicsUnit.Pixel); }

        // 글자 크기에 맞춰 칸을 다시 잡음
        public void Measure(Graphics g)
        {
            if (!HasText) return;
            SizeF z;
            using (Font f = TextFont(FontPx)) z = g.MeasureString(Text.Length == 0 ? " " : Text, f, new PointF(0, 0), Fmt);
            if (Kind == Tool.Text) { R = new RectangleF(R.X, R.Y, z.Width + 2, z.Height); return; }
            if (Kind == Tool.Number)
            {
                float h = FontPx * 1.55f, w = Math.Max(h, z.Width + FontPx * 0.8f);
                R = new RectangleF(B.X - w / 2, B.Y - h / 2, w, h);
                return;
            }
            float dx = B.X - A.X, dy = B.Y - A.Y, gap = FontPx * 0.28f;
            if (Math.Abs(dx) < Math.Abs(dy) * 0.4f) R = new RectangleF(B.X - z.Width / 2, dy < 0 ? B.Y - z.Height : B.Y, z.Width, z.Height);
            else R = new RectangleF(dx >= 0 ? B.X + gap : B.X - gap - z.Width, B.Y - z.Height / 2, z.Width, z.Height);
        }

        public void Move(Mark o, float dx, float dy, bool labelOnly)
        {
            R = new RectangleF(o.R.X + dx, o.R.Y + dy, o.R.Width, o.R.Height);
            B = new PointF(o.B.X + dx, o.B.Y + dy);
            if (!labelOnly) A = new PointF(o.A.X + dx, o.A.Y + dy);
        }

        // src: 표시 아래의 원본 그림 (형광펜·모자이크가 씀)
        public void Draw(Graphics g, Bitmap src)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            switch (Kind)
            {
                case Tool.Highlight: case Tool.Mosaic: DrawFx(g, src); return;
                case Tool.Text: DrawText(g, R.Location, Color); return;
                case Tool.Arrow: DrawArrow(g); return;
                case Tool.Leader:
                    using (Pen p = new Pen(Color, Width)) { p.StartCap = p.EndCap = LineCap.Round; g.DrawLine(p, A, B); }
                    if (Text.Length > 0) DrawText(g, R.Location, Color);
                    return;
                case Tool.Number: DrawNumber(g); return;
            }
            using (Pen p = new Pen(Color, Width))
            {
                p.LineJoin = LineJoin.Round;
                if (Kind == Tool.Rect) g.DrawRectangle(p, R.X, R.Y, R.Width, R.Height);
                else g.DrawEllipse(p, R);
            }
        }

        void DrawText(Graphics g, PointF at, Color c)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (Font f = TextFont(FontPx)) using (SolidBrush b = new SolidBrush(c)) g.DrawString(Text, f, b, at, Fmt);
        }

        void DrawArrow(Graphics g)
        {
            float dx = B.X - A.X, dy = B.Y - A.Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 1) return;
            float head = Math.Min(len, Width * 3.2f + 7), half = head * 0.46f;
            float ux = dx / len, uy = dy / len;
            PointF n = new PointF(B.X - ux * head, B.Y - uy * head);
            using (Pen p = new Pen(Color, Width)) { p.StartCap = LineCap.Round; g.DrawLine(p, A, new PointF(B.X - ux * head * 0.8f, B.Y - uy * head * 0.8f)); }
            using (SolidBrush b = new SolidBrush(Color))
                g.FillPolygon(b, new PointF[] { B, new PointF(n.X - uy * half, n.Y + ux * half), new PointF(n.X + uy * half, n.Y - ux * half) });
        }

        void DrawNumber(Graphics g)
        {
            if (Lead)
            {
                using (Pen p = new Pen(Color, Width)) { p.StartCap = LineCap.Round; g.DrawLine(p, A, B); }
                float q = Width * 1.3f + 1.5f;
                using (SolidBrush b = new SolidBrush(Color)) g.FillEllipse(b, A.X - q, A.Y - q, q * 2, q * 2);
            }
            using (GraphicsPath p = Ui.Round(R, R.Height))
            {
                using (SolidBrush b = new SolidBrush(Color)) g.FillPath(b, p);
                using (Pen w = new Pen(Color.FromArgb(230, Color.GetBrightness() > 0.9f ? Color.FromArgb(150, 156, 164) : Color.White), Math.Max(1, FontPx / 16))) g.DrawPath(w, p);
            }
            float lum = Color.R * 0.3f + Color.G * 0.59f + Color.B * 0.11f;
            using (Font f = TextFont(FontPx))
            {
                SizeF z = g.MeasureString(Text, f, new PointF(0, 0), Fmt);
                DrawText(g, new PointF(R.X + (R.Width - z.Width) / 2, R.Y + (R.Height - z.Height) / 2), lum > 170 ? Color.FromArgb(24, 28, 34) : Color.White);
            }
        }

        // ---------- 형광펜·모자이크 ----------
        void DrawFx(Graphics g, Bitmap src)
        {
            Rectangle r = Rectangle.Intersect(Rectangle.FromLTRB((int)Math.Round(R.X), (int)Math.Round(R.Y), (int)Math.Round(R.Right), (int)Math.Round(R.Bottom)), new Rectangle(0, 0, src.Width, src.Height));
            if (r.Width < 1 || r.Height < 1) return;
            if (fx == null || fxOf != src || fxR != r || fxC != Color.ToArgb())
            {
                fx = Kind == Tool.Mosaic ? Mosaic(src, r) : Highlight(src, r, Color);
                fxOf = src; fxR = r; fxC = Color.ToArgb();
            }
            GraphicsState st = g.Save();
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.DrawImage(fx, r, 0, 0, r.Width, r.Height, GraphicsUnit.Pixel);
            g.Restore(st);
        }

        static byte[] Read(Bitmap b, Rectangle r)
        {
            byte[] px = new byte[r.Width * 3 * r.Height];
            BitmapData d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try { for (int y = 0; y < r.Height; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * r.Width * 3, r.Width * 3); }
            finally { b.UnlockBits(d); }
            return px;
        }

        static Bitmap Write(byte[] px, int w, int h)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            b.SetResolution(96, 96);
            BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try { for (int y = 0; y < h; y++) Marshal.Copy(px, y * w * 3, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), w * 3); }
            finally { b.UnlockBits(d); }
            return b;
        }

        // 종이는 색이 들고 글자는 검은 채로 남도록 곱하기로 칠함
        static Bitmap Highlight(Bitmap src, Rectangle r, Color c)
        {
            byte[] p = Read(src, r);
            int[] m = { 255 - (255 - c.B) * 6 / 10, 255 - (255 - c.G) * 6 / 10, 255 - (255 - c.R) * 6 / 10 };
            for (int i = 0; i < p.Length; i += 3) { p[i] = (byte)(p[i] * m[0] / 255); p[i + 1] = (byte)(p[i + 1] * m[1] / 255); p[i + 2] = (byte)(p[i + 2] * m[2] / 255); }
            return Write(p, r.Width, r.Height);
        }

        // 되살리기 어렵게 큰 칸으로 뭉개고, 칸마다 밝기를 조금씩 흐트러뜨림
        static Bitmap Mosaic(Bitmap src, Rectangle r)
        {
            byte[] p = Read(src, r);
            int w = r.Width, h = r.Height, k = Math.Max(12, Math.Min(48, Math.Min(w, h) / 3));
            byte[] o = new byte[p.Length];
            Random rnd = new Random();
            for (int by = 0; by < h; by += k)
                for (int bx = 0; bx < w; bx += k)
                {
                    int x0 = Math.Max(0, bx - k / 2), x1 = Math.Min(w, bx + k + k / 2), y0 = Math.Max(0, by - k / 2), y1 = Math.Min(h, by + k + k / 2);
                    long s0 = 0, s1 = 0, s2 = 0; int n = 0;
                    for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) { int i = (y * w + x) * 3; s0 += p[i]; s1 += p[i + 1]; s2 += p[i + 2]; n++; }
                    int j = rnd.Next(-22, 23);
                    byte c0 = Clip((int)(s0 / n) + j), c1 = Clip((int)(s1 / n) + j), c2 = Clip((int)(s2 / n) + j);
                    for (int y = by; y < Math.Min(h, by + k); y++) for (int x = bx; x < Math.Min(w, bx + k); x++) { int i = (y * w + x) * 3; o[i] = c0; o[i + 1] = c1; o[i + 2] = c2; }
                }
            return Write(o, w, h);
        }
        static byte Clip(int v) { return (byte)(v < 0 ? 0 : v > 255 ? 255 : v); }

        // ---------- 잡기 ----------
        // inside: 형광펜·모자이크는 안쪽을 눌러도 잡음 (선택 도구일 때만. 아니면 그 위에 다른 표시를 그릴 수 있어야 함)
        public bool Hit(PointF p, float slack, bool inside)
        {
            if (Filled) return inside && R.Contains(p);
            if (HitLabel(p, slack)) return true;
            if (HasLead) return Distance(A, B, p) <= Width / 2 + slack;
            if (HasText) return false;
            float w = Width / 2 + slack;
            RectangleF o = R; o.Inflate(w, w);
            if (!o.Contains(p)) return false;
            RectangleF i = R; i.Inflate(-w, -w);
            if (i.Width <= 0 || i.Height <= 0) return true;
            if (Kind == Tool.Rect) return !i.Contains(p);
            return Ell(o, p) <= 1 && Ell(i, p) >= 1;
        }

        public bool HitLabel(PointF p, float slack)
        {
            if (!HasText || (Kind == Tool.Leader && Text.Length == 0)) return false;
            RectangleF t = R; t.Inflate(slack, slack);
            return t.Contains(p);
        }

        static double Distance(PointF a, PointF b, PointF p)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, l = dx * dx + dy * dy;
            double t = l < 0.001 ? 0 : Math.Max(0, Math.Min(1, ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l));
            double x = a.X + t * dx - p.X, y = a.Y + t * dy - p.Y;
            return Math.Sqrt(x * x + y * y);
        }

        static double Ell(RectangleF r, PointF p)
        {
            double x = (p.X - (r.X + r.Width / 2)) / (r.Width / 2), y = (p.Y - (r.Y + r.Height / 2)) / (r.Height / 2);
            return x * x + y * y;
        }
    }

    // 캡처 한 장과 그 위의 표시들
    class Shot : IDisposable
    {
        class State { public List<Mark> Marks; public Bitmap Image; }

        public Bitmap Image;
        readonly Bitmap original;
        public DateTime Time = DateTime.Now;
        public List<Mark> Marks = new List<Mark>();
        readonly Stack<State> undo = new Stack<State>(), redo = new Stack<State>();
        public bool Touched;              // 고친 뒤 아직 복사·저장하지 않음
        public double Zoom;               // 0이면 처음 보는 것
        public Point Scroll;
        public Bitmap Thumb;

        public Shot(Bitmap b) { Image = original = b; b.SetResolution(96, 96); }
        public long Bytes { get { return (long)original.Width * original.Height * 4; } }
        public bool Unsaved { get { return Touched && (Marks.Count > 0 || Image != original); } }
        State Now() { State s = new State(); s.Image = Image; s.Marks = new List<Mark>(); foreach (Mark m in Marks) s.Marks.Add(m.Clone()); return s; }
        void Set(State s) { Marks = s.Marks; Image = s.Image; Touched = true; Thumb = null; }
        public void Snapshot() { undo.Push(Now()); redo.Clear(); Touched = true; Thumb = null; }
        public void DropSnapshot() { if (undo.Count > 0) undo.Pop(); }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public void Undo() { if (CanUndo) { redo.Push(Now()); Set(undo.Pop()); } }
        public void Redo() { if (CanRedo) { undo.Push(Now()); Set(redo.Pop()); } }

        public void Crop(Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, Image.Width, Image.Height));
            if (r.Width < 1 || r.Height < 1 || r.Size == Image.Size) return;
            Snapshot();
            Bitmap b = Image.Clone(r, PixelFormat.Format24bppRgb);
            b.SetResolution(96, 96);
            Image = b;
            foreach (Mark m in Marks) m.Move(m.Clone(), -r.X, -r.Y, false);
        }

        // 다음 번호: 지금 있는 가장 큰 번호 + 1
        public string NextNumber()
        {
            int max = 0, v;
            foreach (Mark m in Marks) if (m.Kind == Tool.Number && int.TryParse(m.Text, out v) && v > max && v < 100000) max = v;
            return (max + 1).ToString();
        }

        public Bitmap Flatten() { return Flatten(false); }

        // 표시까지 합친 그림 (부른 쪽에서 Dispose). maskOnly: 모자이크만 합침 (글자 인식용)
        public Bitmap Flatten(bool maskOnly)
        {
            Bitmap b = new Bitmap(Image.Width, Image.Height, PixelFormat.Format24bppRgb);
            b.SetResolution(96, 96);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(Image, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                foreach (Mark m in Marks) if (!maskOnly || m.Kind == Tool.Mosaic) m.Draw(g, Image);
            }
            return b;
        }

        public Bitmap GetThumb(int w, int h)
        {
            if (Thumb != null && Thumb.Width == w && Thumb.Height == h) return Thumb;
            Bitmap b = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                double z = (double)w / Image.Width;                  // 긴 문서는 윗부분만
                int sh = (int)Math.Min(Image.Height, Math.Max(1, h / z));
                float dh = (float)(sh * z), dy = Math.Max(0, (h - dh) / 2);
                g.DrawImage(Image, new RectangleF(0, dy, w, dh), new RectangleF(0, 0, Image.Width, sh), GraphicsUnit.Pixel);
                g.TranslateTransform(0, dy); g.ScaleTransform((float)z, (float)z);
                foreach (Mark m in Marks) m.Draw(g, Image);
            }
            return Thumb = b;
        }

        public void Dispose()
        {
            Image.Dispose(); original.Dispose();
            foreach (State s in undo) s.Image.Dispose();
            foreach (State s in redo) s.Image.Dispose();
        }
    }
}
