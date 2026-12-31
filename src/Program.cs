using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("가벼운 캡처")]
[assembly: AssemblyDescription("화면 영역·문서 전체 캡처와 표시")]
[assembly: AssemblyProduct("가벼운 캡처 (LiteCapture)")]
[assembly: AssemblyCompany("jkwoo")]
[assembly: AssemblyCopyright("© 2026 jkwoo")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace LiteCapture
{
    static class Program
    {
        public const string AppName = "가벼운 캡처";
        public const string Version = "1.1.0";
        public static string RestartExe;
        static Icon icon;

        public static Icon Icon
        {
            get
            {
                if (icon == null)
                    try { using (Stream s = Res("LiteCapture.app.ico")) icon = new Icon(s, 256, 256); } catch { icon = SystemIcons.Application; }
                return icon;
            }
        }
        public static Stream Res(string n) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(n); }

        [STAThread]
        static void Main(string[] args)
        {
            bool tray = Array.IndexOf(args, "/tray") >= 0, updated = Array.IndexOf(args, "/updated") >= 0;
            Mutex one = null; EventWaitHandle show = null, quit = null;
            if (Native.IsWindows)
            {
                bool mine;
                quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LiteCapture.Quit");
                show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\LiteCapture.Show");
                one = new Mutex(false, @"Local\LiteCapture.One");
                if (Array.IndexOf(args, "/quit") >= 0)      // 설치·제거 프로그램이 켜져 있는 앱을 끝낼 때
                {
                    try { if (one.WaitOne(0)) return; quit.Set(); one.WaitOne(20000); } catch (AbandonedMutexException) { }
                    return;
                }
                try { mine = one.WaitOne(updated ? 15000 : 0); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) { show.Set(); return; }   // 이미 켜져 있으면 그 창을 보여 줌
            }
            Native.InitDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Report(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Log(e.ExceptionObject as Exception); };
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            AccGuard.Install();
            Settings.Load();
            App app = new App(tray, updated, show, quit);
            Application.Run(app);
            if (one != null) try { one.ReleaseMutex(); one.Close(); } catch { }
            if (RestartExe != null) try { Process.Start(RestartExe, app.RestartVisible ? "/updated" : "/tray /updated"); } catch (Exception ex) { Log(ex); }
        }

        static void Report(Exception ex)
        {
            Log(ex);
            try { MessageBox.Show("오류가 생겼지만 계속 사용할 수 있습니다.\n\n" + ex.Message + "\n\n자세한 내용: " + Path.Combine(Settings.Dir, "error.log"), AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning); } catch { }
        }

        public static void Log(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                string f = Path.Combine(Settings.Dir, "error.log");
                if (File.Exists(f) && new FileInfo(f).Length > 512 * 1024) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " v" + Version + "\r\n" + ex + "\r\n\r\n");
            }
            catch { }
        }
    }

    // 트레이 아이콘·단축키·캡처 순서·업데이트
    class App : ApplicationContext
    {
        readonly SynchronizationContext ui = SynchronizationContext.Current;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Editor editor = new Editor();
        readonly HotKeys keys;
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer();
        ToolStripMenuItem mRegion, mDoc, mScreen, mUpdate;
        bool busy, dialog;
        Action balloonClick;
        Updater.Result ready;
        public bool RestartVisible;

        public App(bool startHidden, bool updated, EventWaitHandle show, EventWaitHandle quit)
        {
            editor.StartCapture = Start;
            editor.OpenSettings = OpenSettings;
            editor.HiddenToTray += delegate
            {
                if (Settings.TrayTold) return;
                Settings.TrayTold = true; Settings.Save();
                Balloon("작업 표시줄 오른쪽 아래에서 계속 실행 중입니다. 단축키로 언제든 캡처할 수 있습니다.", null);
            };
            tray.Icon = new Icon(Program.Icon, SystemInformation.SmallIconSize);
            tray.Text = Program.AppName + " v" + Program.Version;
            tray.ContextMenuStrip = Menu();
            tray.Visible = true;
            tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowEditor(); };
            tray.BalloonTipClicked += delegate { Action a = balloonClick; balloonClick = null; if (a != null) a(); };
            keys = new HotKeys(Start);
            ApplyKeys(!startHidden);
            if (show != null)
            {
                Thread t = new Thread(delegate () { WaitHandle[] w = { show, quit }; while (true) { if (WaitHandle.WaitAny(w) == 0) Post(ShowEditor); else Post(Quit); } });
                t.IsBackground = true; t.Start();
            }
            if (!startHidden) ShowEditor();
            if (updated) editor.Notice("v" + Program.Version + "으로 업데이트했습니다");
            updateTimer.Interval = 20000;
            updateTimer.Tick += delegate { updateTimer.Interval = 6 * 3600 * 1000; if (Settings.AutoUpdate && Native.IsWindows) CheckUpdate(false); };
            updateTimer.Start();
            if (Native.IsWindows) ThreadPool.QueueUserWorkItem(delegate { Thread.Sleep(4000); Updater.CleanOld(); });
        }

        void Post(Action a) { ui.Post(delegate { a(); }, null); }

        ContextMenuStrip Menu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            mRegion = Item(m, "영역 캡처", delegate { Start(CaptureMode.Region); });
            mDoc = Item(m, "문서 전체 캡처", delegate { Start(CaptureMode.Document); });
            mScreen = Item(m, "전체 화면 캡처", delegate { Start(CaptureMode.Screen); });
            m.Items.Add(new ToolStripSeparator());
            Item(m, "편집 창 열기", ShowEditor).Font = new Font(m.Font, FontStyle.Bold);
            Item(m, "설정…", OpenSettings);
            Item(m, "사용설명서", OpenManual);
            mUpdate = Item(m, "업데이트 확인", delegate { CheckUpdate(true); });
            Item(m, "고정한 캡처 모두 닫기", Pin.CloseAll);
            m.Items.Add(new ToolStripSeparator());
            Item(m, "끝내기", Quit);
            return m;
        }
        static ToolStripMenuItem Item(ContextMenuStrip m, string t, Action a) { ToolStripMenuItem i = new ToolStripMenuItem(t); i.Click += delegate { a(); }; m.Items.Add(i); return i; }

        void Balloon(string t, Action click) { balloonClick = click; tray.ShowBalloonTip(5000, Program.AppName, t, ToolTipIcon.None); }

        void ApplyKeys(bool tell)
        {
            string bad = keys.Register();
            mRegion.ShortcutKeyDisplayString = Settings.KeyText(Settings.KeyRegion); mDoc.ShortcutKeyDisplayString = Settings.KeyText(Settings.KeyDocument); mScreen.ShortcutKeyDisplayString = Settings.KeyText(Settings.KeyScreen);
            editor.Sync();
            if (bad != null && tell) Balloon("단축키 " + bad + "를 다른 프로그램이 쓰고 있습니다. 여기를 눌러 설정에서 바꿔 주세요.", OpenSettings);
        }

        void ShowEditor()
        {
            if (busy) return;
            editor.Opacity = 1;
            editor.Show();
            if (editor.WindowState == FormWindowState.Minimized) editor.WindowState = FormWindowState.Normal;
            editor.Activate();
            if (Native.IsWindows) Native.SetForegroundWindow(editor.Handle);
        }

        void OpenSettings()
        {
            if (dialog || busy) return;
            dialog = true;
            try
            {
                using (SettingsForm f = new SettingsForm())
                {
                    keys.Unregister();    // 지금 쓰는 단축키도 다시 눌러 정할 수 있게
                    f.ShowDialog(editor.Visible ? editor : null);
                    ApplyKeys(true);
                }
            }
            finally { dialog = false; }
        }

        void OpenManual()
        {
            try
            {
                string d = Path.Combine(Path.GetTempPath(), "LiteCapture");
                Directory.CreateDirectory(d);
                string f = Path.Combine(d, "사용설명서_v" + Program.Version + ".html");
                using (Stream s = Program.Res("LiteCapture.manual.html")) using (FileStream o = File.Create(f)) s.CopyTo(o);
                Process.Start(f);
            }
            catch (Exception ex) { Program.Log(ex); MessageBox.Show("사용설명서를 열지 못했습니다.\n\n" + ex.Message, Program.AppName); }
        }

        void Quit()
        {
            if (busy) return;
            if (editor.Unsaved && MessageBox.Show("고친 뒤 아직 복사하거나 저장하지 않은 캡처가 있습니다. 그래도 끝낼까요?", Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Exit();
        }
        void Exit() { keys.Unregister(); Pin.CloseAll(); tray.Visible = false; tray.Dispose(); editor.ReallyClose = true; editor.Close(); ExitThread(); }

        // ---------- 캡처 ----------
        void Start(CaptureMode mode)
        {
            if (busy || dialog) return;
            busy = true;
            bool was = editor.Visible && editor.WindowState != FormWindowState.Minimized;
            if (was) { editor.Canvas.CommitText(); editor.Opacity = 0; editor.Hide(); }
            // 편집 창이나 메뉴가 화면에서 사라질 때까지 잠깐 기다림
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = was ? 220 : 120;
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                try { Begin(mode, was); }
                catch (Exception ex) { Fail(ex, was); }
            };
            t.Start();
        }

        void Fail(Exception ex, bool was)
        {
            Program.Log(ex); busy = false;
            if (was) ShowEditor();
            MessageBox.Show("캡처하지 못했습니다.\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void Begin(CaptureMode mode, bool was)
        {
            Native.WaitPaint();
            if (mode == CaptureMode.Screen) { Done(Grab(Screen.FromPoint(Cursor.Position).Bounds), null); return; }
            Rectangle all = Native.VirtualScreen, pick;
            using (Bitmap frozen = Grab(all))
            {
                using (Overlay o = new Overlay(frozen, all, mode))
                {
                    if (o.ShowDialog() != DialogResult.OK) { busy = false; if (was) ShowEditor(); return; }
                    pick = o.Picked;
                }
                if (mode == CaptureMode.Region)
                {
                    pick.Intersect(all);
                    Done(frozen.Clone(new Rectangle(pick.X - all.X, pick.Y - all.Y, pick.Width, pick.Height), PixelFormat.Format24bppRgb), null);
                    return;
                }
            }
            CaptureDocument(pick, was);
        }

        static Bitmap Grab(Rectangle r)
        {
            Bitmap b = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size, CopyPixelOperation.SourceCopy);
            return b;
        }

        void CaptureDocument(Rectangle region, bool was)
        {
            Pin.ShowAll(false);        // 고정한 캡처가 문서를 가리지 않게
            Progress p = new Progress(region);
            p.Show(); p.Protect();
            Native.POINT old; Native.GetCursorPos(out old);
            Thread th = new Thread(delegate ()
            {
                ScrollResult r = null; Exception err = null;
                try
                {
                    Thread.Sleep(250);     // 고르기 화면이 사라지고 원래 창이 다시 그려질 때까지
                    using (ScreenTarget t = new ScreenTarget(region))
                    {
                        IntPtr w = Native.RootAt(t.At);
                        if (w != IntPtr.Zero) Native.SetForegroundWindow(w);
                        Thread.Sleep(120);
                        ScrollOptions o = new ScrollOptions();
                        o.FromTop = Settings.FromTop; o.Slow = Settings.SlowScroll; o.Edge = Ui.Px(30);
                        ScrollCapture c = new ScrollCapture(t, o);
                        c.Progress = delegate (int h) { Post(delegate { if (!p.IsDisposed) p.Set("문서 캡처 중  " + h.ToString("N0") + " px · Esc: 여기까지만"); }); };
                        r = c.Run();
                    }
                }
                catch (Exception ex) { err = ex; }
                Post(delegate
                {
                    p.Close(); p.Dispose(); Pin.ShowAll(true);
                    Native.SetCursorPos(old.X, old.Y);
                    if (err != null) { Fail(err, was); return; }
                    string n = !r.Moved ? "스크롤되지 않아 보이는 부분만 캡처했습니다"
                        : r.Full ? "너무 길어 최대 길이까지만 캡처했습니다"
                        : r.Stopped ? "Esc를 눌러 여기까지만 캡처했습니다"
                        : r.Seams > 0 ? "문서 전체 캡처 완료 · 겹침을 못 찾은 이음매 " + r.Seams + "곳은 확인해 주세요" : "문서 전체 캡처 완료";
                    Done(r.Image, n);
                });
            });
            th.IsBackground = true; th.Name = "문서 전체 캡처";
            th.Start();
        }

        void Done(Bitmap b, string note)
        {
            busy = false;
            Shot s = new Shot(b);
            string copied = null;
            if (Settings.AutoCopy) copied = Editor.PutClipboard(b) ?? "클립보드에 복사했습니다";
            string t = note == null ? copied : copied == null ? note : note + " · " + copied;
            editor.Add(s);
            if (Settings.OpenEditor) { ShowEditor(); if (t != null) editor.Notice(t); }
            else Balloon((t ?? "캡처했습니다") + "\n여기를 누르면 편집 창이 열립니다.", ShowEditor);
        }

        // ---------- 업데이트 ----------
        void CheckUpdate(bool manual)
        {
            if (manual) { mUpdate.Enabled = false; mUpdate.Text = "새 버전을 확인하는 중…"; }
            ThreadPool.QueueUserWorkItem(delegate { Updater.Result r = Updater.Run(); Post(delegate { mUpdate.Enabled = true; mUpdate.Text = "업데이트 확인"; Updated(r, manual); }); });
        }

        void Updated(Updater.Result r, bool manual)
        {
            string ver = r.Release != null && r.Release.Version != null ? "v" + r.Release.Version : "";
            switch (r.State)
            {
                case Updater.State.Latest:
                    if (manual) MessageBox.Show("지금 쓰는 v" + Program.Version + "이 최신 버전입니다.", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    break;
                case Updater.State.Applied:
                case Updater.State.AlreadyApplied:
                    // 쓰지 않는 동안이면 조용히 새 버전으로 바꿔 켬
                    if (!manual && !busy && !dialog && !editor.Visible && editor.Count == 0 && Pin.Count == 0) { Restart(r, false); return; }
                    if (manual)
                    {
                        string notes = Updater.Notes(r.Release, 500);
                        if (MessageBox.Show("새 버전 " + ver + "을 받아 두었습니다. (지금 v" + Program.Version + ")\n\n" + (notes.Length > 0 ? "바뀐 점\n" + notes + "\n\n" : "") + "지금 다시 시작할까요?\n'아니요'를 누르면 다음에 켤 때 적용됩니다.", Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Restart(r, true);
                        return;
                    }
                    if (ready != null && ready.Release.Tag == r.Release.Tag) return;   // 한 번만 알림
                    ready = r;
                    editor.Notice("새 버전 " + ver + " 준비됨 — 다시 켜면 적용됩니다");
                    Balloon("새 버전 " + ver + "을 받아 두었습니다. 여기를 누르면 지금 다시 시작합니다.", delegate { Restart(r, true); });
                    break;
                case Updater.State.NotWritable:
                    if (manual || ready == null) Balloon("새 버전 " + ver + "이 나왔지만 이 폴더에는 쓸 수 없어 바꾸지 못했습니다. 여기를 누르면 내려받는 곳이 열립니다.", delegate { try { Process.Start(Updater.ReleasesPage); } catch { } });
                    ready = r;
                    break;
                default:
                    if (manual) MessageBox.Show("업데이트를 확인하지 못했습니다.\n\n" + r.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    break;
            }
        }

        void Restart(Updater.Result r, bool visible)
        {
            if (busy) return;
            if (editor.Unsaved && MessageBox.Show("아직 복사하거나 저장하지 않은 캡처가 있습니다. 그래도 다시 시작할까요?", Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Program.RestartExe = r.Exe; RestartVisible = visible;
            Exit();
        }
    }

    // 어느 프로그램에서나 먹는 단축키
    class HotKeys : NativeWindow
    {
        readonly Action<CaptureMode> run;
        public HotKeys(Action<CaptureMode> a) { run = a; CreateHandle(new CreateParams()); }

        // 등록하지 못한 단축키 이름을 돌려줌
        public string Register()
        {
            if (!Native.IsWindows) return null;
            Unregister();
            Keys[] k = { Settings.KeyRegion, Settings.KeyDocument, Settings.KeyScreen };
            List<string> bad = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                if (k[i] == Keys.None) continue;
                uint mod = 0x4000;
                if ((k[i] & Keys.Alt) != 0) mod |= 1;
                if ((k[i] & Keys.Control) != 0) mod |= 2;
                if ((k[i] & Keys.Shift) != 0) mod |= 4;
                if (!Native.RegisterHotKey(Handle, i + 1, mod, (uint)(k[i] & Keys.KeyCode))) bad.Add(Settings.KeyText(k[i]));
            }
            return bad.Count == 0 ? null : string.Join(", ", bad.ToArray());
        }
        public void Unregister() { if (Native.IsWindows) for (int i = 1; i <= 3; i++) Native.UnregisterHotKey(Handle, i); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x0312) run((CaptureMode)(m.WParam.ToInt32() - 1)); base.WndProc(ref m); }
    }
}
