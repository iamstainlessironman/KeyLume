using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace KeyLume
{
    internal static class Art
    {
        internal const int Padding = 14;
        internal const int Unit = 80;
        internal const int Pair = 154;

        private static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = 2 * r;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static Bitmap Logo(int side)
        {
            var bitmap = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(side / 64f, side / 64f);
                using (var outline = Round(1, 1, 62, 62, 17))
                using (var fill = new LinearGradientBrush(new Point(9, 0), new Point(54, 64),
                    Color.FromArgb(31, 193, 158), Color.FromArgb(1, 113, 110)))
                using (var border = new Pen(Color.FromArgb(44, 0, 65, 62), 1.5f))
                {
                    g.FillPath(fill, outline);
                    g.DrawPath(border, outline);
                }
                using (var pen = new Pen(Color.White, 7f))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new Point[] { new Point(16, 31), new Point(32, 15), new Point(48, 31) });
                    g.DrawLine(pen, 32, 17, 32, 36);
                }
                using (var bar = Round(16, 44, 32, 7, 3.5f))
                using (var b = new SolidBrush(Color.FromArgb(166, 255, 215))) g.FillPath(b, bar);
            }
            return bitmap;
        }

        internal static Size Dimensions(int side, bool pair)
        {
            double scale = side / (double)Unit;
            return new Size((int)Math.Ceiling(((pair ? Pair : Unit) + 2 * Padding) * scale),
                (int)Math.Ceiling((Unit + 2 * Padding) * scale));
        }

        private static void Glyph(Graphics g, char glyph, float cx, bool light)
        {
            bool latin = glyph == 'A' || glyph == 'a' || glyph == '?';
            bool positive = glyph == 'A' || glyph == '中';
            Color accent = glyph == '?' ? Color.FromArgb(232, 159, 65) :
                positive ? (light ? Color.FromArgb(0, 147, 120) : Color.FromArgb(81, 227, 184)) :
                (light ? Color.FromArgb(69, 111, 208) : Color.FromArgb(139, 178, 255));
            using (var font = new Font(latin ? "Segoe UI" : "Microsoft YaHei UI", 48f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var path = new GraphicsPath())
            using (var fill = new SolidBrush(light ? Color.FromArgb(27, 40, 51) : Color.FromArgb(248, 252, 255)))
            using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
            {
                path.AddString(glyph.ToString(), font.FontFamily, (int)font.Style, 48, PointF.Empty, fmt);
                RectangleF r = path.GetBounds();
                float height = glyph == 'a' ? 27f : (latin ? 33f : 36f);
                float scale = height / r.Height;
                float center = glyph == 'a' ? 39f : 35f;
                using (var m = new Matrix(scale, 0, 0, scale, cx - (r.X + r.Width / 2) * scale,
                    center - (r.Y + r.Height / 2) * scale))
                {
                    path.Transform(m);
                    g.FillPath(fill, path);
                }
            }
            using (var strip = Round(cx - 10, 61, 20, 4, 2))
            using (var brush = new SolidBrush(accent)) g.FillPath(brush, strip);
        }

        internal static void Draw(Bitmap target, string glyphs, int side, bool light)
        {
            using (Graphics g = Graphics.FromImage(target))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(side / (float)Unit, side / (float)Unit);
                g.TranslateTransform(Padding, Padding);
                int width = glyphs.Length == 2 ? Pair : Unit;
                for (int i = 10; i > 0; --i)
                {
                    using (var shadow = Round(-i, 3 - i, width + 2 * i, Unit + 2 * i, 20 + i))
                    using (var brush = new SolidBrush(Color.FromArgb(1 + (10 - i), 4, 19, 35)))
                        g.FillPath(brush, shadow);
                }
                using (var shape = Round(0, 0, width, Unit, 20))
                using (var fill = new LinearGradientBrush(new Point(0, 0), new Point(0, Unit),
                    light ? Color.White : Color.FromArgb(40, 53, 69),
                    light ? Color.FromArgb(244, 248, 250) : Color.FromArgb(19, 29, 42)))
                using (var rim = new Pen(light ? Color.FromArgb(45, 38, 52, 70) : Color.FromArgb(53, 255, 255, 255), 1f))
                {
                    g.FillPath(fill, shape);
                    g.DrawPath(rim, shape);
                }
                if (glyphs.Length == 1) Glyph(g, glyphs[0], 40f, light);
                else
                {
                    using (var divider = new Pen(light ? Color.FromArgb(36, 20, 29, 40) : Color.FromArgb(48, 255, 255, 255), 1f))
                        g.DrawLine(divider, 77f, 18f, 77f, 62f);
                    Glyph(g, glyphs[0], 39f, light);
                    Glyph(g, glyphs[1], 115f, light);
                }
            }
        }
    }
}
