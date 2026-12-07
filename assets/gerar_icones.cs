// Gera os ícones do app a partir das imagens em assets\originais.
// Uso: gerar_icones.bat (compila e roda este arquivo).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class GerarIcones
{
    static string dir;

    static int Main(string[] args)
    {
        dir = args.Length > 0 ? args[0] : ".";
        string orig = Path.Combine(dir, "originais");

        // 1) Logo: cantos arredondados transparentes + .ico em vários tamanhos
        using (var src = new Bitmap(Path.Combine(orig, "logo.png")))
        using (var logo = RoundMask(src, new RectangleF(34, 34, 1186, 1186), 205))
        {
            Save(Resize(logo, 256), "logo.png");
            WriteIco(logo, new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }, Path.Combine(dir, "app.ico"));
        }

        // 2) Pacote do painel: recorta cada ícone e torna o fundo transparente
        using (var sheet = new Bitmap(Path.Combine(orig, "pacote_dashboard.png")))
        {
            Color bg = sheet.GetPixel(20, 20);
            Save(Resize(Key(Crop(sheet, 140, 120, 430, 430), bg), 96), "ico_download.png");
            Save(Resize(Key(Crop(sheet, 682, 120, 430, 430), bg), 96), "ico_upload.png");
            Save(Resize(Key(Crop(sheet, 112, 622, 476, 476), bg), 96), "ico_latencia.png");
            Save(Resize(Key(Crop(sheet, 650, 620, 490, 490), bg), 96), "ico_variacao.png");
        }

        // 3) Escudo de estabilidade
        using (var sh = new Bitmap(Path.Combine(orig, "escudo.png")))
        {
            Color bg = sh.GetPixel(20, 20);
            Save(Resize(Key(Crop(sh, 102, 96, 1050, 1050), bg), 160), "escudo.png");
        }
        Console.WriteLine("ok");
        return 0;
    }

    static void Save(Bitmap b, string name)
    {
        b.Save(Path.Combine(dir, name), ImageFormat.Png);
        b.Dispose();
    }

    static Bitmap Crop(Bitmap s, int x, int y, int w, int h)
    {
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b))
            g.DrawImage(s, new Rectangle(0, 0, w, h), new Rectangle(x, y, w, h), GraphicsUnit.Pixel);
        return b;
    }

    static Bitmap Resize(Bitmap s, int size)
    {
        var b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(s, new Rectangle(0, 0, size, size), 0, 0, s.Width, s.Height, GraphicsUnit.Pixel, ia);
            }
        }
        return b;
    }

    // Transforma o fundo escuro em transparência, preservando o brilho do neon.
    static Bitmap Key(Bitmap s, Color bg)
    {
        var b = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppArgb);
        var rs = s.LockBits(new Rectangle(0, 0, s.Width, s.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var rd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int n = s.Width * s.Height * 4;
        var px = new byte[n];
        System.Runtime.InteropServices.Marshal.Copy(rs.Scan0, px, 0, n);
        double[] bgc = { bg.B, bg.G, bg.R };
        for (int i = 0; i < n; i += 4)
        {
            double a = 0;
            for (int c = 0; c < 3; c++)
                a = Math.Max(a, (px[i + c] - bgc[c]) / (255.0 - bgc[c]));
            a = Math.Min(1, Math.Max(0, (a - 0.03) / 0.97));
            if (a <= 0) { px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 0; continue; }
            for (int c = 0; c < 3; c++)
            {
                double v = (px[i + c] - bgc[c] * (1 - a)) / a;
                px[i + c] = (byte)Math.Min(255, Math.Max(0, v));
            }
            px[i + 3] = (byte)Math.Round(a * 255);
        }
        System.Runtime.InteropServices.Marshal.Copy(px, 0, rd.Scan0, n);
        s.UnlockBits(rs);
        b.UnlockBits(rd);
        s.Dispose();
        return b;
    }

    static Bitmap RoundMask(Bitmap s, RectangleF r, float radius)
    {
        var b = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b))
        using (var path = new GraphicsPath())
        using (var tb = new TextureBrush(s))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(tb, path);
        }
        return b;
    }

    static void WriteDib(Bitmap b, Stream s)
    {
        int w = b.Width, h = b.Height, maskRow = ((w + 31) / 32) * 4;
        var bw = new BinaryWriter(s);
        bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((short)1); bw.Write((short)32);
        bw.Write(0); bw.Write(w * h * 4 + maskRow * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
        for (int y = h - 1; y >= 0; y--)
            for (int x = 0; x < w; x++)
            {
                Color c = b.GetPixel(x, y);
                bw.Write(c.B); bw.Write(c.G); bw.Write(c.R); bw.Write(c.A);
            }
        bw.Write(new byte[maskRow * h]);
        bw.Flush();
    }

    static void WriteIco(Bitmap src, int[] sizes, string path)
    {
        // 256 px em PNG; os demais no formato clássico (DIB 32 bits), que todo leitor de ícone entende.
        var pngs = new List<byte[]>();
        foreach (int sz in sizes)
            using (var b = Resize(src, sz))
            using (var ms = new MemoryStream())
            {
                if (sz >= 256) b.Save(ms, ImageFormat.Png);
                else WriteDib(b, ms);
                pngs.Add(ms.ToArray());
            }
        using (var fs = File.Create(path))
        using (var w = new BinaryWriter(fs))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(pngs[i].Length); w.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (var p in pngs) w.Write(p);
        }
    }
}
