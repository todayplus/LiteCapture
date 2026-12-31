using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LiteCapture
{
    enum Tool { Select, Rect, Ellipse, Circle, Text }

    // 캡처 위에 얹는 표시 하나 (좌표는 캡처 이미지 픽셀 기준)
    class Mark
    {
        public Tool Kind;
        public RectangleF R;
        public Color Color;
        public float Width = 3;
        public string Text = "";
        public float FontPx = 22;

        public Mark Clone() { return (Mark)MemberwiseClone(); }

        static readonly StringFormat Fmt = MakeFormat();
        static StringFormat MakeFormat()
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            return f;
        }

        public static Font TextFont(float px) { return new Font(Ui.Family, Math.Max(4, px), FontStyle.Bold, GraphicsUnit.Pixel); }

        public void Measure(Graphics g)
        {
            using (Font f = TextFont(FontPx))
            {
                SizeF z = g.MeasureString(Text.Length == 0 ? " " : Text, f, new PointF(0, 0), Fmt);
                R = new RectangleF(R.X, R.Y, z.Width + 2, z.Height);
            }
        }

        public void Draw(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Kind == Tool.Text)
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                using (Font f = TextFont(FontPx)) using (SolidBrush b = new SolidBrush(Color)) g.DrawString(Text, f, b, new PointF(R.X, R.Y), Fmt);
                return;
            }
            using (Pen p = new Pen(Color, Width))
            {
                p.LineJoin = LineJoin.Round;
                if (Kind == Tool.Rect) g.DrawRectangle(p, R.X, R.Y, R.Width, R.Height);
                else g.DrawEllipse(p, R);
            }
        }

        // 도형은 선 위(또는 가까이), 글자는 글자 상자 안을 잡음
        public bool Hit(PointF p, float slack)
        {
            if (Kind == Tool.Text) { RectangleF t = R; t.Inflate(slack, slack); return t.Contains(p); }
            float w = Width / 2 + slack;
            RectangleF o = R; o.Inflate(w, w);
            if (!o.Contains(p)) return false;
            RectangleF i = R; i.Inflate(-w, -w);
            if (i.Width <= 0 || i.Height <= 0) return true;
            if (Kind == Tool.Rect) return !i.Contains(p);
            return Ell(o, p) <= 1 && Ell(i, p) >= 1;
        }

        static double Ell(RectangleF r, PointF p)
        {
            double x = (p.X - (r.X + r.Width / 2)) / (r.Width / 2), y = (p.Y - (r.Y + r.Height / 2)) / (r.Height / 2);
            return x * x + y * y;
        }

        public RectangleF Bounds { get { RectangleF r = R; r.Inflate(Width / 2 + 2, Width / 2 + 2); return r; } }
    }

    // 캡처 한 장과 그 위의 표시들
    class Shot : IDisposable
    {
        public Bitmap Image;
        public DateTime Time = DateTime.Now;
        public List<Mark> Marks = new List<Mark>();
        readonly Stack<List<Mark>> undo = new Stack<List<Mark>>(), redo = new Stack<List<Mark>>();
        public bool Touched;              // 표시를 고친 뒤 아직 복사·저장하지 않음
        public double Zoom;               // 0이면 처음 보는 것
        public Point Scroll;
        public Bitmap Thumb;

        public Shot(Bitmap b) { Image = b; b.SetResolution(96, 96); }
        public long Bytes { get { return (long)Image.Width * Image.Height * 4; } }
        static List<Mark> Copy(List<Mark> a) { List<Mark> r = new List<Mark>(); foreach (Mark m in a) r.Add(m.Clone()); return r; }
        public void Snapshot() { undo.Push(Copy(Marks)); redo.Clear(); Touched = true; Thumb = null; }
        public void DropSnapshot() { if (undo.Count > 0) undo.Pop(); }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public void Undo() { if (CanUndo) { redo.Push(Copy(Marks)); Marks = undo.Pop(); Touched = true; Thumb = null; } }
        public void Redo() { if (CanRedo) { undo.Push(Copy(Marks)); Marks = redo.Pop(); Touched = true; Thumb = null; } }

        // 표시까지 합친 그림 (부른 쪽에서 Dispose)
        public Bitmap Flatten()
        {
            Bitmap b = new Bitmap(Image.Width, Image.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            b.SetResolution(96, 96);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(Image, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
                g.PixelOffsetMode = PixelOffsetMode.Default;
                foreach (Mark m in Marks) m.Draw(g);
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
                // 긴 문서는 윗부분만
                double z = Math.Max((double)w / Image.Width, Math.Min((double)w / Image.Width, (double)h / Image.Height));
                int sh = (int)Math.Min(Image.Height, h / z);
                float dh = (float)(sh * z), dy = Math.Max(0, (h - dh) / 2);
                g.DrawImage(Image, new RectangleF(0, dy, w, dh), new RectangleF(0, 0, Image.Width, sh), GraphicsUnit.Pixel);
                g.TranslateTransform(0, dy); g.ScaleTransform((float)z, (float)z);
                foreach (Mark m in Marks) m.Draw(g);
            }
            return Thumb = b;
        }

        public void Dispose() { Image.Dispose(); }
    }
}
