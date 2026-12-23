using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;

namespace KeyLume
{
    internal struct Desktop
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int kind,
            out uint x, out uint y);

        internal Rectangle Work;
        internal double Scale;
        internal int Pixels(int dip) { return (int)Math.Round(dip * Scale); }

        internal static Desktop Current(DisplayTarget target)
        {
            Point point;
            IntPtr monitor;
            if (target == DisplayTarget.Pointer && GetCursorPos(out point))
                monitor = MonitorFromPoint(point, 2);
            else if (target == DisplayTarget.ActiveWindow)
                monitor = MonitorFromWindow(InputMode.GetForegroundWindow(), 1);
            else monitor = MonitorFromPoint(Point.Empty, 1);
            MonitorInfo info = new MonitorInfo();
            info.Size = Marshal.SizeOf(info);
            Rectangle area = SystemInformation.WorkingArea;
            if (GetMonitorInfo(monitor, ref info))
                area = Rectangle.FromLTRB(info.Work.Left, info.Work.Top, info.Work.Right, info.Work.Bottom);
            uint x, y;
            double scale = GetDpiForMonitor(monitor, 0, out x, out y) == 0 && x > 0 ? x / 96.0 : 1;
            return new Desktop { Work = area, Scale = scale };
        }

        internal Point Origin(Size size, Placement placement, int gap)
        {
            int x = Work.Left + gap, y = Work.Top + gap;
            if (placement == Placement.Center)
                return new Point(Work.Left + (Work.Width - size.Width) / 2, Work.Top + (Work.Height - size.Height) / 2);
            if (placement == Placement.TopRight || placement == Placement.BottomRight)
                x = Work.Right - gap - size.Width;
            if (placement == Placement.BottomLeft || placement == Placement.BottomRight)
                y = Work.Bottom - gap - size.Height;
            return new Point(x, y);
        }
    }

    // A click-through, no-activate layered window. Reuse its premultiplied
    // bitmap for all fade frames; changing opacity does not redraw the text.
    internal sealed class Overlay : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            public int Size, Width, Height;
            public ushort Planes, BitsPerPixel;
            public int Compression, ImageSize, X, Y, Used, Important;
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Blend { public byte Op, Flags, Alpha, Format; }

        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint colors,
            out IntPtr bits, IntPtr mapping, uint offset);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr dst, ref Point at,
            ref Size size, IntPtr src, ref Point origin, uint key, ref Blend blend, uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after,
            int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int cmd);

        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render);
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly IntPtr dc;
        private IntPtr dib, old, bits;
        private Size dimensions;
        private Point location;
        private int lastSide, duration, fade, opacity;
        private bool lastLight;
        private string lastText;
        internal bool Visible { get; private set; }

        internal Overlay()
        {
            CreateHandle(new CreateParams {
                Caption = "KeyLume.Overlay",
                Style = unchecked((int)0x80000000), // WS_POPUP
                ExStyle = 0x080800a8 // NOACTIVATE, LAYERED, TOOLWINDOW, TRANSPARENT, TOPMOST
            });
            dc = CreateCompatibleDC(IntPtr.Zero);
            timer.Tick += Animate;
        }

        private void ReleaseSurface()
        {
            if (dib == IntPtr.Zero) return;
            SelectObject(dc, old);
            DeleteObject(dib);
            dib = IntPtr.Zero;
        }

        private void Draw(Size size, int side, string text, bool light)
        {
            if (dib == IntPtr.Zero || dimensions != size)
            {
                ReleaseSurface();
                BitmapInfo info = new BitmapInfo { Size = Marshal.SizeOf(typeof(BitmapInfo)),
                    Width = size.Width, Height = -size.Height, Planes = 1, BitsPerPixel = 32 };
                dib = CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                old = SelectObject(dc, dib);
                dimensions = size;
            }
            using (Bitmap bitmap = new Bitmap(size.Width, size.Height, size.Width * 4, PixelFormat.Format32bppPArgb, bits))
                Art.Draw(bitmap, text, side, light);
            lastText = text;
            lastLight = light;
            lastSide = side;
        }

        private void Paint(double alpha)
        {
            var blend = new Blend { Alpha = (byte)Math.Round(2.55 * opacity * alpha), Format = 1 };
            Point zero = Point.Empty;
            UpdateLayeredWindow(Handle, IntPtr.Zero, ref location, ref dimensions, dc, ref zero, 0, ref blend, 2);
        }

        internal void Show(string text, Options options, int milliseconds, bool restart)
        {
            if (string.IsNullOrEmpty(text)) { Hide(); return; }
            Desktop desktop = Desktop.Current(options.Screen);
            int side = desktop.Pixels(options.Size);
            Size size = Art.Dimensions(side, text.Length == 2);
            int gap = desktop.Pixels(options.Margin) - (int)Math.Round(side * Art.Padding / (double)Art.Unit);
            Point p = desktop.Origin(size, options.Position, gap);
            bool redraw = text != lastText || lastSide != side || options.Light != lastLight;
            if (Visible && !restart && !redraw && p == location && opacity == options.Opacity &&
                duration == milliseconds) return;
            if (redraw) Draw(size, side, text, options.Light);
            location = p;
            opacity = options.Opacity;
            if (restart || !Visible || duration != milliseconds)
            {
                timer.Stop();
                duration = milliseconds;
                if (duration > 0)
                {
                    fade = Math.Min(440, duration * 2 / 5);
                    elapsed.Restart();
                    timer.Interval = TimeSpan.FromMilliseconds(duration - fade);
                    timer.Start();
                }
            }
            Paint(1);
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x53); // SHOWWINDOW | NOACTIVATE | NOMOVE | NOSIZE
            Visible = true;
        }

        internal static double Fraction(double ms, double duration, double fade)
        {
            if (duration <= 0 || ms <= duration - fade) return 1;
            if (ms >= duration) return 0;
            double t = (duration - ms) / fade;
            return t * t * (3 - 2 * t);
        }

        private void Animate(object sender, EventArgs args)
        {
            double alpha = Fraction(elapsed.Elapsed.TotalMilliseconds, duration, fade);
            if (alpha <= 0) { Hide(); return; }
            timer.Interval = TimeSpan.FromMilliseconds(16);
            Paint(alpha);
        }

        internal void Hide()
        {
            timer.Stop();
            if (Visible) ShowWindow(Handle, 0);
            Visible = false;
        }

        public void Dispose()
        {
            Hide();
            ReleaseSurface();
            DeleteDC(dc);
            DestroyHandle();
        }
    }
}
