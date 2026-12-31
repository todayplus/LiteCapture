using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace LiteCapture
{
    // 시험: Tests.exe stitch | ui <폴더> | real <폴더>
    static class Tests
    {
        static int fail;
        static string dir;
        static void Ok(bool b, string name) { if (!b) fail++; Console.WriteLine((b ? "통과 " : "실패 ") + name); }

        [STAThread]
        static int Main(string[] a)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            string mode = a.Length > 0 ? a[0] : "stitch";
            dir = a.Length > 1 ? Path.GetFullPath(a[1]) : Path.GetTempPath();
            Directory.CreateDirectory(dir);
            Settings.DirOverride = Path.Combine(dir, "settings");
            Native.InitDpi();
            if (mode == "stitch") return StitchTests.Run();
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            try { if (mode == "ui") UiTest(); else if (mode == "update") UpdateTest(a[2]); else if (mode == "demo") Demo(a[2]); else if (mode == "chrome") ChromeTest(a[2], a[3], int.Parse(a[4])); else RealTest(); }
            catch (Exception ex) { Console.WriteLine("실패 예외: " + ex); fail++; }
            Console.WriteLine(fail == 0 ? "모두 통과" : "실패 " + fail + "건");
            return fail;
        }

        static void Fire(Control c, string m, MouseButtons b, int x, int y, int delta)
        {
            MethodInfo f = typeof(Control).GetMethod(m, BindingFlags.Instance | BindingFlags.NonPublic);
            f.Invoke(c, new object[] { new MouseEventArgs(b, 1, x, y, delta) });
        }
        static void DragOn(Control c, int x0, int y0, int x1, int y1)
        {
            Fire(c, "OnMouseDown", MouseButtons.Left, x0, y0, 0);
            Fire(c, "OnMouseMove", MouseButtons.Left, (x0 + x1) / 2, (y0 + y1) / 2, 0);
            Fire(c, "OnMouseMove", MouseButtons.Left, x1, y1, 0);
            Fire(c, "OnMouseUp", MouseButtons.Left, x1, y1, 0);
        }
        static void Shoot(Control c, string name)
        {
            for (int i = 0; i < 12; i++) { Application.DoEvents(); Thread.Sleep(25); }
            using (Bitmap b = new Bitmap(c.Width, c.Height)) { using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(c.Location, Point.Empty, c.Size); b.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png); }
        }
        static T Field<T>(object o, string n) { return (T)o.GetType().GetField(n, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(o); }

        static void UiTest()
        {
            Editor e = new Editor(); e.StartCapture = delegate { }; e.OpenSettings = delegate { };
            e.Show(); Application.DoEvents();
            Shoot(e, "1_빈화면");
            Shot s = new Shot(StitchTests.Text(820, 560, 3, 0));
            e.Add(s);
            Canvas c = e.Canvas;
            Ok(c.Zoom == 1, "작은 캡처는 100%로 열림");
            PointF org = (PointF)typeof(Canvas).GetMethod("Origin", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { true });
            int ox = (int)org.X, oy = (int)org.Y;
            c.Tool = Tool.Rect; DragOn(c, ox + 30, oy + 60, ox + 330, oy + 130);
            Ok(s.Marks.Count == 1 && s.Marks[0].Kind == Tool.Rect && s.Marks[0].R == new RectangleF(30, 60, 300, 70), "직사각형 그리기 " + s.Marks[0].R);
            c.Tool = Tool.Ellipse; c.SetColor(Color.FromArgb(26, 98, 224)); DragOn(c, ox + 360, oy + 60, ox + 640, oy + 150);
            Ok(s.Marks.Count == 2 && s.Marks[1].Kind == Tool.Ellipse && s.Marks[1].Color.B == 224, "타원 그리기·파랑");
            c.Tool = Tool.Circle; c.SetColor(Color.FromArgb(20, 150, 72)); c.SetWidth(5); DragOn(c, ox + 660, oy + 40, ox + 780, oy + 100);
            Ok(s.Marks.Count == 3 && s.Marks[2].R.Width == s.Marks[2].R.Height && s.Marks[2].Width == 5, "원은 항상 정원·굵기 5");
            c.Tool = Tool.Text; c.SetColor(Color.FromArgb(229, 38, 38));
            Fire(c, "OnMouseDown", MouseButtons.Left, ox + 60, oy + 200, 0); Fire(c, "OnMouseUp", MouseButtons.Left, ox + 60, oy + 200, 0);
            Ok(c.Editing, "글자 입력 칸 열림");
            Field<TextBox>(c, "box").Text = "청구항 1의 구성요소\r\n도 3 참조";
            Shoot(e, "2_글자입력중");
            Fire(c, "OnMouseDown", MouseButtons.Left, ox + 600, oy + 480, 0); Fire(c, "OnMouseUp", MouseButtons.Left, ox + 600, oy + 480, 0);
            Ok(!c.Editing && s.Marks.Count == 4 && s.Marks[3].Text == "청구항 1의 구성요소\n도 3 참조", "다른 곳을 누르면 글자 확정");
            c.SetFont(32); Ok(s.Marks[3].FontPx == 32, "고른 글자 크기 바꾸기");
            // 옮기기
            c.Tool = Tool.Select; DragOn(c, ox + 30, oy + 90, ox + 50, oy + 100);
            Ok(s.Marks[0].R.X == 50 && s.Marks[0].R.Y == 70, "테두리를 끌어 옮기기");
            DragOn(c, ox + 350, oy + 140, ox + 330, oy + 160);
            Ok(s.Marks[0].R.Width == 280 && s.Marks[0].R.Height == 90, "손잡이로 크기 바꾸기 " + s.Marks[0].R);
            c.SetColor(Color.FromArgb(243, 122, 18)); Ok(s.Marks[0].Color.G == 122, "고른 표시 색 바꾸기");
            Shoot(e, "3_표시한화면");
            int n = s.Marks.Count; c.DeleteSelected(); Ok(s.Marks.Count == n - 1, "지우기");
            c.Undo(); Ok(s.Marks.Count == n, "되돌리기");
            for (int i = 0; i < 20; i++) c.Undo();
            Ok(s.Marks.Count == 0 && !s.CanUndo, "처음까지 되돌리기"); while (s.CanRedo) c.Redo(); Ok(s.Marks.Count == n - 1, "다시 하기");
            using (Bitmap f = s.Flatten())
            {
                string p = Path.Combine(dir, "저장.png"); Editor.WriteImage(f, p);
                string j = Path.Combine(dir, "저장.jpg"); Editor.WriteImage(f, j);
                using (Bitmap q = new Bitmap(p)) Ok(q.Width == 820 && q.Height == 560, "PNG 저장"); Ok(new FileInfo(j).Length > 5000, "JPG 저장");
            }
            NewTools(e);
            // 긴 문서, 확대·축소
            Shot l = new Shot(StitchTests.Text(1500, 9000, 5, 0)); e.Add(l);
            Ok(c.Zoom < 1, "넓은 캡처는 폭에 맞춰 열림 " + c.Zoom.ToString("0.00"));
            double z0 = c.Zoom; int vx = c.Width / 2;
            c.Tool = Tool.Rect;
            for (int i = 0; i < 6; i++) Fire(c, "OnMouseWheel", MouseButtons.None, vx, 200, -120);
            DragOn(c, 200, 100, 420, 180);
            Ok(l.Marks.Count == 1 && l.Marks[0].R.Y > 300 && Math.Abs(l.Marks[0].R.Width - 220 / z0) < 1.5, "축소·스크롤한 상태에서 그리기 " + l.Marks[0].R);
            Shoot(e, "4_긴문서");
            c.SetZoom(1, new Point(vx, 100)); Ok(c.Zoom == 1, "100%로");
            e.Size = e.MinimumSize; Shoot(e, "5_최소창");
            using (SettingsForm f = new SettingsForm()) { f.Show(); Shoot(f, "6_설정"); f.Hide(); }
            using (Bitmap bg = StitchTests.Text(1280, 800, 8, 0))
            using (Overlay o = new Overlay(bg, new Rectangle(0, 0, 1280, 800), CaptureMode.Region))
            {
                o.Show(); Application.DoEvents();
                Fire(o, "OnMouseDown", MouseButtons.Left, 200, 150, 0); Fire(o, "OnMouseMove", MouseButtons.Left, 700, 480, 0);
                Shoot(o, "7_영역선택");
                Fire(o, "OnMouseMove", MouseButtons.Left, 700, 480, 0);
                Fire(o, "OnMouseUp", MouseButtons.Left, 700, 480, 0);
                Ok(o.Picked == new Rectangle(200, 150, 500, 330), "영역 선택 " + o.Picked);
            }
            e.ReallyClose = true; e.Close();
            // 업데이트 정보 읽기
            Updater.Release r = Updater.ParseRelease("{\"tag_name\":\"v1.2.10\",\"body\":\"a\\nb\",\"assets\":[{\"name\":\"LiteCapture.zip\",\"browser_download_url\":\"https://x/y.zip\",\"digest\":\"sha256:ab\"}]}");
            Ok(r.Version == new Version(1, 2, 10) && r.AssetUrl == "https://x/y.zip" && r.Version > new Version(1, 2, 9), "릴리스 정보 읽기");
        }

        static void Click(Control c, int x, int y) { Fire(c, "OnMouseDown", MouseButtons.Left, x, y, 0); Fire(c, "OnMouseUp", MouseButtons.Left, x, y, 0); }

        // ---------- v1.1: 화살표·지시선·번호·형광펜·모자이크·자르기·PDF·고정 ----------
        static void NewTools(Editor e)
        {
            Bitmap doc = StitchTests.Text(820, 520, 77, 3);
            Shot s = new Shot(doc); e.Add(s); Canvas c = e.Canvas;
            PointF org = (PointF)typeof(Canvas).GetMethod("Origin", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, new object[] { true });
            int ox = (int)org.X, oy = (int)org.Y;
            c.SetFont(22); c.SetWidth(3);
            c.Tool = Tool.Arrow; c.SetColor(Color.FromArgb(229, 38, 38)); DragOn(c, ox + 420, oy + 60, ox + 520, oy + 120);
            Ok(s.Marks.Count == 1 && s.Marks[0].A == new PointF(420, 60) && s.Marks[0].B == new PointF(520, 120), "화살표 그리기");
            DragOn(c, ox + 520, oy + 120, ox + 560, oy + 130);
            Ok(s.Marks.Count == 1 && s.Marks[0].B == new PointF(560, 130) && s.Marks[0].A.X == 420, "화살표 머리만 옮기기");
            c.Tool = Tool.Leader; c.SetColor(Color.FromArgb(26, 98, 224)); DragOn(c, ox + 300, oy + 180, ox + 400, oy + 220);
            Ok(c.Editing, "지시선을 그으면 이름 칸이 열림"); Field<TextBox>(c, "box").Text = "110"; c.CommitText();
            Mark l = s.Marks[1];
            Ok(l.Text == "110" && l.R.X > 400 && Math.Abs(l.R.Y + l.R.Height / 2 - 220) < 1, "지시선 끝에 도면부호 " + l.R);
            c.Undo(); Ok(s.Marks.Count == 1, "지시선은 한 번에 되돌리기"); c.Redo(); l = s.Marks[1];
            float tx = l.R.X + 5, ty = l.R.Y + l.R.Height / 2;
            c.Tool = Tool.Select; DragOn(c, ox + (int)tx, oy + (int)ty, ox + (int)tx + 50, oy + (int)ty - 60);
            Ok(l.A == new PointF(300, 180) && Math.Abs(l.B.X - 450) < 1, "이름표만 옮기면 가리키는 곳은 그대로 " + l.B);
            c.Tool = Tool.Leader; DragOn(c, ox + 600, oy + 300, ox + 640, oy + 330);
            typeof(Canvas).GetMethod("CancelText", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(c, null);
            Ok(s.Marks.Count == 2, "이름 쓰다가 취소하면 지시선도 사라짐");
            c.Tool = Tool.Number; c.SetColor(Color.FromArgb(229, 38, 38)); Click(c, ox + 40, oy + 40); Click(c, ox + 40, oy + 96); DragOn(c, ox + 200, oy + 290, ox + 260, oy + 330);
            Ok(s.Marks.Count == 5 && s.Marks[2].Text == "1" && s.Marks[3].Text == "2" && s.Marks[4].Text == "3" && s.Marks[4].Lead && !s.Marks[3].Lead, "번호가 1·2·3으로 이어짐");
            c.Undo(); Click(c, ox + 300, oy + 330); Ok(s.Marks[4].Text == "3", "되돌린 뒤 번호도 이어짐");
            // 형광펜: 흰 종이는 노랗게, 글자는 검은 채로
            c.Tool = Tool.Highlight; Ok(c.CurColor.R > 240 && c.CurColor.B < 60, "형광펜 색은 따로 기억(노랑)");
            DragOn(c, ox + 20, oy + 380, ox + 400, oy + 410);
            Mark hi = s.Marks[s.Marks.Count - 1]; Ok(hi.Kind == Tool.Highlight && c.InkColor.R == 229 && c.InkColor.G == 38, "형광펜 칠하기");
            c.Tool = Tool.Rect; int n0 = s.Marks.Count; DragOn(c, ox + 40, oy + 385, ox + 200, oy + 405); Ok(s.Marks.Count == n0 + 1, "형광펜 위에도 도형을 그릴 수 있음"); c.Undo();
            using (Bitmap f = s.Flatten())
            {
                int dark = 255, light = 0; for (int x = 25; x < 395; x++) for (int y = 382; y < 408; y++) { dark = Math.Min(dark, f.GetPixel(x, y).R); if (f.GetPixel(x, y).B < 200) light++; }
                Ok(dark < 60 && light > 5000, "글자는 검고 바탕은 칠해짐 " + dark);
            }
            // 모자이크: 글자가 남지 않음
            c.Tool = Tool.Mosaic; DragOn(c, ox + 10, oy + 430, ox + 420, oy + 470);
            using (Bitmap f = s.Flatten(true))
            {
                int colors = 0; Dictionary<int, bool> set = new Dictionary<int, bool>(); for (int x = 12; x < 418; x++) for (int y = 432; y < 468; y++) set[f.GetPixel(x, y).ToArgb()] = true; colors = set.Count;
                int same = 0; for (int x = 0; x < 820; x++) for (int y = 0; y < 420; y++) if (f.GetPixel(x, y) == doc.GetPixel(x, y)) same++;
                Ok(colors < 200 && same == 820 * 420, "모자이크는 가린 곳만 뭉갬 (색 " + colors + "가지)");
            }
            c.Tool = Tool.Select; c.ClearSelection(); Shoot(e, "10_새도구");
            // 자르기
            int m0 = s.Marks.Count; PointF b0 = s.Marks[2].B;
            c.Tool = Tool.Crop; DragOn(c, ox + 10, oy + 20, ox + 700, oy + 480); DragOn(c, ox + 700, oy + 480, ox + 690, oy + 500);
            Shoot(e, "11_자르기"); c.ApplyCrop();
            Ok(s.Image.Width == 680 && s.Image.Height == 480 && s.Marks.Count == m0 && s.Marks[2].B == new PointF(b0.X - 10, b0.Y - 20), "자르기 " + s.Image.Size + ", 표시도 함께 이동");
            Ok(s.Unsaved, "자른 캡처는 저장 전으로 표시"); c.Undo(); Ok(s.Image.Width == 820 && s.Marks[2].B == b0, "자르기 되돌리기"); c.Redo(); Ok(s.Image.Width == 680, "자르기 다시 하기"); c.Undo();
            // PDF
            using (Bitmap big = StitchTests.Text(1000, 7000, 12, 3))
            {
                int pages = Pdf.Save(big, Path.Combine(dir, "긴문서.pdf"), "긴 문서 시험"); Ok(pages >= 5 && pages <= 6, "긴 캡처를 A4 " + pages + "쪽으로 나눔");
                int cut = 0; foreach (int y in new Splitter(big).All(1457)) { if (y >= big.Height) break; for (int x = 0; x < 1000; x++) if (big.GetPixel(x, y).G < 128) { cut++; break; } } Ok(cut == 0, "글자 줄을 가르지 않음");
            }
            using (Bitmap f = s.Flatten()) Ok(Pdf.Save(f, Path.Combine(dir, "한장.pdf"), "한 장") == 1, "한 화면은 한 쪽");
            using (Bitmap f = StitchTests.Text(1900, 1000, 5, 0)) Ok(Pdf.Save(f, Path.Combine(dir, "가로.pdf"), "가로") == 1, "가로로 넓은 화면은 가로 용지 한 쪽");
            Pin p = new Pin(s.Flatten()); p.Show(); p.Location = new Point(30, 30); Shoot(p, "12_고정"); Ok(p.TopMost && p.Width == 822, "화면에 고정 " + p.Size);
            Fire(p, "OnMouseWheel", MouseButtons.None, 10, 10, 120); Ok(p.Width > 822, "휠로 크게"); Pin.CloseAll(); Ok(Pin.Count == 0, "모두 닫기");
            Pin q = new Pin(StitchTests.Text(700, 6000, 5, 0)); q.Show(); Ok(q.Height < 1000, "긴 그림은 화면 안 크기로 " + q.Size); q.Close();
            Ok(OcrForm.Join("가나\r\n다라\r\n\r\n마바") == "가나 다라\r\n\r\n마바", "줄바꿈 없애기");
            using (OcrForm o = new OcrForm("제품 비교 자료\r\n등받이 각도 120도")) { o.Show(); Shoot(o, "13_글자인식창"); o.Hide(); }
            c.Tool = Tool.Rect; e.Notice("");
        }

        // ---------- 자동 업데이트: 가짜 릴리스 서버로 처음부터 끝까지 ----------
        static void UpdateTest(string exe)
        {
            string home = Path.Combine(dir, "설치 폴더"); if (Directory.Exists(home)) Directory.Delete(home, true); Directory.CreateDirectory(home);
            string app = Path.Combine(home, "LiteCapture.exe");
            File.WriteAllText(app, "옛 버전");
            byte[] zip;
            using (MemoryStream ms = new MemoryStream())
            {
                using (System.IO.Compression.ZipArchive z = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, true))
                using (Stream o = z.CreateEntry("LiteCapture.exe").Open()) { byte[] b = File.ReadAllBytes(exe); o.Write(b, 0, b.Length); }
                zip = ms.ToArray();
            }
            string sha; using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(zip)).Replace("-", "").ToLowerInvariant();
            string tag = "v" + Program.Version, digest = "sha256:" + new string('0', 64);
            System.Net.HttpListener l = new System.Net.HttpListener(); l.Prefixes.Add("http://127.0.0.1:18765/"); l.Start();
            Thread t = new Thread(delegate ()
            {
                try
                {
                    while (true)
                    {
                        System.Net.HttpListenerContext c = l.GetContext();
                        byte[] b = c.Request.Url.AbsolutePath == "/zip" ? zip : System.Text.Encoding.UTF8.GetBytes("{\"tag_name\":\"" + tag + "\",\"body\":\"시험\",\"assets\":[{\"name\":\"LiteCapture.zip\",\"browser_download_url\":\"http://127.0.0.1:18765/zip\",\"digest\":\"" + digest + "\"}]}");
                        c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close();
                    }
                }
                catch { }
            });
            t.IsBackground = true; t.Start();
            Updater.ApiUrl = "http://127.0.0.1:18765/latest"; Updater.ExePathOverride = app; Updater.CurrentVersionOverride = "0.9.0";
            Updater.Result r = Updater.Run();
            Ok(r.State == Updater.State.Failed && File.ReadAllText(app) == "옛 버전", "확인값이 다른 파일은 거부: " + r.Message);
            digest = "sha256:" + sha;
            r = Updater.Run();
            Ok(r.State == Updater.State.Applied && new FileInfo(app).Length == new FileInfo(exe).Length && File.Exists(Path.Combine(home, "LiteCapture.old.exe")), "새 버전으로 바꿈: " + r.State + " " + r.Message);
            r = Updater.Run(); Ok(r.State == Updater.State.AlreadyApplied, "이미 바꿔 두었으면 다시 받지 않음");
            Updater.CleanOld(); Ok(Directory.GetFileSystemEntries(home).Length == 1, "옛 파일 정리");
            Updater.CurrentVersionOverride = Program.Version; Ok(Updater.Run().State == Updater.State.Latest, "최신이면 그대로");
            l.Stop();
        }

        // ---------- 진짜 크롬: 열린 문서의 본문을 찾아 끝까지 캡처 ----------
        static void ChromeTest(string file, string name, int wantH)
        {
            string exe = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
            if (!File.Exists(exe)) { Console.WriteLine("크롬이 없어 건너뜀"); return; }
            string prof = Path.Combine(Path.GetTempPath(), "lc-" + name);
            System.Diagnostics.Process.Start(exe, "--user-data-dir=\"" + prof + "\" --no-first-run --no-default-browser-check --disable-search-engine-choice-screen --window-position=80,40 --window-size=1100,900 \"" + new Uri(Path.GetFullPath(file)).AbsoluteUri + "\"");
            Thread.Sleep(9000);
            Point p = new Point(600, 520);
            Native.Win w = null; foreach (Native.Win x in Native.TopWindows()) if (x.R.Contains(p)) { w = x; break; }
            Rectangle r = Native.ContentAt(w, p, 160, 120);
            Console.WriteLine("창 " + w.R + " → 본문 " + r);
            Ok(r.Height < w.R.Height - 50 && r.Width > 900, "크롬 본문 영역을 찾음");
            Native.SetForegroundWindow(w.H);
            ScrollResult res; DateTime t0 = DateTime.Now;
            using (ScreenTarget t = new ScreenTarget(r)) res = new ScrollCapture(t, new ScrollOptions()).Run();
            res.Image.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
            Console.WriteLine(name + " 결과 " + res.Image.Width + "x" + res.Image.Height + ", 이음매 " + res.Seams + ", " + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + "초");
            Ok(res.Moved && res.Seams == 0 && (wantH == 0 ? res.Image.Height > 3000 : Math.Abs(res.Image.Height - wantH) <= 1), name + " 전체 캡처 (기대 " + wantH + ")");
            foreach (System.Diagnostics.Process q in System.Diagnostics.Process.GetProcessesByName("chrome")) try { q.Kill(); } catch { }
            Thread.Sleep(1500);
        }

        // ---------- 사용설명서 그림 ----------
        static void Demo(string png)
        {
            Editor e = new Editor(); e.StartCapture = delegate { }; e.OpenSettings = delegate { };
            e.Size = new Size(1100, 740); e.Show();
            Shot s = new Shot(new Bitmap(png));
            s.Marks.Add(M(Tool.Rect, 40, 118, 330, 34, Color.FromArgb(229, 38, 38), 3, null));
            s.Marks.Add(M(Tool.Ellipse, 412, 220, 96, 42, Color.FromArgb(26, 98, 224), 3, null));
            s.Marks.Add(M(Tool.Circle, 596, 281, 96, 96, Color.FromArgb(20, 150, 72), 4, null));
            s.Marks.Add(M(Tool.Text, 400, 122, 10, 10, Color.FromArgb(229, 38, 38), 3, "이 부분 확인"));
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) s.Marks[3].Measure(g);
            s.Marks.Clear();
            s.Marks.Add(M(Tool.Highlight, 44, 80, 310, 21, Color.FromArgb(250, 204, 21), 3, null));
            s.Marks.Add(M(Tool.Rect, 40, 118, 330, 34, Color.FromArgb(229, 38, 38), 3, null));
            s.Marks.Add(M(Tool.Ellipse, 412, 220, 96, 42, Color.FromArgb(26, 98, 224), 3, null));
            Mark ar = M(Tool.Arrow, 0, 0, 0, 0, Color.FromArgb(229, 38, 38), 3, null); ar.A = new PointF(480, 135); ar.B = new PointF(380, 135); s.Marks.Add(ar);
            s.Marks.Add(M(Tool.Text, 490, 118, 10, 10, Color.FromArgb(229, 38, 38), 3, "이 부분 확인"));
            for (int i = 0; i < 3; i++) { Mark nm = M(Tool.Number, 0, 0, 0, 0, Color.FromArgb(20, 150, 72), 3, (i + 1).ToString()); nm.FontPx = 17; nm.B = nm.A = new PointF(26, 242 + i * 44); s.Marks.Add(nm); }
            Mark ld = M(Tool.Leader, 0, 0, 0, 0, Color.FromArgb(135, 62, 205), 2, "110"); ld.A = new PointF(690, 330); ld.B = new PointF(736, 414); s.Marks.Add(ld);
            s.Marks.Add(M(Tool.Mosaic, 44, 456, 330, 20, Color.Black, 3, null));
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) foreach (Mark m in s.Marks) m.Measure(g);
            e.Add(s); e.Notice("클립보드에 복사했습니다"); Shoot(e, "demo_editor"); e.Hide();
            using (Bitmap bg = new Bitmap(1080, 640)) { using (Graphics g = Graphics.FromImage(bg)) { g.Clear(Color.FromArgb(226, 230, 235)); g.DrawImage(s.Image, 130, 40, s.Image.Width, s.Image.Height); }
            using (Overlay o = new Overlay(bg, new Rectangle(0, 0, 1080, 640), CaptureMode.Region)) { o.Show(); Fire(o, "OnMouseDown", MouseButtons.Left, 160, 210, 0); Fire(o, "OnMouseMove", MouseButtons.Left, 830, 402, 0);
                using (Bitmap b = new Bitmap(1080, 640))
                {
                    using (Graphics g = Graphics.FromImage(b)) typeof(Control).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(o, new object[] { new PaintEventArgs(g, new Rectangle(0, 0, 1080, 640)) });
                    b.Save(Path.Combine(dir, "demo_region.png"), ImageFormat.Png);
                }
            } }
        }
        static Mark M(Tool k, float x, float y, float w, float h, Color c, float p, string t) { Mark m = new Mark(); m.Kind = k; m.R = new RectangleF(x, y, w, h); m.Color = c; m.Width = p; m.Text = t ?? ""; return m; }

        // ---------- 진짜 윈도우 화면에서 ----------
        class LongPage : ScrollableControl
        {
            public Bitmap Doc;
            public LongPage() { AutoScroll = true; SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); }
            protected override void OnPaint(PaintEventArgs e) { e.Graphics.DrawImage(Doc, new Rectangle(AutoScrollPosition.X, AutoScrollPosition.Y, Doc.Width, Doc.Height), 0, 0, Doc.Width, Doc.Height, GraphicsUnit.Pixel); }
        }

        static void RealTest()
        {
            Rectangle vs = Native.VirtualScreen;
            Console.WriteLine("화면 " + vs + ", 배율 " + Ui.S);
            Form f = new Form(); f.Text = "시험 문서"; f.StartPosition = FormStartPosition.Manual; f.AutoScaleMode = AutoScaleMode.None; f.TopMost = true;
            f.Bounds = new Rectangle(vs.X + 60, vs.Y + 60, 760, 600);
            LongPage p = new LongPage(); p.Dock = DockStyle.Fill; p.Doc = StitchTests.Text(700, 5200, 21, 0); p.AutoScrollMinSize = p.Doc.Size;
            f.Controls.Add(p); f.Show(); f.Activate(); p.Focus();
            for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(20); }
            p.AutoScrollPosition = new Point(0, 1700);
            Rectangle r = p.RectangleToScreen(p.ClientRectangle);
            ScrollResult res = null; Exception err = null; bool done = false;
            DateTime t0 = DateTime.Now;
            Thread th = new Thread(delegate ()
            {
                try { using (ScreenTarget t = new ScreenTarget(r)) res = new ScrollCapture(t, new ScrollOptions()).Run(); }
                catch (Exception ex) { err = ex; }
                done = true;
            });
            th.Start();
            while (!done && (DateTime.Now - t0).TotalSeconds < 120) { Application.DoEvents(); Thread.Sleep(5); }
            if (err != null) throw err;
            Ok(res != null, "문서 전체 캡처가 끝남 (" + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + "초)");
            if (res != null)
            {
                res.Image.Save(Path.Combine(dir, "문서전체.png"), ImageFormat.Png);
                Ok(res.Image.Height == 5200, "실제 스크롤 결과 높이 " + res.Image.Height + " (기대 5200), 이음매 " + res.Seams);
                if (res.Image.Height == 5200)
                {
                    Frame x = Frame.From(res.Image, new Rectangle(0, 0, res.Image.Width, 5200)), y = Frame.From(p.Doc, new Rectangle(0, 0, 700, 5200));
                    long bad = 0; int w = Math.Min(x.W, 700);
                    for (int j = 0; j < 5200; j++) for (int i = 0; i < w; i++) if (Math.Abs(x.Px[(j * x.W + i) * 3 + 1] - y.Px[(j * 700 + i) * 3 + 1]) > 8) bad++;
                    Ok(bad == 0, "원본과 다른 픽셀 " + bad);
                }
            }
            f.Close();
            // 아주 긴 그림도 만들고 저장할 수 있는지
            using (Bitmap big = new Bitmap(1800, 60000, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(big)) { g.Clear(Color.White); g.FillRectangle(Brushes.Red, 100, 59900, 50, 50); }
                Shot s = new Shot((Bitmap)big.Clone());
                Mark m = new Mark(); m.Kind = Tool.Rect; m.Color = Color.Blue; m.R = new RectangleF(200, 59800, 300, 100); s.Marks.Add(m);
                using (Bitmap fl = s.Flatten()) { string q = Path.Combine(dir, "긴그림.png"); Editor.WriteImage(fl, q); Ok(fl.GetPixel(120, 59920).R == 255 && fl.GetPixel(120, 59920).G == 0 && fl.GetPixel(200, 59850).B > 200, "60,000픽셀 그림 합치기·저장"); }
                s.Dispose();
            }
            // 영역 고르기: 처음 그린 뒤 끌었을 때 고른 곳이 밝아지고, 큰 화면에서도 빨리 그려지는지
            using (Bitmap bg = new Bitmap(vs.Width, vs.Height))
            {
                using (Graphics g = Graphics.FromImage(bg)) g.Clear(Color.White);
                using (Overlay o = new Overlay(bg, vs, CaptureMode.Region))
                {
                    o.Show(); for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(20); }
                    Fire(o, "OnMouseDown", MouseButtons.Left, 100, 150, 0);
                    System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 1; i <= 40; i++) { Fire(o, "OnMouseMove", MouseButtons.Left, 100 + i * 12, 150 + i * 8, 0); o.Update(); }
                    w.Stop();
                    Shoot(o, "8_실제영역선택");
                    using (Bitmap q = new Bitmap(Path.Combine(dir, "8_실제영역선택.png"))) Ok(q.GetPixel(300, 300).R > 250 && q.GetPixel(60, 300).R < 200, "고른 곳만 밝게 표시 " + q.GetPixel(300, 300).R + "/" + q.GetPixel(60, 300).R);
                    Ok(w.ElapsedMilliseconds < 40 * 60, "끄는 동안 다시 그리기 평균 " + w.ElapsedMilliseconds / 40 + "ms");
                    o.Close();
                }
            }
            using (Bitmap b = new Bitmap(300, 200, PixelFormat.Format24bppRgb)) { using (Graphics g = Graphics.FromImage(b)) g.Clear(Color.Orange); Ok(Editor.PutClipboard(b) == null && Clipboard.ContainsImage() && Clipboard.GetImage().Width == 300, "클립보드 복사"); }
            using (Bitmap b = StitchTests.Lines(new string[] { "LiteCapture reads this text", "Invoice number 20261231", "The quick brown fox jumps" }))
            {
                b.Save(Path.Combine(dir, "14_인식원본.png"), ImageFormat.Png);
                string t = null; Exception oe = null;
                Thread ot = new Thread(delegate () { try { t = Ocr.Read(b); } catch (Exception ex) { oe = ex; } }); ot.Start(); ot.Join();
                Console.WriteLine("글자 인식 언어: " + Ocr.LanguageUsed + "\n" + (oe != null ? oe.ToString() : t));
                if (oe is NoOcrException) Console.WriteLine("건너뜀: 이 시험 PC에는 글자 인식 언어가 없음");
                else Ok(oe == null && t.Contains("LiteCapture reads this text") && t.Contains("20261231"), "윈도우 글자 인식");
                if (oe == null && Ocr.LanguageUsed.StartsWith("ko"))
                    using (Bitmap k = StitchTests.Lines(new string[] { "청구항 1의 구성요소를 설명합니다", "도면부호 110은 하우징이다", "가벼운 캡처 시험 2026" })) { string u = Ocr.Read(k); Console.WriteLine(u); Ok(u.Contains("구성요소") && u.Contains("110"), "한글 인식"); }
            }
            List<Native.Win> ws = Native.TopWindows();
            Ok(ws.Count > 0, "창 목록 " + ws.Count + "개");
        }
    }
}
