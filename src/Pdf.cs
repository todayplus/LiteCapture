using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace LiteCapture
{
    // 긴 그림을 글자 줄을 가르지 않고 나눌 자리 찾기 (PDF 쪽 나누기, 글자 인식 조각 나누기)
    class Splitter
    {
        readonly int[] quiet;       // 위로 몇 줄째 변화가 없는지 (글자 줄 사이의 빈 띠. 세로선만 지나가는 곳도 포함)
        readonly int h;

        public Splitter(Bitmap b)
        {
            h = b.Height; quiet = new int[h];
            int w = b.Width;
            byte[] prev = new byte[w * 3], cur = new byte[w * 3];
            BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), cur, 0, cur.Length);
                    int diff = 0;
                    if (y > 0) for (int x = 1; x < cur.Length; x += 3) if (Math.Abs(cur[x] - prev[x]) > 12 && ++diff > 2) break;
                    quiet[y] = y > 0 && diff <= 2 ? quiet[y - 1] + 1 : 0;
                    byte[] t = prev; prev = cur; cur = t;
                }
            }
            finally { b.UnlockBits(d); }
        }

        // from에서 시작해 길이 max를 넘지 않는 끝 줄. 마지막 25% 안에서 가장 넉넉한 빈 띠의 가운데
        public int Next(int from, int max)
        {
            int hi = from + max;
            if (hi >= h) return h;
            int lo = from + max * 3 / 4, best = -1; double score = 0;
            for (int y = hi; y > lo; y--)
            {
                int run = Math.Min(quiet[y], y - lo);
                if (run < 4) continue;
                double s = Math.Min(run, 40) + 14.0 * (y - lo) / (hi - lo);
                if (s > score) { score = s; best = y - Math.Min(run, 40) / 2; }
                y -= Math.Max(0, run - 1);
            }
            return best > from ? best : hi;
        }

        public List<int> All(int max)
        {
            List<int> cuts = new List<int>(); int y = 0;
            while (y < h) { y = Next(y, max); cuts.Add(y); }
            return cuts;
        }
    }

    // 그림을 A4 여러 쪽의 PDF로 저장 (바깥 라이브러리 없이 직접 씀)
    static class Pdf
    {
        const double PageW = 595.28, PageH = 841.89, Margin = 28.35;     // A4, 여백 10mm

        public static int Save(Bitmap b, string path, string title)
        {
            double inW = PageW - Margin * 2, inH = PageH - Margin * 2, scale = Math.Min(0.75, inW / b.Width);   // 96dpi 화면 크기보다 크게 늘리지 않음
            bool land = b.Width > b.Height && b.Width * 0.75 > inW;          // 가로로 긴 한 장은 가로 용지
            double pw = land ? PageH : PageW, ph = land ? PageW : PageH;
            if (land) scale = Math.Min(0.75, Math.Min(inH / b.Width, inW / b.Height));
            List<int> cuts;
            if (land || b.Height * scale <= inH) { cuts = new List<int>(); cuts.Add(b.Height); }
            else cuts = new Splitter(b).All((int)(inH / scale));

            string tmp = path + ".tmp";
            try
            {
                using (FileStream f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    List<long> at = new List<long>();
                    Put(f, "%PDF-1.5\n%\u00e2\u00e3\u00cf\u00d3\n");
                    int n = cuts.Count;
                    // 1 목록, 2 쪽 모음, 3 문서 정보, 그다음 쪽마다 셋(쪽·내용·그림)
                    StringBuilder kids = new StringBuilder();
                    for (int i = 0; i < n; i++) kids.Append(4 + i * 3).Append(" 0 R ");
                    Obj(f, at, "<< /Type /Catalog /Pages 2 0 R >>");
                    Obj(f, at, "<< /Type /Pages /Count " + n + " /Kids [ " + kids + "] >>");
                    Obj(f, at, "<< /Title " + Hex(title) + " /Producer (LiteCapture) /CreationDate (D:" + DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + ") >>");
                    int y = 0;
                    for (int i = 0; i < n; i++)
                    {
                        int h = cuts[i] - y, id = 4 + i * 3;
                        double dw = b.Width * scale, dh = h * scale, x = (pw - dw) / 2, top = ph - Margin;
                        Obj(f, at, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + N(pw) + " " + N(ph) + "] /Contents " + (id + 1) + " 0 R /Resources << /XObject << /I " + (id + 2) + " 0 R >> >> >>");
                        string c = "q " + N(dw) + " 0 0 " + N(dh) + " " + N(x) + " " + N(top - dh) + " cm /I Do Q";
                        Obj(f, at, "<< /Length " + c.Length + " >>\nstream\n" + c + "\nendstream");
                        WriteImage(f, at, b, y, h);
                        y = cuts[i];
                    }
                    long xref = f.Position;
                    Put(f, "xref\n0 " + (at.Count + 1) + "\n0000000000 65535 f \n");
                    foreach (long a in at) Put(f, a.ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
                    Put(f, "trailer\n<< /Size " + (at.Count + 1) + " /Root 1 0 R /Info 3 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return cuts.Count;
            }
            finally { if (File.Exists(tmp)) try { File.Delete(tmp); } catch { } }
        }

        static void WriteImage(Stream f, List<long> at, Bitmap b, int y, int h)
        {
            int w = b.Width;
            byte[] flat = Deflated(b, y, h);
            byte[] data = flat; string filter = "/Filter /FlateDecode /DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns " + w + " >>";
            if (flat.Length > 1200000)      // 사진이 많은 쪽은 JPEG가 훨씬 작음
            {
                using (Bitmap part = b.Clone(new Rectangle(0, y, w, h), PixelFormat.Format24bppRgb))
                using (MemoryStream m = new MemoryStream())
                {
                    Editor.WriteJpeg(part, m, 92L);
                    if (m.Length < flat.Length / 2) { data = m.ToArray(); filter = "/Filter /DCTDecode"; }
                }
            }
            at.Add(f.Position);
            Put(f, at.Count + " 0 obj\n<< /Type /XObject /Subtype /Image /Width " + w + " /Height " + h + " /ColorSpace /DeviceRGB /BitsPerComponent 8 " + filter + " /Length " + data.Length + " >>\nstream\n");
            f.Write(data, 0, data.Length);
            Put(f, "\nendstream\nendobj\n");
        }

        // 윗줄과의 차이만 적어 압축 (글자 그림이 아주 작아짐)
        static byte[] Deflated(Bitmap b, int y0, int h)
        {
            int w = b.Width, n = w * 3;
            byte[] cur = new byte[n], prev = new byte[n], row = new byte[n + 1];
            uint a = 1, c = 0;
            using (MemoryStream m = new MemoryStream())
            {
                m.WriteByte(0x78); m.WriteByte(0x9C);
                BitmapData d = b.LockBits(new Rectangle(0, y0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    using (DeflateStream z = new DeflateStream(m, CompressionMode.Compress, true))
                        for (int y = 0; y < h; y++)
                        {
                            Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), cur, 0, n);
                            row[0] = 2;
                            for (int x = 0; x < n; x += 3)
                            {
                                row[x + 1] = (byte)(cur[x + 2] - prev[x + 2]);
                                row[x + 2] = (byte)(cur[x + 1] - prev[x + 1]);
                                row[x + 3] = (byte)(cur[x] - prev[x]);
                            }
                            z.Write(row, 0, n + 1);
                            for (int i = 0; i <= n; ) { int e = Math.Min(n + 1, i + 3000); for (; i < e; i++) { a += row[i]; c += a; } a %= 65521; c %= 65521; }
                            byte[] t = prev; prev = cur; cur = t;
                        }
                }
                finally { b.UnlockBits(d); }
                m.WriteByte((byte)(c >> 8)); m.WriteByte((byte)c); m.WriteByte((byte)(a >> 8)); m.WriteByte((byte)a);
                return m.ToArray();
            }
        }

        static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
        static string Hex(string s) { StringBuilder r = new StringBuilder("<FEFF"); foreach (char c in s) r.Append(((int)c).ToString("X4")); return r.Append('>').ToString(); }
        static void Put(Stream f, string s) { byte[] b = new byte[s.Length]; for (int i = 0; i < b.Length; i++) b[i] = (byte)s[i]; f.Write(b, 0, b.Length); }
        static void Obj(Stream f, List<long> at, string body) { at.Add(f.Position); Put(f, at.Count + " 0 obj\n" + body + "\nendobj\n"); }
    }
}
