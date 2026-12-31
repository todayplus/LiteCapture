using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;

namespace LiteCapture
{
    // 스크롤 캡처가 다루는 대상. 시험에서는 가짜 문서로 바꿔 씀
    interface IScrollTarget
    {
        Frame Grab();
        void Scroll(int notches);          // +는 아래로, -는 위로
        bool NextSpot();                   // 스크롤이 안 먹으면 마우스 위치를 바꿔 봄
        bool Stopped { get; }
        void Sleep(int ms);
    }

    class ScrollOptions
    {
        public bool FromTop = true;
        public bool Slow;
        public int MaxHeight = 60000;
        public int Edge = 30;
    }

    class ScrollResult
    {
        public Bitmap Image;
        public bool Moved, Stopped, Full;
        public int Seams;
    }

    // 문서 전체 캡처: 맨 위로 올린 뒤 아래로 내리며 찍어 이어 붙임
    class ScrollCapture
    {
        readonly IScrollTarget t;
        readonly ScrollOptions o;
        public Action<int> Progress;

        public ScrollCapture(IScrollTarget target, ScrollOptions opt) { t = target; o = opt; }

        Rectangle crop;      // 옆 패널을 뺀 본문 범위 (없으면 Empty)

        Frame Grab() { Frame f = t.Grab(); if (!crop.IsEmpty) f = f.Crop(crop); f.Analyze(o.Edge); return f; }

        // 스크롤이 시작될 때까지, 그다음 멈출 때까지 기다린 화면
        Frame Settle(Frame before)
        {
            int step = o.Slow ? 90 : 45, waited = 0;
            int startLimit = o.Slow ? 1300 : 500, limit = o.Slow ? 4500 : 1800;
            Frame cur = Grab();
            while (Stitcher.Same(before, cur, 0.985) && waited < startLimit)
            {
                if (t.Stopped) return cur;
                t.Sleep(step); waited += step;
                cur = Grab();
            }
            int calm = 0, need = o.Slow ? 4 : 2;
            waited = 0;
            while (calm < need && waited < limit && !t.Stopped)
            {
                t.Sleep(step); waited += step;
                Frame next = Grab();
                calm = Stitcher.Same(cur, next, 0.999) ? calm + 1 : 0;
                cur = next;
            }
            return cur;
        }

        Frame GoTop(Frame cur)
        {
            int still = 0;
            for (int i = 0; i < 400 && still < 2 && !t.Stopped; i++)
            {
                t.Scroll(-30);
                Frame f = Settle(cur);
                still = Stitcher.Same(cur, f, 0.85) ? still + 1 : 0;   // 커서 깜빡임 정도는 멈춘 것으로 봄
                cur = f;
            }
            return cur;
        }

