using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LiteCapture
{
    // 화면 한 장 (24비트 BGR, 줄 사이 빈칸 없음)
    class Frame
    {
        public const int Bins = 48;
        public int W, H;
        public byte[] Px;
        public byte[] Sig;      // 줄마다 48칸으로 나눈 평균 밝기
        public bool[] Info;     // 글자·선이 있는 줄인지 (빈 줄이면 false)

        public Frame(int w, int h) { W = w; H = h; Px = new byte[w * 3 * h]; }

        public static Frame From(Bitmap b, Rectangle r)
        {
            Frame f = new Frame(r.Width, r.Height);
            BitmapData d = b.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try { for (int y = 0; y < f.H; y++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), f.Px, y * f.W * 3, f.W * 3); }
            finally { b.UnlockBits(d); }
            return f;
        }

        public Frame Crop(Rectangle r)
        {
            Frame f = new Frame(r.Width, r.Height);
            for (int y = 0; y < r.Height; y++) Buffer.BlockCopy(Px, ((y + r.Y) * W + r.X) * 3, f.Px, y * r.Width * 3, r.Width * 3);
            return f;
        }

        // 비교에 쓸 줄 정보. 오른쪽 끝(스크롤 막대)과 왼쪽 끝은 뺌
        public void Analyze(int edge)
        {
            if (Sig != null) return;
            int x0 = Math.Min(4, W / 20), x1 = Math.Max(x0 + Bins, W - edge);
            if (x1 > W) x1 = W;
            Sig = new byte[H * Bins];
            Info = new bool[H];
            int span = x1 - x0;
            int[] from = new int[Bins + 1];
            for (int i = 0; i <= Bins; i++) from[i] = x0 + span * i / Bins;
            for (int y = 0; y < H; y++)
            {
                int row = y * W * 3, min = 255, max = 0;
                for (int b = 0; b < Bins; b++)
                {
                    int sum = 0, n = from[b + 1] - from[b];
                    for (int x = from[b]; x < from[b + 1]; x++)
                    {
                        int p = row + x * 3;
                        int l = (Px[p] * 29 + Px[p + 1] * 150 + Px[p + 2] * 77) >> 8;
                        sum += l;
                        if (l < min) min = l;
                        if (l > max) max = l;
                    }
                    Sig[y * Bins + b] = (byte)(n > 0 ? sum / n : 0);
                }
                Info[y] = max - min > 20;
            }
        }
    }

    // 겹치는 부분을 찾아 여러 화면을 한 장으로 이어 붙임
    class Stitcher
    {
        public const int Tol = 5;
        public readonly int MaxHeight;
        public readonly int Edge;                 // 비교에서 뺄 오른쪽 폭
        public int Joins, Seams;                  // 이은 횟수, 겹침을 못 찾고 그대로 붙인 횟수
        public int LastShift;                     // 마지막으로 찾은 이동 거리
        public bool Full;                         // 최대 길이에 닿음
        public int HeaderRows, FooterRows = -1;   // 따라다니는 머리글·바닥글 높이
        Frame last;
        int width;
        long lastTop, covered;                    // 문서 기준: 마지막 화면의 위쪽 위치, 여기까지 붙였음
        readonly List<byte[]> parts = new List<byte[]>();
        readonly int[] barMiss;
        long barRows;

        public Stitcher(Frame first, int edge, int maxHeight)
        {
            Edge = edge;
            MaxHeight = maxHeight;
            last = first;
            width = first.W;
            last.Analyze(edge);
            barMiss = new int[Math.Min(Edge + 8, width / 3)];
        }

        public int Height { get { return (int)Math.Min(int.MaxValue, lastTop + last.H); } }
        public Frame Last { get { return last; } }

        static bool RowSame(Frame a, int ya, Frame b, int yb)
        {
            int p = ya * Frame.Bins, q = yb * Frame.Bins;
            for (int i = 0; i < Frame.Bins; i++)
            {
                int d = a.Sig[p + i] - b.Sig[q + i];
                if (d > Tol || d < -Tol) return false;
            }
            return true;
        }

        // 두 화면이 같은지 (커서 깜빡임 정도의 차이는 무시)
        public static bool Same(Frame a, Frame b, double need) { return SameRate(a, b) >= need; }

        public static bool Blank(Frame f)
        {
            for (int y = 0; y < f.H; y++) if (f.Info[y]) return false;
            return true;
        }

        public static double SameRate(Frame a, Frame b)
        {
            int all = 0, eq = 0;
            for (int y = 0; y < a.H; y++)
            {
                if (!a.Info[y] && !b.Info[y])
                {
                    // 빈 줄끼리도 색이 다르면 바뀐 것
                    if (Math.Abs(a.Sig[y * Frame.Bins] - b.Sig[y * Frame.Bins]) <= Tol) continue;
                }
                all++;
                if (RowSame(a, y, b, y)) eq++;
            }
            return all == 0 ? 1 : (double)eq / all;
        }

        // 문서 바탕색: 빈 줄에서 가장 흔한 밝기
        static int Paper(Frame f)
        {
            int[] n = new int[256];
            for (int y = 0; y < f.H; y++) if (!f.Info[y]) n[f.Sig[y * Frame.Bins + Frame.Bins / 2]]++;
            int k = 0;
            for (int i = 1; i < 256; i++) if (n[i] > n[k]) k = i;
            return n[k] > 0 ? k : -1;
        }

        // 바탕이 아닌 줄(글자·선·색 띠)인지. 같은 자리에 빈 줄이 겹친 것은 붙박이로 보지 않음
        static bool Solid(Frame f, int y, int paper)
        {
            return f.Info[y] || Math.Abs(f.Sig[y * Frame.Bins + Frame.Bins / 2] - paper) > Tol;
        }

        // 위·아래에 붙박인 줄 수
        static int FixedTop(Frame a, Frame b)
        {
            int paper = Paper(a);
            int cap = a.H * 2 / 5, r = 0;
            for (int y = 0; y < cap && RowSame(a, y, b, y); y++) if (Solid(a, y, paper)) r = y + 1;
            return r;
        }

        static int FixedBottom(Frame a, Frame b)
        {
            int paper = Paper(a);
            int cap = a.H * 2 / 5, r = 0;
            for (int i = 0; i < cap && RowSame(a, a.H - 1 - i, b, b.H - 1 - i); i++) if (Solid(a, a.H - 1 - i, paper)) r = i + 1;
            return r;
        }

        // 아래로 몇 픽셀 움직였는지. 못 찾으면 -1
        public static int FindShift(Frame a, Frame b, int top, int bottom, int expected, bool guess, out double score)
        {
            int d = FindShift(a, b, top, bottom, expected, guess, 0, out score);
            if (d < 0) d = FindShift(a, b, top, bottom, expected, guess, 8, out score);   // 움직이는 그림 등이 섞이면 느슨하게
            return d;
        }

        static int FindShift(Frame a, Frame b, int top, int bottom, int expected, bool guess, int loose, out double score)
        {
            score = 0;
            int n = a.H - top - bottom;
            if (n < 24) return -1;
            // 움직이지 않은 세로줄(고정된 옆 메뉴)은 비교에서 뺌
            bool[] use = new bool[Frame.Bins];
            int used = 0;
            for (int c = 0; c < Frame.Bins; c++)
            {
                int diff = 0;
                for (int y = top; y < top + n; y++)
                    if (Math.Abs(a.Sig[y * Frame.Bins + c] - b.Sig[y * Frame.Bins + c]) > Tol) diff++;
                if (diff > Math.Max(1, n / 200)) { use[c] = true; used++; }
            }
            if (used == 0) return -1;
            int[] cols = new int[used];
            for (int c = 0, k = 0; c < Frame.Bins; c++) if (use[c]) cols[k++] = c;
            // 쓰는 칸 안에 내용이 있는 줄만 증거로 셈
            bool[] ia = Busy(a, cols), ib = Busy(b, cols);
            int allowBad = loose > 0 ? used / loose : 0;
            int minOverlap = Math.Max(16, n / 12);
            double[] sc = new double[n];
            bool blankOk = false;
            int fewAt = -1, few = 0;   // 증거가 몇 줄뿐이지만 모두 맞는 위치
            double best = 0;
            for (int d = 1; d <= n - minOverlap; d++)
            {
                int total = 0, eq = 0, len = n - d;
                for (int i = 0; i < len; i++)
                {
                    int ya = top + d + i, yb = top + i;
                    bool plain = !ia[ya] && !ib[yb];
                    int p = ya * Frame.Bins, q = yb * Frame.Bins, bad = 0;
                    for (int k = 0; k < cols.Length; k++)
                    {
                        int df = a.Sig[p + cols[k]] - b.Sig[q + cols[k]];
                        if (df > Tol || df < -Tol) { if (++bad > allowBad) break; }
                    }
                    if (plain && bad <= allowBad) continue;   // 빈 줄끼리 같은 것은 증거가 아님
                    total++;
                    if (bad <= allowBad) eq++;
                    // 앞의 1/4을 봤는데 거의 안 맞으면 그만
                    if (total == 64 && eq < 12) break;
                }
                double s = total >= 6 ? (double)eq / total : 0;
                sc[d] = s;
                // 겹치는 곳이 거의 빈 종이라 증거가 모자라도, 휠 한 칸 거리로 짐작한 위치와 어긋나지 않으면 인정
                if (guess && total < 6 && total > few && eq == total) { few = total; fewAt = d; }
                if (guess && d == expected && total < 6 && eq == total) blankOk = true;
                if (s > best) best = s;
            }
            score = best;
            if (best < 0.6) return fewAt > 0 ? fewAt : blankOk ? expected : -1;
            // 점수가 비슷하면 지난번 이동 거리와 가까운 쪽 (같은 모양이 되풀이되는 표)
            int pick = -1;
            for (int d = 1; d < n; d++)
            {
                if (sc[d] < best - 0.015) continue;
                if (pick < 0 || (expected > 0 && Math.Abs(d - expected) < Math.Abs(pick - expected))) pick = d;
            }
            return pick;
        }

        static bool[] Busy(Frame f, int[] cols)
        {
            bool[] r = new bool[f.H];
            for (int y = 0; y < f.H; y++)
            {
                if (!f.Info[y]) continue;
                int min = 255, max = 0, up = 0;
                int p = y * Frame.Bins;
                for (int k = 0; k < cols.Length; k++)
                {
                    int v = f.Sig[p + cols[k]];
                    if (v < min) min = v;
                    if (v > max) max = v;
                    if (y > 0) up = Math.Max(up, Math.Abs(v - f.Sig[p - Frame.Bins + cols[k]]));
                }
                r[y] = max - min > Tol || up > Tol;
            }
            return r;
        }

        // 첫 스크롤에서 본문은 움직였는데 그대로 있는 옆 패널(PDF 쪽 미리보기, 옆 메뉴)을 찾아 본문만의 범위를 돌려줌.
        // 옆 패널이 없으면 Empty. 패널이 있으면 그 화면의 도구 줄·바닥 줄도 뺌
        public static Rectangle MainArea(Frame a, Frame b, int edge)
        {
            a.Analyze(edge); b.Analyze(edge);
            double s;
            int top = FixedTop(a, b), bot = FixedBottom(a, b);
            int d = FindShift(a, b, top, bot, 0, false, out s);
            if (d < 1 || s < 0.75) return Rectangle.Empty;
            int w = a.W, y0 = top, y1 = a.H - bot, rows = y1 - y0;
            bool[] still = new bool[w], apart = new bool[w];
            int[] bands = new int[w];                 // 세로를 8칸으로 나눠, 따로 노는 내용이 있는 칸
            for (int x = 0; x < w; x++)
            {
                int m0 = 0, md = 0;
                for (int y = y0; y < y1; y++)
                {
                    int q = (y * w + x) * 3 + 1;
                    if (Math.Abs(a.Px[q] - b.Px[q]) > 16) m0++;
                    if (y + d < y1 && Math.Abs(a.Px[q + d * w * 3] - b.Px[q]) > 16) { md++; bands[x] |= 1 << ((y - y0) * 8 / rows); }
                }
                still[x] = m0 <= rows / 200;
                apart[x] = still[x] && md > Math.Max(4, rows / 80);   // 그대로 있고, 본문과 함께 움직이지도 않음
            }
            int l = Side(a, b, still, apart, bands, 0, 1, y0, y1), r = w - 1 - Side(a, b, still, apart, bands, w - 1, -1, y0, y1);
            if (l == 0 && r == w - 1) return Rectangle.Empty;
            Rectangle c = Rectangle.FromLTRB(l, 0, r + 1, a.H);
            if (c.Width < Math.Max(160, w / 4)) return Rectangle.Empty;
            Frame ca = a.Crop(c), cb = b.Crop(c);
            ca.Analyze(edge); cb.Analyze(edge);
            top = FixedTop(ca, cb); bot = FixedBottom(ca, cb);
            return new Rectangle(c.X, top, c.Width, a.H - top - bot);
        }

        // 한쪽 끝에서부터 뺄 폭
        static int Side(Frame a, Frame b, bool[] still, bool[] apart, int[] bands, int from, int dir, int y0, int y1)
        {
            int w = a.W, lim = w * 6 / 10, last = -1, n = 0, seen = 0, skip = dir < 0 ? 40 : 0;
            int k = 0;
            for (; k < lim; k++)
            {
                int x = from + dir * k;
                if (!still[x]) { if (k < skip) continue; break; }     // 오른쪽 끝의 스크롤 막대는 건너뜀
                if (apart[x]) { n++; last = k; seen |= bands[x]; }
            }
            int tall = 0;
            for (int i = 0; i < 8; i++) if ((seen & (1 << i)) != 0) tall++;
            if (n < 24 || tall < 3) return 0;      // 번역 팝업·상담 단추처럼 작은 것은 옆 패널이 아님
            // 패널 바탕이 끝나는 경계까지 넓힘
            for (int j = last + 1; j < k - 1; j++)
            {
                int diff = 0, x = from + dir * j;
                for (int y = y0; y < y1; y += 4) if (Math.Abs(a.Px[(y * w + x) * 3 + 1] - a.Px[(y * w + x + dir) * 3 + 1]) > 6) diff++;
                if (diff > (y1 - y0) / 4 * 0.7) return j + 1;
            }
            return last + 1;
        }

        public enum Step { Added, NoMove, NoMatch, Full }

        // 스크롤한 뒤의 화면을 이어 붙임
        public Step Add(Frame f, int expected, bool guess)
        {
            f.Analyze(Edge);
            double still = SameRate(last, f);
            if (still >= 0.985) return Step.NoMove;
            int top = FixedTop(last, f), bot = FixedBottom(last, f);
            double s;
            int d = FindShift(last, f, top, bot, expected, guess, out s);
            if (d < 0 && (top > 0 || bot > 0)) { d = FindShift(last, f, 0, 0, expected, guess, out s); if (d > 0) { top = 0; bot = 0; } }
            if (d < 0) return still >= 0.8 ? Step.NoMove : Step.NoMatch;   // 커서 깜빡임처럼 한 부분만 바뀐 것은 멈춘 화면
            CountBar(last, f, top, bot, d);
            Commit(f, top, bot, d);
            LastShift = d;
            return Full ? Step.Full : Step.Added;
        }

        // 겹치는 곳이 없을 때(쪽 단위로 넘어가는 문서) 통째로 이어 붙임
        public Step AddWhole(Frame f)
        {
            f.Analyze(Edge);
            int top = FixedTop(last, f), bot = FixedBottom(last, f);
            Seams++;
            Commit(f, top, bot, f.H - top - bot);
            return Full ? Step.Full : Step.Added;
        }

        // 화면이 마지막으로 붙인 곳보다 위에 있는지 (되돌아가다 지나친 경우)
        public bool Above(Frame f)
        {
            f.Analyze(Edge);
            double s;
            return FindShift(f, last, FixedTop(last, f), FixedBottom(last, f), 0, false, out s) > 0;
        }

        void Commit(Frame f, int top, int bot, int d)
        {
            FooterRows = FooterRows < 0 ? bot : Math.Min(FooterRows, bot);
            HeaderRows = Joins == 0 ? top : Math.Min(HeaderRows, top);
            TakeUntil(last, lastTop, last.H - FooterRows);
            lastTop += d;
            last = f;
            Joins++;
            if (lastTop + f.H >= MaxHeight) Full = true;
        }

        // 화면 f에서 아직 안 붙인 줄을 end줄까지 붙임
        void TakeUntil(Frame f, long docTop, int end)
        {
            int from = (int)Math.Max(0, covered - docTop);
            if (from >= end) return;
            byte[] part = new byte[(end - from) * width * 3];
            Buffer.BlockCopy(f.Px, from * width * 3, part, 0, part.Length);
            parts.Add(part);
            covered = docTop + end;
        }

        // 오른쪽 끝에서 내용과 함께 움직이지 않는 세로띠(스크롤 막대)를 찾기 위한 집계
        void CountBar(Frame a, Frame b, int top, int bot, int d)
        {
            int n = a.H - top - bot - d;
            if (n < 24) return;
            for (int i = 0; i < n; i += 2)
            {
                int pa = (top + d + i) * width * 3, pb = (top + i) * width * 3;
                for (int k = 0; k < barMiss.Length; k++)
                {
                    int x = (width - 1 - k) * 3;
                    int df = Math.Abs(a.Px[pa + x + 1] - b.Px[pb + x + 1]);
                    if (df > 24) barMiss[k]++;
                }
                barRows++;
            }
        }

        // 잘라 낼 스크롤 막대 폭 (없으면 0)
        int BarWidth()
        {
            if (barRows < 40) return 0;
            int outer = -1, inner = -1;
            for (int k = 0; k < barMiss.Length; k++)
                if (barMiss[k] > barRows / 60) { if (inner < 0) inner = k; outer = k; }
            if (outer < 0 || outer - inner < 3 || inner > barMiss.Length / 2 || outer >= barMiss.Length - 2) return 0;
            return Math.Min(outer + 1 + Math.Max(2, inner), barMiss.Length);
        }

        public Bitmap Finish()
        {
            TakeUntil(last, lastTop, last.H);
            last = null;
            int bar = BarWidth(), w = width - bar;
            long hh = covered;
            int h = (int)Math.Min(hh, MaxHeight);
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                int y = 0;
                for (int i = 0; i < parts.Count; i++)
                {
                    int rows = parts[i].Length / (width * 3);
                    for (int r = 0; r < rows && y < h; r++, y++)
                        Marshal.Copy(parts[i], r * width * 3, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), w * 3);
                    parts[i] = null;   // 쓴 만큼 메모리를 비움
                }
            }
            finally { bmp.UnlockBits(d); }
            parts.Clear();
            return bmp;
        }
    }
}
