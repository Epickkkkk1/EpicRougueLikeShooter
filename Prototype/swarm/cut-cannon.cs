using System;
using System.Drawing;
using System.Drawing.Imaging;

class CutCannon
{
    static int w, h, stride;
    static byte[] raw;
    static bool[] bg;
    static int[] q;
    static int qt;

    static void Consider(int x, int y)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        int i = y * w + x;
        if (bg[i]) return;
        int o = y * stride + x * 3;
        int b = raw[o], g = raw[o + 1], r = raw[o + 2];
        if (r > 48 || g > 48 || b > 48) return;
        bg[i] = true;
        q[qt++] = i;
    }

    static void Main(string[] args)
    {
        using (var img = new Bitmap(args[0]))
        {
            w = img.Width;
            h = img.Height;
            var data = img.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            stride = Math.Abs(data.Stride);
            raw = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, raw, 0, raw.Length);
            img.UnlockBits(data);

            bg = new bool[w * h];
            q = new int[w * h];
            for (int x = 0; x < w; x++) { Consider(x, 0); Consider(x, h - 1); }
            for (int y = 0; y < h; y++) { Consider(0, y); Consider(w - 1, y); }
            for (int qh = 0; qh < qt; qh++)
            {
                int i = q[qh];
                int x = i % w, y = i / w;
                Consider(x - 1, y);
                Consider(x + 1, y);
                Consider(x, y - 1);
                Consider(x, y + 1);
            }

            int minX = w, minY = h, maxX = 0, maxY = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (bg[y * w + x]) continue;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
            }
            const int pad = 2;
            minX = Math.Max(0, minX - pad);
            minY = Math.Max(0, minY - pad);
            maxX = Math.Min(w - 1, maxX + pad);
            maxY = Math.Min(h - 1, maxY + pad);
            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            using (var outBmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
            {
                var outData = outBmp.LockBits(new Rectangle(0, 0, cw, ch), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                int outStride = Math.Abs(outData.Stride);
                var pix = new byte[outStride * ch];
                for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    int sx = minX + x, sy = minY + y;
                    int oi = y * outStride + x * 4;
                    if (bg[sy * w + sx]) continue;
                    int si = sy * stride + sx * 3;
                    pix[oi] = raw[si];
                    pix[oi + 1] = raw[si + 1];
                    pix[oi + 2] = raw[si + 2];
                    pix[oi + 3] = 255;
                }
                System.Runtime.InteropServices.Marshal.Copy(pix, 0, outData.Scan0, pix.Length);
                outBmp.UnlockBits(outData);
                outBmp.Save(args[1], ImageFormat.Png);
            }
            Console.WriteLine("saved " + cw + "x" + ch);
        }
    }
}
