using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiteCapture
{
    // 설정: %APPDATA%\LiteCapture\settings.ini
    static class Settings
    {
        public static Keys KeyRegion = Keys.Control | Keys.Alt | Keys.D1, KeyDocument = Keys.Control | Keys.Alt | Keys.D2, KeyScreen = Keys.Control | Keys.Alt | Keys.D3;
        public static bool AutoCopy = true, OpenEditor = true, FromTop = true, SlowScroll, AutoUpdate = true, TrayTold;
        public static Color Ink = Color.FromArgb(229, 38, 38);
        public static Color High = Color.FromArgb(250, 204, 21);
        public static float Width = 3, FontPx = 22;
        public static string SaveDir = "", SaveExt = "png";
        public static string DirOverride;

        public static string Dir { get { return DirOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiteCapture"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                Dictionary<string, string> d = new Dictionary<string, string>();
                foreach (string l in File.ReadAllLines(FilePath, Encoding.UTF8)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); }
                KeyRegion = (Keys)I(d, "key.region", (int)KeyRegion);
                KeyDocument = (Keys)I(d, "key.document", (int)KeyDocument);
                KeyScreen = (Keys)I(d, "key.screen", (int)KeyScreen);
                AutoCopy = I(d, "autocopy", 1) != 0; OpenEditor = I(d, "openeditor", 1) != 0;
                FromTop = I(d, "fromtop", 1) != 0; SlowScroll = I(d, "slowscroll", 0) != 0;
                AutoUpdate = I(d, "autoupdate", 1) != 0; TrayTold = I(d, "traytold", 0) != 0;
                High = Color.FromArgb(I(d, "high", High.ToArgb()) | unchecked((int)0xFF000000));
                Ink = Color.FromArgb(I(d, "ink", Ink.ToArgb()) | unchecked((int)0xFF000000));
                Width = Math.Max(1, Math.Min(30, I(d, "width", 3))); FontPx = Math.Max(8, Math.Min(200, I(d, "font", 22)));
                string s;
                if (d.TryGetValue("savedir", out s)) SaveDir = s;
                if (d.TryGetValue("saveext", out s) && (s == "jpg" || s == "pdf")) SaveExt = s;
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        static int I(Dictionary<string, string> d, string k, int def)
        {
            string s; int v;
            return d.TryGetValue(k, out s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                StringBuilder b = new StringBuilder();
                b.AppendLine("key.region=" + (int)KeyRegion); b.AppendLine("key.document=" + (int)KeyDocument); b.AppendLine("key.screen=" + (int)KeyScreen);
                b.AppendLine("autocopy=" + (AutoCopy ? 1 : 0)); b.AppendLine("openeditor=" + (OpenEditor ? 1 : 0));
                b.AppendLine("fromtop=" + (FromTop ? 1 : 0)); b.AppendLine("slowscroll=" + (SlowScroll ? 1 : 0));
                b.AppendLine("autoupdate=" + (AutoUpdate ? 1 : 0)); b.AppendLine("traytold=" + (TrayTold ? 1 : 0));
                b.AppendLine("ink=" + Ink.ToArgb()); b.AppendLine("high=" + High.ToArgb()); b.AppendLine("width=" + (int)Width); b.AppendLine("font=" + (int)FontPx);
                b.AppendLine("savedir=" + SaveDir); b.AppendLine("saveext=" + SaveExt);
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, b.ToString(), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static bool AutoStart
        {
            get { try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("LiteCapture") != null; } catch { return false; } }
            set
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                        if (value) k.SetValue("LiteCapture", "\"" + Application.ExecutablePath + "\" /tray"); else k.DeleteValue("LiteCapture", false);
                }
                catch (Exception ex) { Program.Log(ex); }
            }
        }

        public static string KeyText(Keys k)
        {
            if (k == Keys.None) return "없음";
            string s = "";
            if ((k & Keys.Control) != 0) s += "Ctrl+";
            if ((k & Keys.Alt) != 0) s += "Alt+";
            if ((k & Keys.Shift) != 0) s += "Shift+";
            Keys c = k & Keys.KeyCode;
            if (c >= Keys.D0 && c <= Keys.D9) return s + (char)c;
            if (c == Keys.PrintScreen) return s + "PrtSc";
            return s + c;
        }
    }

    // 단축키를 눌러서 정하는 칸
    class KeyBox : Control
    {
        Keys key;
        public Keys Key { get { return key; } set { key = value; Invalidate(); } }
        public KeyBox() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; }
        protected override bool IsInputKey(Keys k) { return (k & Keys.KeyCode) != Keys.Tab; }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { return (k & Keys.KeyCode) != Keys.Tab && Take(k); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.PrintScreen) Take(e.KeyData); }   // PrtSc는 뗄 때만 옴
        bool Take(Keys k)
        {
            Keys c = k & Keys.KeyCode;
            if (c == Keys.ControlKey || c == Keys.ShiftKey || c == Keys.Menu || c == Keys.LWin || c == Keys.RWin) return true;
            if (c == Keys.Back || c == Keys.Delete) { Key = Keys.None; return true; }
            if (c == Keys.Escape) return false;
            bool alone = c == Keys.PrintScreen || (c >= Keys.F1 && c <= Keys.F24);
            if (!alone && (k & (Keys.Control | Keys.Alt)) == 0) return true;   // 글자만으로는 정할 수 없음
            Key = k;
            return true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            using (Pen p = new Pen(Focused ? Ui.Accent : Color.FromArgb(190, 196, 204), Focused ? 2 : 1)) e.Graphics.DrawRectangle(p, Focused ? 1 : 0, Focused ? 1 : 0, Width - (Focused ? 2 : 1), Height - (Focused ? 2 : 1));
            Ui.Text(e.Graphics, Settings.KeyText(key), Ui.Font(14, true), key == Keys.None ? Ui.Sub : Ui.Ink, ClientRectangle, TextFormatFlags.HorizontalCenter);
        }
    }

    class SettingsForm : Form
    {
        readonly KeyBox kr = new KeyBox(), kd = new KeyBox(), ks = new KeyBox();
        readonly CheckBox copy, edit, top, slow, start, upd;
        int y;

        public SettingsForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "설정 — " + Program.AppName;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White; Icon = Program.Icon;
            y = Ui.Px(18);
            Head("단축키", "칸을 누르고 원하는 키를 함께 누르세요. 지우려면 Backspace");
            Key("영역 캡처", kr, Settings.KeyRegion); Key("문서 전체 캡처", kd, Settings.KeyDocument); Key("전체 화면 캡처", ks, Settings.KeyScreen);
            Head("캡처한 뒤", null);
            copy = Check("클립보드에 바로 복사 (한글·메일에 Ctrl+V)", Settings.AutoCopy);
            edit = Check("편집 창 열기", Settings.OpenEditor);
            Head("문서 전체 캡처", null);
            top = Check("문서 맨 위로 올린 뒤 시작", Settings.FromTop);
            slow = Check("천천히 스크롤 (늦게 그려지는 문서·웹페이지)", Settings.SlowScroll);
            Head("프로그램", null);
            start = Check("윈도우를 켤 때 자동 실행", Settings.AutoStart);
            upd = Check("새 버전 자동 업데이트", Settings.AutoUpdate);
            y += Ui.Px(12);
            Button ok = Btn("저장", Ui.Px(236)), no = Btn("취소", Ui.Px(336));
            ok.Click += delegate { Apply(); };
            no.DialogResult = DialogResult.Cancel; CancelButton = no; AcceptButton = ok;
            ClientSize = new Size(Ui.Px(440), y + Ui.Px(50));
        }

        Button Btn(string t, int x)
        {
            Button b = new Button(); b.Text = t; b.Font = Ui.Font(13, false); b.SetBounds(x, y, Ui.Px(90), Ui.Px(32)); b.FlatStyle = FlatStyle.System; Controls.Add(b); return b;
        }
        void Head(string t, string sub)
        {
            y += Ui.Px(6);
            Label l = new Label(); l.Text = t; l.Font = Ui.Font(14, true); l.ForeColor = Ui.Accent; l.AutoSize = true; l.Location = new Point(Ui.Px(20), y); Controls.Add(l);
            y += Ui.Px(26);
            if (sub == null) return;
            Label s = new Label(); s.Text = sub; s.Font = Ui.Font(12, false); s.ForeColor = Ui.Sub; s.AutoSize = true; s.Location = new Point(Ui.Px(20), y); Controls.Add(s);
            y += Ui.Px(24);
        }
        void Key(string t, KeyBox b, Keys k)
        {
            Label l = new Label(); l.Text = t; l.Font = Ui.Font(13, false); l.ForeColor = Ui.Ink; l.AutoSize = true; l.Location = new Point(Ui.Px(24), y + Ui.Px(5)); Controls.Add(l);
            b.SetBounds(Ui.Px(236), y, Ui.Px(184), Ui.Px(28)); b.Key = k; Controls.Add(b);
            y += Ui.Px(35);
        }
        CheckBox Check(string t, bool on)
        {
            CheckBox c = new CheckBox(); c.Text = t; c.Checked = on; c.Font = Ui.Font(13, false); c.ForeColor = Ui.Ink; c.SetBounds(Ui.Px(24), y, Ui.Px(400), Ui.Px(26)); Controls.Add(c);
            y += Ui.Px(28);
            return c;
        }
        void Apply()
        {
            Keys[] k = { kr.Key, kd.Key, ks.Key };
            if ((k[0] != Keys.None && (k[0] == k[1] || k[0] == k[2])) || (k[1] != Keys.None && k[1] == k[2])) { MessageBox.Show(this, "같은 단축키를 두 기능에 쓸 수 없습니다.", Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            Settings.KeyRegion = k[0]; Settings.KeyDocument = k[1]; Settings.KeyScreen = k[2];
            Settings.AutoCopy = copy.Checked; Settings.OpenEditor = edit.Checked; Settings.FromTop = top.Checked; Settings.SlowScroll = slow.Checked; Settings.AutoUpdate = upd.Checked;
            if (start.Checked != Settings.AutoStart) Settings.AutoStart = start.Checked;
            Settings.Save();
            DialogResult = DialogResult.OK; Close();
        }
    }
}
