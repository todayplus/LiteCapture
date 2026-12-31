using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LiteCapture
{
    // 캡처를 보여 주고 표시를 그리는 판
    class Canvas : Control
    {
        Shot shot;
        double zoom = 1;
        readonly VScrollBar vs = new VScrollBar();
        readonly HScrollBar hs = new HScrollBar();
        Tool tool = Tool.Rect;
        public Color InkColor = Color.FromArgb(229, 38, 38), HighColor = Color.FromArgb(250, 204, 21);
        public float InkWidth = 3, FontPx = 22;
        Mark sel;
        enum Drag { None, New, Move, Size, Pan, CropNew, CropMove, CropSize }
        Drag drag;
        int handle;
        PointF from;
        Mark orig;
        bool labelOnly;
        RectangleF crop, cropOrig;                  // 자르기 범위
        readonly ToolRow cropBar = new ToolRow();
        Point panFrom, panScroll;
        bool snapped;
        TextBox box;
        Mark editing;
        bool editingNew, editingFresh;     // editingFresh: 방금 그린 지시선에 처음 이름을 쓰는 중
        public event Action Changed;       // 표시·선택·확대가 바뀜
        public Action<string> Tell;        // 아래쪽 안내 줄에 보여 줄 말

        public Canvas()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Ui.Desk;
            TabStop = true;
            Controls.Add(vs); Controls.Add(hs);
            cropBar.Items.Add(CropItem("자르기  (Enter)", true, ApplyCrop)); cropBar.Items.Add(CropItem("취소", false, delegate { Tool = Tool.Select; }));
            cropBar.RowHeight = 42; cropBar.Visible = false;
            Controls.Add(cropBar);
            vs.Visible = hs.Visible = false;
            vs.ValueChanged += delegate { CommitText(); PlaceCropBar(); Invalidate(); };
            hs.ValueChanged += delegate { CommitText(); PlaceCropBar(); Invalidate(); };
        }

        static BarItem CropItem(string t, bool primary, Action a) { BarItem i = new BarItem(); i.Text = t; i.Primary = primary; i.Click = a; return i; }

        // ---------- 상태 ----------
        public Shot Shot
        {
            get { return shot; }
            set
            {
                CommitText();
                if (shot != null) { shot.Zoom = zoom; shot.Scroll = new Point(hs.Value, vs.Value); }
                shot = value; sel = null; drag = Drag.None; crop = RectangleF.Empty;
                if (shot != null)
                {
                    zoom = shot.Zoom > 0 ? shot.Zoom : FirstZoom();
                    Point p = shot.Scroll;
                    LayoutBars();
                    SetBar(hs, p.X); SetBar(vs, p.Y);
                }
                else LayoutBars();
                Raise();
            }
        }

        public Tool Tool { get { return tool; } set { CommitText(); tool = value; crop = RectangleF.Empty; if (value != Tool.Select) sel = null; if (value == Tool.Crop && Tell != null) Tell("남길 부분을 끌어서 지정하세요"); Raise(); } }
        public Mark Selected { get { return sel; } }
        public bool Editing { get { return box != null; } }
        public double Zoom { get { return zoom; } }
        void Raise() { PlaceCropBar(); Invalidate(); if (Changed != null) Changed(); }

        // 너비가 넘치는 캡처만 폭에 맞춰 줄여서 시작
        double FirstZoom()
        {
            double w = Math.Max(100, ClientSize.Width - Ui.Px(48));
            return shot.Image.Width > w ? Math.Max(0.1, w / shot.Image.Width) : 1;
        }

        public void FitWidth() { if (shot != null) SetZoom(Math.Max(0.05, (double)(ClientSize.Width - Ui.Px(48)) / shot.Image.Width), new Point(Width / 2, 0)); }

        public void SetZoom(double z, Point keep)
        {
            if (shot == null) return;
            CommitText();
            z = Math.Max(0.05, Math.Min(8, z));
            PointF p = ToImage(keep);
            zoom = z;
            LayoutBars();
            PointF o = Origin(false);
            SetBar(hs, (int)(p.X * zoom - keep.X + o.X)); SetBar(vs, (int)(p.Y * zoom - keep.Y + o.Y));
            Raise();
        }

        public void StepZoom(int dir, Point keep)
        {
            double[] a = { 0.05, 0.1, 0.15, 0.25, 0.33, 0.5, 0.67, 0.75, 0.9, 1, 1.25, 1.5, 2, 3, 4, 6, 8 };
            if (dir > 0) { foreach (double z in a) if (z > zoom * 1.01) { SetZoom(z, keep); return; } }
            else for (int i = a.Length - 1; i >= 0; i--) if (a[i] < zoom * 0.99) { SetZoom(a[i], keep); return; }
        }

        // ---------- 좌표 ----------
        int Pad { get { return Ui.Px(20); } }
        int ViewW { get { return ClientSize.Width - (vs.Visible ? vs.Width : 0); } }
        int ViewH { get { return ClientSize.Height - (hs.Visible ? hs.Height : 0); } }

        PointF Origin(bool scrolled)
        {
            float w = (float)(shot.Image.Width * zoom), h = (float)(shot.Image.Height * zoom);
            float x = w + Pad * 2 <= ViewW ? (float)Math.Floor((ViewW - w) / 2) : Pad, y = h + Pad * 2 <= ViewH ? (float)Math.Floor((ViewH - h) / 2) : Pad;
            if (scrolled) { x -= hs.Visible ? hs.Value : 0; y -= vs.Visible ? vs.Value : 0; }
            return new PointF(x, y);
        }

        PointF ToImage(Point p) { PointF o = Origin(true); return new PointF((float)((p.X - o.X) / zoom), (float)((p.Y - o.Y) / zoom)); }
        PointF ToView(PointF p) { PointF o = Origin(true); return new PointF((float)(p.X * zoom + o.X), (float)(p.Y * zoom + o.Y)); }
        RectangleF ToView(RectangleF r) { PointF a = ToView(r.Location); return new RectangleF(a.X, a.Y, (float)(r.Width * zoom), (float)(r.Height * zoom)); }

        void LayoutBars()
        {
            int bw = Ui.Px(16);
            if (shot == null) { vs.Visible = hs.Visible = false; return; }
            int w = (int)(shot.Image.Width * zoom) + Pad * 2, h = (int)(shot.Image.Height * zoom) + Pad * 2;
            bool v = h > ClientSize.Height, x = w > ClientSize.Width - (v ? bw : 0);
            if (x && h > ClientSize.Height - bw) v = true;
            vs.Visible = v; hs.Visible = x;
            vs.SetBounds(ClientSize.Width - bw, 0, bw, ClientSize.Height - (x ? bw : 0));
            hs.SetBounds(0, ClientSize.Height - bw, ClientSize.Width - (v ? bw : 0), bw);
            Range(vs, h, Math.Max(1, ViewH)); Range(hs, w, Math.Max(1, ViewW));
        }

        static void Range(ScrollBar b, int total, int page)
        {
            b.Minimum = 0; b.Maximum = Math.Max(0, total - 1); b.LargeChange = Math.Max(1, page); b.SmallChange = Ui.Px(40);
            SetBar(b, b.Value);
        }
        static void SetBar(ScrollBar b, int v)
        {
            if (!b.Visible) v = 0;
            b.Value = Math.Max(b.Minimum, Math.Min(Math.Max(0, b.Maximum - b.LargeChange + 1), v));
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); CommitText(); LayoutBars(); }

        // ---------- 그리기 ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (shot == null) { PaintEmpty(g); return; }
            RectangleF all = ToView(new RectangleF(0, 0, shot.Image.Width, shot.Image.Height));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(26, 0, 0, 0))) g.FillRectangle(b, all.X + Ui.Px(2), all.Y + Ui.Px(3), all.Width, all.Height);
            // 보이는 부분만 그림
            PointF a = ToImage(new Point(0, 0)), z = ToImage(new Point(ViewW, ViewH));
            int x0 = Math.Max(0, (int)Math.Floor(a.X)), y0 = Math.Max(0, (int)Math.Floor(a.Y));
            int x1 = Math.Min(shot.Image.Width, (int)Math.Ceiling(z.X) + 1), y1 = Math.Min(shot.Image.Height, (int)Math.Ceiling(z.Y) + 1);
            if (x1 > x0 && y1 > y0)
            {
                g.InterpolationMode = zoom < 1 ? InterpolationMode.HighQualityBilinear : InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SetClip(Rectangle.Round(all));
                g.DrawImage(shot.Image, ToView(new RectangleF(x0, y0, x1 - x0, y1 - y0)), new RectangleF(x0, y0, x1 - x0, y1 - y0), GraphicsUnit.Pixel);
                g.PixelOffsetMode = PixelOffsetMode.Default;
                GraphicsState st = g.Save();
                PointF o = Origin(true);
                g.TranslateTransform(o.X, o.Y); g.ScaleTransform((float)zoom, (float)zoom);
                foreach (Mark m in shot.Marks) if (m != editing || m.Kind == Tool.Leader) DrawMark(m, g);
                g.Restore(st);
                g.ResetClip();
            }
            if (sel != null && sel != editing) DrawSelection(g);
            if (tool == Tool.Crop) DrawCrop(g);
        }

        void DrawMark(Mark m, Graphics g)
        {
            if (m != editing) { m.Draw(g, shot.Image); return; }
            string t = m.Text; m.Text = ""; m.Draw(g, shot.Image); m.Text = t;       // 이름을 쓰는 동안에는 선만
        }

        void DrawCrop(Graphics g)
        {
            if (crop.IsEmpty) return;
            RectangleF all = ToView(new RectangleF(0, 0, shot.Image.Width, shot.Image.Height)), r = ToView(crop);
            using (Region o = new Region(all)) using (SolidBrush b = new SolidBrush(Color.FromArgb(130, 12, 18, 28))) { o.Exclude(r); g.FillRegion(b, o); }
            using (Pen p = new Pen(Ui.Accent, 1.5f * Ui.S)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float q = Ui.Px(9);
            for (int i = 0; i < 8; i++) { PointF c = HandleAt(r, i); g.FillEllipse(Brushes.White, c.X - q / 2, c.Y - q / 2, q, q); using (Pen p = new Pen(Ui.Accent, 1.5f * Ui.S)) g.DrawEllipse(p, c.X - q / 2, c.Y - q / 2, q, q); }
        }

        void PlaceCropBar()
        {
            bool on = shot != null && tool == Tool.Crop && !crop.IsEmpty && drag == Drag.None;
            if (on)
            {
                RectangleF r = ToView(crop);
                cropBar.Rescale(); cropBar.Width = cropBar.NeedWidth();
                int x = Math.Max(4, Math.Min(ViewW - cropBar.Width - 4, (int)r.Right - cropBar.Width)), y = (int)r.Bottom + Ui.Px(8);
                if (y + cropBar.Height > ViewH) y = Math.Max(4, Math.Min(ViewH, (int)r.Bottom) - cropBar.Height - Ui.Px(8));
                cropBar.Location = new Point(x, y);
            }
            if (cropBar.Visible != on) { cropBar.Visible = on; if (on) cropBar.BringToFront(); }
        }

        Rectangle CropPx { get { return Rectangle.Intersect(Rectangle.FromLTRB((int)Math.Round(crop.X), (int)Math.Round(crop.Y), (int)Math.Round(crop.Right), (int)Math.Round(crop.Bottom)), new Rectangle(0, 0, shot.Image.Width, shot.Image.Height)); } }

        public bool Cropping { get { return tool == Tool.Crop; } }
        public void ApplyCrop()
        {
            if (shot == null || tool != Tool.Crop || crop.IsEmpty) return;
            Rectangle r = CropPx;
            crop = RectangleF.Empty; tool = Tool.Select; sel = null;
            if (r.Width > 2 && r.Height > 2) { shot.Crop(r); LayoutBars(); if (Tell != null) Tell("잘랐습니다. Ctrl+Z로 되돌릴 수 있습니다"); }
            Raise();
        }

        public string[] Empty = new string[0];
        void PaintEmpty(Graphics g)
        {
            if (Empty.Length == 0) return;
            int h = Ui.Px(30), y = (ClientSize.Height - h * (Empty.Length + 1)) / 2;
            for (int i = 0; i < Empty.Length; i++)
            {
                Ui.Text(g, Empty[i], Ui.Font(i == 0 ? 17 : 14, i == 0), i == 0 ? Ui.Ink : Color.FromArgb(84, 93, 106), new Rectangle(0, y, ClientSize.Width, h), TextFormatFlags.HorizontalCenter);
                y += i == 0 ? Ui.Px(42) : h;
            }
        }

        void DrawSelection(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = ToView(sel.R);
            if (sel.Kind == Tool.Ellipse || sel.Kind == Tool.Circle || sel.Kind == Tool.Text || sel.Filled) using (Pen p = new Pen(Color.FromArgb(140, Ui.Accent), 1)) { p.DashStyle = DashStyle.Dash; g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height); }
            float q = Ui.Px(8);
            using (Pen p = new Pen(Ui.Accent, 1.5f * Ui.S))
                foreach (int i in Handles())
                {
                    PointF c = MarkHandle(i);
                    g.FillEllipse(Brushes.White, c.X - q / 2, c.Y - q / 2, q, q); g.DrawEllipse(p, c.X - q / 2, c.Y - q / 2, q, q);
                }
        }

        // 손잡이: 0~7 = 왼쪽 위부터 시계 방향
        int[] Handles() { return sel.Kind == Tool.Number ? (sel.Lead ? new int[] { 10 } : new int[0]) : sel.HasLead ? new int[] { 10, 11 } : sel.Kind == Tool.Text ? new int[] { 4 } : sel.Kind == Tool.Circle ? new int[] { 0, 2, 4, 6 } : new int[] { 0, 1, 2, 3, 4, 5, 6, 7 }; }
        PointF MarkHandle(int i) { return i == 10 ? ToView(sel.A) : i == 11 ? ToView(sel.B) : HandleAt(ToView(sel.R), i); }
        static PointF HandleAt(RectangleF r, int i)
        {
            float x = i == 0 || i == 6 || i == 7 ? r.X : i == 1 || i == 5 ? r.X + r.Width / 2 : r.Right;
            float y = i <= 2 ? r.Y : i == 3 || i == 7 ? r.Y + r.Height / 2 : r.Bottom;
            return new PointF(x, y);
        }

        int HandleHit(Point p)
        {
            if (sel == null) return -1;
            float q = Ui.Px(8);
            foreach (int i in Handles()) { PointF c = MarkHandle(i); if (Math.Abs(c.X - p.X) <= q && Math.Abs(c.Y - p.Y) <= q) return i; }
            return -1;
        }

        Mark MarkAt(Point p)
        {
            PointF q = ToImage(p);
            float slack = (float)(Ui.Px(5) / zoom);
            for (int i = shot.Marks.Count - 1; i >= 0; i--) if (shot.Marks[i].Hit(q, slack, tool == Tool.Select || shot.Marks[i] == sel)) return shot.Marks[i];
            return null;
        }

        // ---------- 마우스 ----------
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (shot == null) return;
            if (e.Button == MouseButtons.Middle) { drag = Drag.Pan; panFrom = e.Location; panScroll = new Point(hs.Value, vs.Value); Cursor = Cursors.SizeAll; return; }
            if (e.Button != MouseButtons.Left) return;
            if (box != null) { CommitText(); return; }        // 글자 입력을 마치는 클릭
            from = ToImage(e.Location);
            snapped = false;
            if (tool == Tool.Crop) { CropDown(e.Location); return; }
            int h = HandleHit(e.Location);
            if (h >= 0) { drag = Drag.Size; handle = h; orig = sel.Clone(); return; }
            Mark m = MarkAt(e.Location);
            if (m != null)
            {
                sel = m; drag = Drag.Move; orig = m.Clone();
                // 이름표를 끌면 가리키는 곳은 그대로, 선을 끌면 함께 옮김
                labelOnly = m.HasLead && m.HitLabel(from, 0);
                if (tool == Tool.Text && m.Kind == Tool.Text) { drag = Drag.None; BeginText(m, false); }
                Raise();
                return;
            }
            sel = null;
            if (tool == Tool.Select) { drag = Drag.Pan; panFrom = e.Location; panScroll = new Point(hs.Value, vs.Value); Raise(); return; }
            if (tool == Tool.Text)
            {
                Mark t = new Mark(); t.Kind = Tool.Text; t.Color = InkColor; t.FontPx = FontPx;
                t.R = new RectangleF(from.X, from.Y - FontPx * 0.65f, 10, FontPx);
                BeginText(t, true);
                return;
            }
            drag = Drag.New;
        }

        // ---------- 자르기 ----------
        int CropHandle(Point p)
        {
            if (crop.IsEmpty) return -1;
            RectangleF r = ToView(crop); float q = Ui.Px(9);
            for (int i = 0; i < 8; i++) { PointF c = HandleAt(r, i); if (Math.Abs(c.X - p.X) <= q && Math.Abs(c.Y - p.Y) <= q) return i; }
            return -1;
        }
        void CropDown(Point p)
        {
            int h = CropHandle(p);
            cropOrig = crop;
            if (h >= 0) { drag = Drag.CropSize; handle = h; }
            else if (!crop.IsEmpty && crop.Contains(from)) drag = Drag.CropMove;
            else { drag = Drag.CropNew; crop = RectangleF.Empty; }
            Raise();
        }
        RectangleF ClampCrop(RectangleF r, bool move)
        {
            float w = shot.Image.Width, h = shot.Image.Height;
            if (move) return new RectangleF(Math.Max(0, Math.Min(w - r.Width, r.X)), Math.Max(0, Math.Min(h - r.Height, r.Y)), r.Width, r.Height);
            return RectangleF.Intersect(r, new RectangleF(0, 0, w, h));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (shot == null) return;
            PointF p = ToImage(e.Location);
            switch (drag)
            {
                case Drag.None: Cursor = CursorAt(e.Location); return;
                case Drag.Pan:
                    if (hs.Visible) SetBar(hs, panScroll.X - (e.X - panFrom.X));
                    if (vs.Visible) SetBar(vs, panScroll.Y - (e.Y - panFrom.Y));
                    return;
                case Drag.New:
                    if (sel == null)
                    {
                        if (Math.Abs(p.X - from.X) * zoom < 3 && Math.Abs(p.Y - from.Y) * zoom < 3) return;
                        shot.Snapshot();
                        sel = NewMark();
                        shot.Marks.Add(sel);
                    }
                    if (tool == Tool.Arrow || tool == Tool.Leader || tool == Tool.Number)
                    {
                        sel.A = from; sel.B = (ModifierKeys & Keys.Shift) != 0 ? Straight(from, p) : p;
                        sel.Lead = tool == Tool.Number;
                        Remeasure(sel);
                    }
                    else sel.R = Box(from, p, tool == Tool.Circle || (ModifierKeys & Keys.Shift) != 0);
                    break;
                case Drag.CropNew:
                    if (crop.IsEmpty && Math.Abs(p.X - from.X) * zoom < 4 && Math.Abs(p.Y - from.Y) * zoom < 4) return;
                    crop = ClampCrop(Box(from, p, false), false); break;
                case Drag.CropMove: crop = ClampCrop(new RectangleF(cropOrig.X + p.X - from.X, cropOrig.Y + p.Y - from.Y, cropOrig.Width, cropOrig.Height), true); break;
                case Drag.CropSize: crop = ClampCrop(Stretch(cropOrig, handle, p, false), false); break;
                case Drag.Move:
                    if (!Snap(p)) return;
                    sel.Move(orig, p.X - from.X, p.Y - from.Y, labelOnly);
                    if (labelOnly) Remeasure(sel);
                    break;
                case Drag.Size:
                    if (!Snap(p)) return;
                    if (handle >= 10)
                    {
                        PointF fix = handle == 10 ? orig.B : orig.A, q = (ModifierKeys & Keys.Shift) != 0 ? Straight(fix, p) : p;
                        if (handle == 10) sel.A = q; else sel.B = q;
                        Remeasure(sel);
                    }
                    else if (sel.Kind == Tool.Text)
                    {
                        float k = Math.Max(0.2f, (p.Y - orig.R.Y) / Math.Max(1, orig.R.Height));
                        sel.FontPx = Math.Max(8, Math.Min(300, orig.FontPx * k));
                        Remeasure(sel);
                    }
                    else sel.R = Stretch(orig.R, handle, p, sel.Kind == Tool.Circle || (ModifierKeys & Keys.Shift) != 0);
                    break;
            }
            Invalidate();
        }

        Mark NewMark()
        {
            Mark m = new Mark(); m.Kind = tool; m.Width = InkWidth; m.FontPx = FontPx;
            m.Color = tool == Tool.Highlight ? HighColor : InkColor;
            if (tool == Tool.Number) m.Text = shot.NextNumber();
            return m;
        }

        // Shift: 가로·세로·45도로 맞춤
        static PointF Straight(PointF a, PointF b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy), t = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * Math.PI / 4;
            return new PointF(a.X + (float)(Math.Cos(t) * l), a.Y + (float)(Math.Sin(t) * l));
        }

        // 실제로 움직이기 시작할 때 한 번만 되돌리기 기록을 남김
        bool Snap(PointF p)
        {
            if (snapped) return true;
            if (Math.Abs(p.X - from.X) * zoom < 2 && Math.Abs(p.Y - from.Y) * zoom < 2) return false;
            shot.Snapshot(); snapped = true;
            return true;
        }

        public static RectangleF Box(PointF a, PointF b, bool square)
        {
            float w = b.X - a.X, h = b.Y - a.Y;
            if (square) { float m = Math.Max(Math.Abs(w), Math.Abs(h)); w = w < 0 ? -m : m; h = h < 0 ? -m : m; }
            return new RectangleF(Math.Min(a.X, a.X + w), Math.Min(a.Y, a.Y + h), Math.Abs(w), Math.Abs(h));
        }

        public static RectangleF Stretch(RectangleF o, int h, PointF p, bool square)
        {
            if (h == 1 || h == 5) return Box(new PointF(o.X, h == 1 ? o.Bottom : o.Y), new PointF(o.Right, p.Y), false);
            if (h == 3 || h == 7) return Box(new PointF(h == 7 ? o.Right : o.X, o.Y), new PointF(p.X, o.Bottom), false);
            PointF fix = HandleAt(o, (h + 4) % 8);
            return Box(fix, p, square);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool was = drag != Drag.None, made = drag == Drag.New;
            drag = Drag.None;
            if (!was || shot == null) return;
            Mark name = null;
            if (made && sel == null && tool == Tool.Number)      // 끌지 않고 누르면 번호만
            {
                shot.Snapshot();
                sel = NewMark(); sel.A = sel.B = from; Remeasure(sel);
                shot.Marks.Add(sel);
            }
            else if (made && sel != null)
            {
                double w = sel.HasLead ? sel.B.X - sel.A.X : sel.R.Width, h = sel.HasLead ? sel.B.Y - sel.A.Y : sel.R.Height;
                if (Math.Abs(w) * zoom < 4 && Math.Abs(h) * zoom < 4) { shot.Marks.Remove(sel); shot.DropSnapshot(); sel = null; }
                else if (sel.Kind == Tool.Leader) name = sel;
                else if (sel.Kind == Tool.Mosaic && Tell != null) Tell("가렸습니다. 붙여 넣을 때는 Ctrl+C로 다시 복사해야 가린 그림이 들어갑니다");
            }
            shot.Thumb = null; Cursor = CursorAt(e.Location); Raise();
            if (name != null) BeginText(name, false, true);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (shot == null || e.Button != MouseButtons.Left || box != null) return;
            Mark m = MarkAt(e.Location);
            if (m != null && m.HasText && tool != Tool.Crop) { drag = Drag.None; BeginText(m, false); }
        }

        Cursor CursorAt(Point p)
        {
            int h = tool == Tool.Crop ? CropHandle(p) : HandleHit(p);
            if (h >= 10) return Cursors.Hand;
            if (h == 0 || h == 4) return Cursors.SizeNWSE;
            if (h == 2 || h == 6) return Cursors.SizeNESW;
            if (h == 1 || h == 5) return Cursors.SizeNS;
            if (h == 3 || h == 7) return Cursors.SizeWE;
            if (tool == Tool.Crop) return !crop.IsEmpty && crop.Contains(ToImage(p)) ? Cursors.SizeAll : Cursors.Cross;
            Mark m = MarkAt(p);
            if (m != null) return tool == Tool.Text && m.Kind == Tool.Text ? Cursors.IBeam : Cursors.SizeAll;
            return tool == Tool.Select ? Cursors.Default : tool == Tool.Text ? Cursors.IBeam : Cursors.Cross;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (shot == null) return;
            if ((ModifierKeys & Keys.Control) != 0) { StepZoom(e.Delta, e.Location); return; }
            ScrollBar b = (ModifierKeys & Keys.Shift) != 0 || !vs.Visible ? (ScrollBar)hs : vs;
            if (b.Visible) SetBar(b, b.Value - e.Delta * Ui.Px(110) / 120);
        }

        // ---------- 글자 ----------
        void BeginText(Mark m, bool isNew) { BeginText(m, isNew, false); }
        void BeginText(Mark m, bool isNew, bool fresh)
        {
            editing = m; editingNew = isNew; editingFresh = fresh; sel = m;
            box = new TextBox();
            box.Multiline = true; box.WordWrap = false; box.AcceptsReturn = true; box.BorderStyle = BorderStyle.None;
            box.Font = Mark.TextFont((float)(m.FontPx * zoom));
            box.ForeColor = m.Color;
            box.BackColor = m.Color.GetBrightness() > 0.75f ? Color.FromArgb(60, 66, 76) : Color.White;
            box.Text = m.Text.Replace("\n", "\r\n");
            box.TextChanged += delegate { FitBox(); };
            box.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CancelText(); }
                else if (e.KeyCode == Keys.Enter && e.Control) { e.SuppressKeyPress = true; CommitText(); Focus(); }
            };
            FitBox();
            Controls.Add(box); box.BringToFront(); box.Focus(); box.SelectionStart = box.TextLength;
            Raise();
        }

        void FitBox()
        {
            if (box == null) return;
            Size z = TextRenderer.MeasureText(box.Text.Length == 0 || box.Text.EndsWith("\n") ? box.Text + "가" : box.Text, box.Font);
            box.Size = new Size(Math.Max((int)(box.Font.Size * (editing.Kind == Tool.Text ? 5 : 3)), z.Width + (int)box.Font.Size), z.Height + 4);
            RectangleF r = ToView(editing.R);
            bool left = editing.Kind == Tool.Leader && editing.R.Right <= editing.B.X;      // 이름표가 선 왼쪽이면 왼쪽으로 늘어남
            box.Location = new Point((int)(left ? r.Right - box.Width : r.X), (int)(r.Y + (editing.Kind == Tool.Text ? 0 : (r.Height - box.Height) / 2)));
        }

        void EndBox() { TextBox b = box; box = null; editing = null; Controls.Remove(b); b.Dispose(); }
        void CancelText()
        {
            if (box == null) return;
            Mark m = editing;
            EndBox();
            if (editingNew) sel = null;
            if (editingFresh) { shot.Marks.Remove(m); shot.DropSnapshot(); sel = null; }
            Focus(); Raise();
        }

        public void CommitText()
        {
            if (box == null) return;
            string t = box.Text.Replace("\r\n", "\n").TrimEnd('\n', ' ');
            Mark m = editing; bool isNew = editingNew, fresh = editingFresh;
            EndBox();
            if (isNew)
            {
                if (t.Length > 0) { shot.Snapshot(); m.Text = t; Remeasure(m); shot.Marks.Add(m); sel = m; } else sel = null;
            }
            else if (fresh) { m.Text = t; Remeasure(m); }           // 이름을 안 쓰면 선만 남김
            else if (t != m.Text)
            {
                shot.Snapshot();
                if (t.Length == 0 && m.Kind != Tool.Leader) { shot.Marks.Remove(m); sel = null; } else { m.Text = t; Remeasure(m); }
            }
            Raise();
        }

        void Remeasure(Mark m) { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { g.PageUnit = GraphicsUnit.Pixel; m.Measure(g); } }

        // ---------- 명령 ----------
        // 고른 표시가 있으면 그 모양도 함께 바꿈
        public Color CurColor { get { return sel != null && sel.Kind != Tool.Mosaic ? sel.Color : tool == Tool.Highlight ? HighColor : InkColor; } }
        public void SetColor(Color c)
        {
            if (sel != null ? sel.Kind == Tool.Highlight : tool == Tool.Highlight) HighColor = c; else InkColor = c;
            if (box != null) { editing.Color = c; box.ForeColor = c; } else if (sel != null && sel.Kind != Tool.Mosaic) { shot.Snapshot(); sel.Color = c; }
            Raise();
        }
        public void SetWidth(float w) { InkWidth = w; if (sel != null && sel.HasLine && box == null) { shot.Snapshot(); sel.Width = w; } Raise(); }
        public void SetFont(float px)
        {
            FontPx = px;
            if (box != null) { editing.FontPx = px; box.Font = Mark.TextFont((float)(px * zoom)); Remeasure(editing); FitBox(); }
            else if (sel != null && sel.HasText) { shot.Snapshot(); sel.FontPx = px; Remeasure(sel); }
            Raise();
        }
        public void DeleteSelected() { if (sel == null || box != null) return; shot.Snapshot(); shot.Marks.Remove(sel); sel = null; Raise(); }
        public void Nudge(int dx, int dy) { if (sel == null) return; shot.Snapshot(); sel.Move(sel.Clone(), dx, dy, false); Raise(); }
        public void ClearSelection() { if (tool == Tool.Crop) { Tool = Tool.Select; return; } sel = null; Raise(); }
        public void Undo() { if (shot == null) return; CommitText(); sel = null; crop = RectangleF.Empty; shot.Undo(); LayoutBars(); Raise(); }
        public void Redo() { if (shot == null) return; CommitText(); sel = null; crop = RectangleF.Empty; shot.Redo(); LayoutBars(); Raise(); }
        protected override bool IsInputKey(Keys k) { return true; }
    }
}
