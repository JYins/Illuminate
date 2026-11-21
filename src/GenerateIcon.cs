using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconGenerator
{
    static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "app.ico";
        int[] sizes = new int[] { 16, 32, 48, 64, 128, 256 };
        List<byte[]> pngImages = new List<byte[]>();

        foreach (int size in sizes)
        {
            using (Bitmap bmp = RenderLogo(size))
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                pngImages.Add(ms.ToArray());
            }
        }

        // Write standard ICO file with embedded PNG frames
        using (FileStream fs = new FileStream(outPath, FileMode.Create))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            // ICONDIR header
            bw.Write((short)0); // Reserved
            bw.Write((short)1); // Type: 1 = ICO
            bw.Write((short)sizes.Length); // Image count

            int offset = 6 + (16 * sizes.Length);
            for (int i = 0; i < sizes.Length; i++)
            {
                int sz = sizes[i];
                byte dim = (sz >= 256) ? (byte)0 : (byte)sz;
                bw.Write(dim); // Width
                bw.Write(dim); // Height
                bw.Write((byte)0); // Color palette
                bw.Write((byte)0); // Reserved
                bw.Write((short)1); // Color planes
                bw.Write((short)32); // Bits per pixel
                bw.Write(pngImages[i].Length); // Image size
                bw.Write(offset); // Offset
                offset += pngImages[i].Length;
            }

            foreach (byte[] img in pngImages)
            {
                bw.Write(img);
            }
        }

        // Also save a 256px PNG preview
        using (Bitmap bmp256 = RenderLogo(256))
        {
            bmp256.Save(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath)), "logo.png"), ImageFormat.Png);
        }

        Console.WriteLine("Generated icon: " + outPath);
    }

    static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        GraphicsPath path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static Bitmap RenderLogo(int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float s = size;
            float pad = s * 0.04f;
            RectangleF bgRect = new RectangleF(pad, pad, s - pad * 2, s - pad * 2);

            // Background rounded square with deep night gradient
            using (GraphicsPath bgPath = RoundedRect(bgRect, s * 0.22f))
            using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                new PointF(0, 0), new PointF(s, s),
                Color.FromArgb(255, 24, 34, 58),
                Color.FromArgb(255, 11, 16, 30)))
            {
                g.FillPath(bgBrush, bgPath);

                // Subtle golden border
                using (Pen borderPen = new Pen(Color.FromArgb(90, 251, 191, 36), Math.Max(1f, s * 0.025f)))
                {
                    g.DrawPath(borderPen, bgPath);
                }
            }

            // Soft radial ambient glow behind bulb
            float cx = s * 0.50f;
            float cy = s * 0.44f;
            float glowR = s * 0.38f;
            using (GraphicsPath glowPath = new GraphicsPath())
            {
                glowPath.AddEllipse(cx - glowR, cy - glowR, glowR * 2, glowR * 2);
                using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                {
                    pgb.CenterColor = Color.FromArgb(145, 251, 191, 36);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, 251, 191, 36) };
                    g.FillPath(pgb, glowPath);
                }
            }

            // Sun / illumination rays around the bulb
            int[] angles = new int[] { -150, -120, -90, -60, -30, 0, 180 };
            using (Pen rayPen = new Pen(Color.FromArgb(220, 253, 224, 71), Math.Max(1.2f, s * 0.045f)))
            {
                rayPen.StartCap = LineCap.Round;
                rayPen.EndCap = LineCap.Round;
                foreach (int deg in angles)
                {
                    double rad = deg * Math.PI / 180.0;
                    float r1 = s * 0.27f;
                    float r2 = s * 0.35f;
                    g.DrawLine(rayPen,
                        cx + (float)(Math.Cos(rad) * r1),
                        cy + (float)(Math.Sin(rad) * r1),
                        cx + (float)(Math.Cos(rad) * r2),
                        cy + (float)(Math.Sin(rad) * r2));
                }
            }

            // Bulb glass body
            float bulbR = s * 0.20f;
            RectangleF bulbRect = new RectangleF(cx - bulbR, cy - bulbR, bulbR * 2, bulbR * 2);
            using (GraphicsPath bulbPath = new GraphicsPath())
            {
                bulbPath.AddEllipse(bulbRect);
                using (LinearGradientBrush bulbBrush = new LinearGradientBrush(
                    new PointF(cx, cy - bulbR), new PointF(cx, cy + bulbR),
                    Color.FromArgb(255, 254, 240, 138),
                    Color.FromArgb(255, 245, 158, 11)))
                {
                    g.FillPath(bulbBrush, bulbPath);
                }
            }

            // Lower neck of bulb
            float neckW = s * 0.19f;
            float neckH = s * 0.10f;
            RectangleF neckRect = new RectangleF(cx - neckW / 2f, cy + bulbR * 0.72f, neckW, neckH);
            using (SolidBrush neckBrush = new SolidBrush(Color.FromArgb(255, 245, 158, 11)))
            {
                g.FillRectangle(neckBrush, neckRect);
            }

            // Bulb metallic base (2 clean rounded bars)
            float baseW = s * 0.20f;
            float baseH = Math.Max(1.5f, s * 0.055f);
            float baseY1 = cy + bulbR * 0.72f + neckH + s * 0.02f;
            using (SolidBrush baseBrush = new SolidBrush(Color.FromArgb(255, 203, 213, 225)))
            {
                using (GraphicsPath bp1 = RoundedRect(new RectangleF(cx - baseW / 2f, baseY1, baseW, baseH), baseH / 2f))
                    g.FillPath(baseBrush, bp1);

                float baseW2 = s * 0.14f;
                float baseY2 = baseY1 + baseH + s * 0.03f;
                using (GraphicsPath bp2 = RoundedRect(new RectangleF(cx - baseW2 / 2f, baseY2, baseW2, baseH), baseH / 2f))
                    g.FillPath(baseBrush, bp2);
            }

            // Inner bright highlight on bulb
            float hlR = bulbR * 0.32f;
            using (SolidBrush hlBrush = new SolidBrush(Color.FromArgb(160, 255, 255, 255)))
            {
                g.FillEllipse(hlBrush, cx - bulbR * 0.45f, cy - bulbR * 0.52f, hlR * 1.1f, hlR * 0.85f);
            }
        }
        return bmp;
    }
}
