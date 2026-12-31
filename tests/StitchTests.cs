using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace LiteCapture
{
    // 가짜 문서를 스크롤해 가며 이어 붙인 결과를 원본과 픽셀 단위로 비교
    class FakeDoc : IScrollTarget
    {
        public Bitmap Doc; public int W, H, Pos, Notch = 100, Header, Footer, Side, Bar, Anim, PageSnap, SideMove, Popup;
        public Bitmap HeadImg, FootImg, SideImg;
        int target, tick;
        public int Max { get { return Math.Max(0, Doc.Height - (H - Header - Footer)); } }
        public void Scroll(int n)
        {
            if (PageSnap > 0) target = Math.Max(0, Math.Min(Max, target + Math.Sign(n) * PageSnap * Math.Max(1, Math.Abs(n) > 5 ? 99 : 1)));
            else target = Math.Max(0, Math.Min(Max, target + n * Notch));
        }
        public void Sleep(int ms) { int d = target - Pos; Pos += Math.Abs(d) < 8 || PageSnap > 0 ? d : d / 2; }   // 부드러운 스크롤 흉내
        public bool NextSpot() { return false; }
        public int StopAfter = int.MaxValue, Grabs;
        public bool Stopped { get { return Grabs > StopAfter; } }
        public Frame Grab()
        {
            Grabs++; tick++;
            using (Bitmap b = new Bitmap(W, H, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(b))
            {
                g.PixelOffsetMode = PixelOffsetMode.Half; g.InterpolationMode = InterpolationMode.NearestNeighbor;
                int vh = H - Header - Footer;
                g.Clear(Color.White);
                g.DrawImage(Doc, new Rectangle(Side, Header, Doc.Width, vh), new Rectangle(0, Pos, Doc.Width, vh), GraphicsUnit.Pixel);
                if (Header > 0) g.DrawImageUnscaled(HeadImg, 0, 0);
                if (Side > 0) g.DrawImageUnscaled(SideImg, 0, Header - (SideMove > 0 ? Pos / 800 * SideMove : 0));
                if (Side > 0 && Header > 0) g.DrawImageUnscaled(HeadImg, 0, 0);
                if (Footer > 0) g.DrawImageUnscaled(FootImg, 0, H - Footer);
                if (Bar > 0)
                {
                    g.FillRectangle(Brushes.WhiteSmoke, W - Bar, 0, Bar, H);
                    int th = Math.Max(20, H * vh / Doc.Height);
                    g.FillRectangle(Brushes.Gray, W - Bar + 3, (H - th) * Pos / Math.Max(1, Max), Bar - 6, th);
                }
                if (Popup > 0) { g.FillRectangle(Brushes.Gainsboro, W - Popup - 20, 6, Popup, 80); g.DrawString("Translate", SystemFonts.DefaultFont, Brushes.Black, W - Popup, 30); }
                if (Anim > 0) g.FillRectangle(tick % 2 == 0 ? Brushes.Black : Brushes.White, W / 2, H / 2, 2, Anim);   // 깜빡이는 커서
                return Frame.From(b, new Rectangle(0, 0, W, H));
            }
        }
    }

    static class StitchTests
    {
        static int fail;
        public static Bitmap Text(int w, int h, int seed, int kind)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            Random r = new Random(seed);
            using (Graphics g = Graphics.FromImage(b))
            using (Font f = new Font(FontFamily.GenericSansSerif, 15, GraphicsUnit.Pixel))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.Clear(Color.White);
                if (kind == 2) { for (int y = 0; y < h; y += 28) g.DrawLine(Pens.Gray, 10, y, w - 10, y); }   // 같은 칸이 되풀이되는 표
                for (int y = 8; y < h - 20; y += 28)
                {
                    if (kind == 1 && r.Next(4) == 0) { y += r.Next(300); continue; }   // 빈 곳이 많은 문서
                    if (kind == 2) { g.DrawString((r.Next(3) == 0 ? r.Next(100, 99999).ToString("N0") : "-"), f, Brushes.Black, 30 + r.Next(3) * 200, y); continue; }
                    string s = "";
                    for (int i = r.Next(4, 14); i > 0; i--) s += "abcdefgh ijklmnop qrstuvwx".Substring(r.Next(18), r.Next(2, 8)) + " ";
                    g.DrawString(s, f, r.Next(6) == 0 ? Brushes.Blue : Brushes.Black, 12, y);
                }
                if (kind == 0) g.FillRectangle(Brushes.SteelBlue, 40, h / 2, w / 2, 260);
            }
            return b;
        }

        public static Bitmap Lines(string[] t)
        {
            Bitmap b = new Bitmap(760, 40 + t.Length * 44, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(b)) using (Font f = new Font(Ui.Family, 18, GraphicsUnit.Pixel)) { g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit; g.Clear(Color.White); for (int i = 0; i < t.Length; i++) g.DrawString(t[i], f, Brushes.Black, 24, 20 + i * 44); }
            return b;
        }

        static void Check(string name, FakeDoc d, bool slow)
        {
            ScrollOptions o = new ScrollOptions(); o.Slow = slow;
            DateTime t0 = DateTime.Now;
            ScrollResult r = new ScrollCapture(d, o).Run();
            Bitmap a = r.Image;
            if (d.Side > 0) { d.Header = d.Footer = 0; d.W -= d.Side; d.Side = 0; }   // 옆 패널이 있으면 본문만 남아야 함
            int wantH = d.Header + d.Doc.Height + d.Footer;
            long bad = 0, all = 0;
            if (a.Height == wantH)
            {
                Frame x = Frame.From(a, new Rectangle(0, 0, a.Width, a.Height));
                Frame y = Frame.From(d.Doc, new Rectangle(0, 0, d.Doc.Width, d.Doc.Height));
                int cols = Math.Min(d.Doc.Width, a.Width - d.Side);
                for (int j = 0; j < y.H; j++)
                    for (int i = 0; i < cols; i++)
                    {
                        all++;
                        if (d.Bar > 0 && d.Side + i >= d.W - d.Bar) continue;
                        if (Math.Abs(x.Px[((j + d.Header) * x.W + i + d.Side) * 3 + 1] - y.Px[(j * y.W + i) * 3 + 1]) > 8) bad++;
                    }
            }
            bool ok = a.Height == wantH && (d.Bar > 0 || a.Width == d.W) && bad <= (d.Anim > 0 || d.Popup > 0 ? 40000 : 0) && (d.Bar == 0 || a.Width <= d.W - d.Bar + 3);
            // 한 화면이 넘는 여백은 길이가 조금 달라질 수 있음 → 내용이 있는 줄이 빠짐·겹침 없이 모두 그대로인지 봄
            if (!ok && name.StartsWith("빈 곳") && Math.Abs(a.Height - wantH) < d.H) { ok = Lines(a) == Lines(d.Doc); name += " (여백 길이만 다름)"; }
            if (!ok) fail++;
            Console.WriteLine((ok ? "통과 " : "실패 ") + name + " — 결과 " + a.Width + "x" + a.Height + ", 기대 높이 " + wantH + ", 다른 픽셀 " + bad + ", 이음매 " + r.Seams + ", 화면 " + d.Grabs + "장, " + (int)(DateTime.Now - t0).TotalMilliseconds + "ms");
        }

        static string Lines(Bitmap b)
        {
            Frame f = Frame.From(b, new Rectangle(0, 0, b.Width, b.Height)); f.Analyze(30);
            System.Text.StringBuilder t = new System.Text.StringBuilder();
            for (int y = 0; y < f.H; y++) if (f.Info[y]) { int h = 17; for (int i = 0; i < f.W * 3; i++) h = unchecked(h * 31 + f.Px[y * f.W * 3 + i]); t.Append(h).Append(','); }
            return t.ToString();
        }

        static FakeDoc New(int w, int h, int docH, int kind, int seed)
        {
            FakeDoc d = new FakeDoc(); d.W = w; d.H = h; d.Doc = Text(w, docH, seed, kind); return d;
        }

        public static int Run()
        {
            Check("일반 문서", New(900, 700, 6000, 0, 1), false);
            FakeDoc d = New(900, 700, 5000, 0, 2); d.Pos = 2500; d.Scroll(25); Check("중간에서 시작해도 맨 위부터", d, false);
            d = New(1000, 800, 7000, 0, 3); d.Header = 64; d.Footer = 48; d.HeadImg = Bar(1000, 64, "HEADER fixed"); d.FootImg = Bar(1000, 48, "FOOTER fixed"); Check("붙박이 머리글·바닥글", d, false);
            d = New(700, 800, 7000, 0, 4); d.W = 1000; d.Side = 220; d.Header = 50; d.HeadImg = Bar(1000, 50, "HEADER"); d.SideImg = Text(220, 750, 9, 0); Check("붙박이 옆 메뉴는 빼고 본문만", d, false);
            d = New(800, 800, 9000, 0, 31); d.W = 1080; d.Side = 280; d.Header = 56; d.Bar = 15; d.SideMove = 70; d.HeadImg = Bar(1080, 56, "PDF toolbar  1 / 8"); d.SideImg = Text(280, 3000, 9, 0); Check("쪽 미리보기가 따로 움직이는 PDF 화면", d, false);
            d = New(900, 700, 6000, 0, 5); d.Bar = 15; Check("스크롤 막대 잘라내기", d, false);
            Check("빈 곳이 많은 문서", New(900, 900, 9000, 1, 6), false);
            for (int i = 0; i < 40; i++) Check("빈 곳이 많은 문서 " + (i + 2), New(900, 600 + i % 13 * 40, 6000 + i * 131, 1, 100 + i), false);
            d = New(1000, 800, 7000, 0, 41); d.Popup = 280; Check("오른쪽 위 작은 팝업", d, false);
            Check("칸이 되풀이되는 표", New(900, 700, 6000, 2, 7), false);
            d = New(900, 700, 6000, 0, 8); d.Anim = 18; Check("깜빡이는 커서", d, false);
            d = New(900, 400, 5000, 0, 10); d.Notch = 173; Check("한 칸 이동이 큰 프로그램", d, false);
            d = New(800, 600, 4800, 0, 11); d.PageSnap = 600; Check("쪽 단위로 넘어가는 문서", d, false);
            d = New(800, 600, 600, 0, 12); Check("스크롤이 없는 화면", d, false);
            d = New(900, 700, 640, 0, 13); d.H = 640; Check("화면에 다 들어오는 문서", d, false);
            d = New(1900, 1000, 30000, 0, 14); Check("긴 문서(30,000픽셀)", d, true);
            // 한 화면보다 조금만 긴 문서
            Check("조금만 스크롤되는 문서", New(900, 700, 737, 0, 15), false);
            Console.WriteLine(fail == 0 ? "이어 붙이기 시험 모두 통과" : "실패 " + fail + "건");
            return fail;
        }

        static Bitmap Bar(int w, int h, string s)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(b)) using (Font f = new Font(FontFamily.GenericSansSerif, 18, GraphicsUnit.Pixel)) { g.Clear(Color.Navy); g.DrawString(s, f, Brushes.White, 10, h / 2 - 12); }
            return b;
        }
    }
}