        public ScrollResult Run()
        {
            ScrollResult res = new ScrollResult();
            Frame first = Grab();
            if (o.FromTop) first = GoTop(first);
            // 이 폭에서 메모리를 지나치게 쓰지 않는 길이까지만
            int maxH = (int)Math.Min(o.MaxHeight, 110000000L / Math.Max(1, first.W));
            Stitcher st = new Stitcher(first, o.Edge, maxH);
            int notches = 1, best = 1, still = 0;
            double per = 0;      // 휠 한 칸에 움직이는 픽셀
            int hidden = 0;      // 온통 빈 화면에서 내려가 눈에 안 보인 칸 수
            while (!t.Stopped)
            {
                t.Scroll(notches);
                Frame f = Settle(st.Last);
                if (st.Joins == 0 && crop.IsEmpty)
                {
                    Rectangle main = Stitcher.MainArea(st.Last, f, o.Edge);
                    if (!main.IsEmpty) { crop = main; st = new Stitcher(st.Last.Crop(main), o.Edge, maxH); f = f.Crop(main); }
                }
                Stitcher.Step r = st.Add(f, (int)Math.Round(per * (notches + hidden)), notches == 1 || hidden > 0);
                if (r == Stitcher.Step.NoMove)
                {
                    if (st.Joins == 0 && t.NextSpot()) continue;
                    if (Stitcher.Blank(f)) hidden += notches;
                    if (++still >= (Stitcher.Blank(f) ? 10 : 2)) break;   // 온통 빈 화면이면 조금 더 내려 봄
                    continue;
                }
                still = 0;
                int skipped = hidden; hidden = 0;
                if (r == Stitcher.Step.NoMatch)
                {
                    if (t.Stopped) break;
                    if (notches > 1)
                    {
                        // 너무 많이 내려가 겹치는 곳이 없음 → 되돌아가 조금씩
                        t.Scroll(-notches);
                        f = Settle(f);
                        // 문서 끝이라 덜 내려갔던 경우 마지막 위치보다 위로 올라가므로, 한 칸씩 다시 맞춤
                        for (int k = 0; k < 40 && !t.Stopped && !Stitcher.Same(st.Last, f, 0.985) && st.Above(f); k++) { t.Scroll(1); f = Settle(f); }
                        if (!Stitcher.Same(st.Last, f, 0.985)) st.Add(f, 0, false);
                        notches = Math.Max(1, notches / 3);
                        continue;
                    }
                    r = st.AddWhole(f);
                }
                else if (st.LastShift > 0)
                {
                    int view = f.H - st.HeaderRows - Math.Max(0, st.FooterRows);
                    if (skipped == 0 && (st.Joins == 1 || st.LastShift > per * notches * 0.8)) per = (double)st.LastShift / notches;
                    if (st.Joins == 1) notches = best = Math.Max(1, Math.Min(12, (int)(view * 0.68 / Math.Max(1, per))));
                    else if (st.LastShift > view * 0.85) notches = best = Math.Max(1, notches - 1);
                    else if (notches < best) notches = Math.Min(best, notches * 2);
                }
                res.Moved = true;
                if (Progress != null) Progress(st.Height);
                if (r == Stitcher.Step.Full) { res.Full = true; break; }
            }
            res.Stopped = t.Stopped;
            res.Seams = st.Seams;
            res.Image = st.Finish();
            return res;
        }
    }

    // 진짜 화면
    class ScreenTarget : IScrollTarget, IDisposable
    {
        readonly Rectangle r;
        readonly Bitmap buf;
        readonly Graphics g;
        int spot;
        Point at;
        volatile bool stop;

        public ScreenTarget(Rectangle region)
        {
            r = region;
            buf = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
            g = Graphics.FromImage(buf);
            at = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            Native.GetAsyncKeyState(0x1B);   // 앞서 눌렀던 Esc 기록을 비움
        }

        public Point At { get { return at; } }
        public void Stop() { stop = true; }

        public Frame Grab()
        {
            g.CopyFromScreen(r.Location, Point.Empty, r.Size, CopyPixelOperation.SourceCopy);
            return Frame.From(buf, new Rectangle(0, 0, r.Width, r.Height));
        }

        public void Scroll(int n)
        {
            // Ctrl을 누른 채 휠을 돌리면 확대·축소가 되므로 손을 뗄 때까지 기다림
            for (int i = 0; i < 100 && (Native.KeyDown(0x11) || Native.KeyDown(0x10) || Native.KeyDown(0x12)); i++) Thread.Sleep(30);
            Native.SetCursorPos(at.X, at.Y);
            int dir = n > 0 ? -120 : 120;
            for (int i = 0; i < Math.Abs(n) && !Stopped; i++)
            {
                if (!Native.Wheel(dir)) throw new InvalidOperationException("마우스 휠 신호를 보내지 못했습니다. 관리자 권한으로 실행된 프로그램은 자동 스크롤할 수 없습니다.");
                if (i % 4 == 3) Thread.Sleep(5);
            }
        }

        public bool NextSpot()
        {
            double[,] p = { { 0.30, 0.70 }, { 0.72, 0.30 } };
            if (spot >= 2) return false;
            at = new Point(r.X + (int)(r.Width * p[spot, 0]), r.Y + (int)(r.Height * p[spot, 1]));
            spot++;
            return true;
        }

        public bool Stopped
        {
            get
            {
                if (!stop && (Native.GetAsyncKeyState(0x1B) & 0x8001) != 0) stop = true;   // Esc
                return stop;
            }
        }

        public void Sleep(int ms) { Thread.Sleep(ms); }
        public void Dispose() { g.Dispose(); buf.Dispose(); }
    }
}
