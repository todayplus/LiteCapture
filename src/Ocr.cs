using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiteCapture
{
    class NoOcrException : Exception { public NoOcrException(string m) : base(m) { } }

    // 윈도우 10·11에 들어 있는 글자 인식(Windows.Media.Ocr)을 부름. 그림은 PC 밖으로 나가지 않음
    static class Ocr
    {
        const string Rt = "System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";

        static Type Win(string name, string asm)
        {
            Type t = null;
            try { t = Type.GetType(name + ", " + asm + ", ContentType=WindowsRuntime", false); } catch { }
            if (t == null) throw new NoOcrException("이 윈도우에서는 글자 인식을 쓸 수 없습니다. 윈도우 10 이상이 필요합니다.");
            return t;
        }

        static object Call(MethodInfo m, object on, params object[] a)
        {
            try { return m.Invoke(on, a); }
            catch (TargetInvocationException ex) { throw ex.InnerException ?? ex; }
        }

        public static string LanguageUsed;

        static object Engine(Type tEngine)
        {
            Type tLang = Win("Windows.Globalization.Language", "Windows.Globalization");
            object e = null;
            string found = "";
            foreach (object l in (IEnumerable)tEngine.GetProperty("AvailableRecognizerLanguages").GetValue(null, null))
            {
                string tag = (string)tLang.GetProperty("LanguageTag").GetValue(l, null);
                found += tag + " ";
                if (tag.StartsWith("ko", StringComparison.OrdinalIgnoreCase)) { e = Call(tEngine.GetMethod("TryCreateFromLanguage"), null, l); LanguageUsed = tag; break; }   // 한국어 인식기는 영문·숫자도 읽음
            }
            if (e == null) { e = Call(tEngine.GetMethod("TryCreateFromUserProfileLanguages"), null); LanguageUsed = found.Trim(); }
            if (e == null) throw new NoOcrException("윈도우에 글자 인식 기능이 설치되어 있지 않습니다.\n\n윈도우 설정 → 시간 및 언어 → 언어 및 지역 → 한국어 → 언어 옵션에서 '광학 문자 인식'을 설치해 주세요.");
            return e;
        }

        // 작업 스레드에서 부름
        public static string Read(Bitmap b)
        {
            Type tEngine = Win("Windows.Media.Ocr.OcrEngine", "Windows.Media"), tResult = Win("Windows.Media.Ocr.OcrResult", "Windows.Media"), tLine = Win("Windows.Media.Ocr.OcrLine", "Windows.Media");
            Type tSoft = Win("Windows.Graphics.Imaging.SoftwareBitmap", "Windows.Graphics"), tFmt = Win("Windows.Graphics.Imaging.BitmapPixelFormat", "Windows.Graphics");
            Assembly rt = Assembly.Load(Rt);
            MethodInfo asBuffer = null, asTask = null, create = null;
            foreach (MethodInfo m in rt.GetType("System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions", true).GetMethods())
                if (m.Name == "AsBuffer" && m.GetParameters().Length == 1) asBuffer = m;
            foreach (MethodInfo m in rt.GetType("System.WindowsRuntimeSystemExtensions", true).GetMethods())
                if (m.Name == "AsTask" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "IAsyncOperation`1") asTask = m;
            foreach (MethodInfo m in tSoft.GetMethods())
                if (m.Name == "CreateCopyFromBuffer" && m.GetParameters().Length == 4) create = m;
            if (asBuffer == null || asTask == null || create == null) throw new NoOcrException("이 윈도우에서는 글자 인식을 쓸 수 없습니다.");
            object engine = Engine(tEngine);
            int max = (int)(uint)tEngine.GetProperty("MaxImageDimension").GetValue(null, null);
            MethodInfo run = tEngine.GetMethod("RecognizeAsync");
            asTask = asTask.MakeGenericMethod(tResult);

            StringBuilder text = new StringBuilder();
            // 작은 화면 글자는 두 배로 키우면 훨씬 잘 읽음
            double k = b.Width * 2 <= max ? 2 : Math.Min(1, (double)max / b.Width);
            int y = 0;
            foreach (int end in new Splitter(b).All((int)Math.Min(1600, max / k - 1)))
            {
                int h = end - y, w2 = Math.Max(1, (int)(b.Width * k)), h2 = Math.Max(1, (int)(h * k));
                using (Bitmap part = new Bitmap(w2, h2, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(part))
                    {
                        g.Clear(Color.White);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.DrawImage(b, new Rectangle(0, 0, w2, h2), 0, y, b.Width, h, GraphicsUnit.Pixel);
                    }
                    byte[] px = new byte[w2 * 4 * h2];
                    BitmapData d = part.LockBits(new Rectangle(0, 0, w2, h2), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try { for (int i = 0; i < h2; i++) Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)i * d.Stride), px, i * w2 * 4, w2 * 4); }
                    finally { part.UnlockBits(d); }
                    object soft = Call(create, null, Call(asBuffer, null, px), Enum.ToObject(tFmt, 87), w2, h2);      // 87 = Bgra8
                    try
                    {
                        Task t = (Task)Call(asTask, null, Call(run, engine, soft));
                        if (!t.Wait(60000)) throw new TimeoutException("글자 인식이 너무 오래 걸려 멈췄습니다.");
                        object r = t.GetType().GetProperty("Result").GetValue(t, null);
                        foreach (object l in (IEnumerable)tResult.GetProperty("Lines").GetValue(r, null)) text.Append((string)tLine.GetProperty("Text").GetValue(l, null)).Append("\r\n");
                    }
                    catch (AggregateException ex) { throw ex.InnerException ?? ex; }
                    finally { IDisposable x = soft as IDisposable; if (x != null) x.Dispose(); }
                }
                y = end;
            }
            return text.ToString().TrimEnd();
        }
    }

    // 읽은 글자를 보여 주는 창
    class OcrForm : Form
    {
        readonly TextBox box = new TextBox();
        readonly ToolRow bar = new ToolRow();
        public OcrForm(string text)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "읽은 글자"; Icon = Program.Icon; BackColor = Color.White; ShowInTaskbar = false; KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent;
            box.Multiline = true; box.ScrollBars = ScrollBars.Vertical; box.WordWrap = true; box.BorderStyle = BorderStyle.None;
            box.Font = Ui.Font(15, false); box.ForeColor = Ui.Ink; box.BackColor = Color.White; box.MaxLength = 0;
            box.Text = text;
            Panel pad = new Panel(); pad.Dock = DockStyle.Fill; pad.Padding = new Padding(Ui.Px(16)); box.Dock = DockStyle.Fill; pad.Controls.Add(box);
            bar.RowHeight = 50; bar.Dock = DockStyle.Top;
            BarItem all = new BarItem(); all.Icon = "copy"; all.Text = "모두 복사"; all.Primary = true; all.Click = delegate { CopyAll(); }; bar.Items.Add(all);
            BarItem one = new BarItem(); one.Text = "줄바꿈 없애기"; one.Tip = "줄을 이어 한 문단으로"; one.Click = delegate { box.Text = Join(box.Text); }; bar.Items.Add(one);
            BarItem tip = new BarItem(); tip.Text = "틀린 글자는 여기서 고칠 수 있습니다"; bar.Items.Add(tip);
            Controls.Add(pad); Controls.Add(bar);
            Size = new Size(Ui.Px(620), Ui.Px(520));
            bar.Rescale();
            box.Select(0, 0);
        }
        public static string Join(string t)
        {
            // 빈 줄은 문단 사이로 남기고, 나머지 줄바꿈은 빈칸으로
            StringBuilder b = new StringBuilder();
            foreach (string l in t.Replace("\r\n", "\n").Split('\n'))
            {
                string s = l.Trim();
                if (s.Length == 0) { if (b.Length > 0 && b[b.Length - 1] != '\n') b.Append("\r\n\r\n"); continue; }
                if (b.Length > 0 && b[b.Length - 1] != '\n') b.Append(' ');
                b.Append(s);
            }
            return b.ToString();
        }
        void CopyAll()
        {
            if (box.TextLength == 0) return;
            try { Clipboard.SetDataObject(box.Text, true, 6, 80); bar.Items[2].Text = "복사했습니다"; }
            catch (Exception ex) { Program.Log(ex); bar.Items[2].Text = "복사하지 못했습니다. 다시 눌러 주세요"; }
            bar.Rescale();
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) { if (k == Keys.Escape) { Close(); return true; } return base.ProcessCmdKey(ref m, k); }
    }
}
