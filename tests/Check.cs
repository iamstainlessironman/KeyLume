using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using D = System.Drawing;

namespace KeyLume
{
    internal static class Check
    {
        private static int count;
        private static readonly string Folder = AppDomain.CurrentDomain.BaseDirectory;
        private static void Assert(bool ok, string name)
        {
            if (!ok) throw new Exception("FAILED: " + name);
            count++;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && args[0] == "--peer")
                {
                    ModeSample sample = InputMode.Read();
                    Console.WriteLine("{0} Open={1} Conversion={2}", sample.Interpret(Detection.Automatic),
                        sample.Open, sample.Conversion);
                    return 0;
                }
                var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                if (args.Length > 0 && args[0] == "--listen") return Listen(application);
                TestKeys();
                TestMode();
                TestGeometry();
                TestOptions();
                TestView();
                if (args.Length > 0 && args[0] == "--desktop") TestDesktop();
                application.Shutdown();
                Console.WriteLine("PASS: " + count + " checks");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
        }

        private static void TestKeys()
        {
            var k = new KeyState();
            Assert(k.Process(20, 0, false, false) == Trigger.Caps, "Caps down");
            Assert(k.Process(20, 0, false, false) == Trigger.None, "Caps auto-repeat");
            Assert(k.Process(20, 0, true, false) == Trigger.None, "Caps up");
            Assert(k.Process(20, 0, false, false) == Trigger.Caps, "Caps re-arm");
            k.Process(20, 0, true, false);
            foreach (int shift in new[] { 16, 160, 161 })
            {
                Assert(k.Process(shift, 42, false, false) == Trigger.None, "Shift down");
                Assert(k.Process(shift, 42, true, false) == Trigger.Shift, "Shift up");
            }
            k.Process(16, 42, false, false);
            k.Process(65, 30, false, false);
            k.Process(65, 30, true, false);
            Assert(k.Process(16, 42, true, false) == Trigger.None, "Shift+A");
            k.Process(16, 54, false, true);
            Assert(k.Process(16, 54, true, false) == Trigger.None, "Ctrl+Shift");
            k.Process(16, 42, false, false);
            k.Process(16, 54, false, false);
            k.Process(16, 42, true, false);
            Assert(k.Process(16, 54, true, false) == Trigger.None, "both Shifts");
        }

        private static void TestMode()
        {
            var m = new ModeSample { LangId = 0x804, Open = 1, Conversion = 1 };
            Assert(m.Interpret(Detection.Automatic) == Language.Chinese, "open native");
            m.Open = 0;
            Assert(m.Interpret(Detection.Automatic) == Language.English, "closed with stale native bit");
            Assert(m.Interpret(Detection.Conversion) == Language.Chinese, "force conversion");
            m.Open = 1; m.Conversion = 1024;
            Assert(m.Interpret(Detection.Automatic) == Language.English, "alphanumeric");
            Assert(m.Interpret(Detection.OpenStatus) == Language.Chinese, "force open status");
            m.Conversion = 1025;
            Assert(m.Interpret(Detection.Automatic) == Language.Chinese, "native bit + punctuation");
            m.Open = m.Conversion = null;
            Assert(m.Interpret(Detection.Automatic) == Language.Unknown, "unavailable IME");
            m.LangId = 0x409;
            Assert(m.Interpret(Detection.Automatic) == Language.English, "US layout");
            Assert(Indicator.Text(true, true, true, Language.Chinese) == "A中", "pinned both");
            Assert(Indicator.Text(true, false, false, Language.Unknown) == "a", "lowercase");
            Assert(Indicator.Text(false, true, true, Language.English) == "英", "English only");
            Assert(Indicator.Text(false, false, false, Language.Unknown) == "", "both off");
        }

        private static void TestGeometry()
        {
            var area = new Desktop { Work = new D.Rectangle(-1920, 100, 1920, 1040), Scale = 1.5 };
            var size = new D.Size(100, 80);
            D.Point[] targets = {
                new D.Point(-1900,120), new D.Point(-120,120), new D.Point(-1010,580),
                new D.Point(-1900,1040), new D.Point(-120,1040)
            };
            foreach (Placement pos in Enum.GetValues(typeof(Placement)))
                Assert(area.Origin(size, pos, 20) == targets[(int)pos], "screen position " + pos);
            Assert(area.Pixels(76) == 114, "150 percent scale");
            foreach (int ms in Options.Durations)
            {
                int fade = Math.Min(440, ms * 2 / 5);
                Assert(Overlay.Fraction(0, ms, fade) == 1, "initial visibility");
                Assert(Overlay.Fraction(ms + 10, ms, fade) == (ms == 0 ? 1 : 0), "fade end or pinned");
                if (ms > 0) Assert(Math.Abs(Overlay.Fraction(ms - fade / 2, ms, fade) - .5) < .001, "mid fade");
            }
        }

        private static void TestOptions()
        {
            string file = Path.Combine(Folder, "check-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                var o = Options.Load(file);
                Assert(o.Caps && o.Ime && o.Duration == 1000, "defaults");
                o.Save(file);
                o.Position = Placement.TopLeft;
                o.Light = true; o.Screen = DisplayTarget.Primary;
                o.Duration = 0; o.Method = Detection.OpenStatus;
                o.Opacity = 80; o.Caps = false; o.Size = 100;
                o.Save(file);
                o = Options.Load(file);
                Assert(o.Pinned && o.Light && o.Opacity == 80 && !o.Caps && o.Ime && o.Size == 100, "save/load");
                Assert(o.Position == Placement.TopLeft && o.Screen == DisplayTarget.Primary &&
                    o.Method == Detection.OpenStatus, "mode persistence");
                File.WriteAllText(file, "Position=-9\nOpacity=300\nSize=oops\nDurationMs=-200\nScreen=bad");
                o = Options.Load(file);
                Assert(o.Position == Placement.BottomRight && o.Opacity == 95 && o.Size == 76 &&
                    o.Duration == 1000 && o.Screen == DisplayTarget.ActiveWindow, "reject corrupt values");
            }
            finally { if (File.Exists(file)) File.Delete(file); }
        }

        private static void TestView()
        {
            int changes = 0;
            Options options = new Options();
            var s = new Settings(options, delegate { changes++; }, delegate { });
            var view = s.View;
            var root = (FrameworkElement)view.Content;
            var size = new Size(view.Width, view.Height);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            var frame = new RenderTargetBitmap((int)(size.Width*1.5),(int)(size.Height*1.5),144,144,PixelFormats.Pbgra32);
            frame.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(frame));
            using (var file = File.Create(Path.Combine(Folder, "Settings.png"))) png.Save(file);
            Assert(changes == 0, "opening settings preserves preferences");
            ((ComboBox)view.FindName("Duration")).SelectedIndex = 6;
            ((RadioButton)view.FindName("Center")).IsChecked = true;
            ((RadioButton)view.FindName("Light")).IsChecked = true;
            ((RadioButton)view.FindName("Small")).IsChecked = true;
            ((Slider)view.FindName("Alpha")).Value = 75;
            Assert(options.Pinned && options.Position == Placement.Center && options.Light &&
                options.Size == 56 && options.Opacity == 75, "settings bindings");
            ((Button)view.FindName("Reset")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(options.Size == 76 && options.Duration == 1000 && !options.Light &&
                options.Opacity == 95 && options.Position == Placement.BottomRight, "reset all");
            s.ClosingForExit = true;
            view.Close();
            using (var sheet = new D.Bitmap(1000,350))
            using (var g = D.Graphics.FromImage(sheet))
            {
                g.Clear(D.Color.FromArgb(203,222,225));
                int row = 0;
                foreach (bool light in new[] { false, true })
                {
                    int x = 12;
                    foreach (string text in new[] { "A", "a", "中", "英", "a中" })
                    {
                        D.Size wh = Art.Dimensions(120, text.Length == 2);
                        using (var stamp = new D.Bitmap(wh.Width, wh.Height, D.Imaging.PixelFormat.Format32bppPArgb))
                        {
                            Art.Draw(stamp, text, 120, light);
                            g.DrawImageUnscaled(stamp, x, 6 + row * 175);
                        }
                        x += wh.Width + 8;
                    }
                    row++;
                }
                sheet.Save(Path.Combine(Folder, "Badges.png"), D.Imaging.ImageFormat.Png);
            }
        }

        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct Input
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(8)] public ushort Key;
            [FieldOffset(10)] public ushort Scan;
            [FieldOffset(12)] public uint Flags;
        }
        [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Bounds rect);
        [DllImport("user32.dll", EntryPoint="GetWindowLongW")] private static extern int GetStyle(IntPtr window, int index);
        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public int Left, Top, Right, Bottom; }

        private static void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void Tap(IntPtr owner, ushort key, ushort scan)
        {
            Assert(owner == InputMode.GetForegroundWindow(), "test owns foreground before tap");
            foreach (int modifier in new[] { 16, 17, 18, 91, 92 })
                if (GetAsyncKeyState(modifier) < 0) throw new Exception("Other modifier held. Stopping test.");
            var down = new Input { Type = 1, Key = key, Scan = scan };
            var up = down;
            up.Flags = 2;
            Assert(IntPtr.Size == 8 && SendInput(2, new[] { down, up }, Marshal.SizeOf(down)) == 2, "tap");
            Pump(390);
        }

        private static string Peer()
        {
            var info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--peer")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            using (var peer = Process.Start(info))
            {
                Stopwatch wait = Stopwatch.StartNew();
                while (!peer.HasExited && wait.ElapsedMilliseconds < 4000) Pump(10);
                Assert(peer.HasExited && peer.ExitCode == 0, "background reader");
                string status = peer.StandardOutput.ReadToEnd().Trim();
                Console.WriteLine("Cross-process: " + status);
                return status.Split(' ')[0];
            }
        }

        private static object Field(object obj, string name)
        {
            return obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj);
        }

        private static string VisibleText(Overlay badge)
        {
            if (!IsWindowVisible(badge.Handle)) return "(hidden)";
            string glyph = Field(badge, "lastText").ToString();
            return glyph.Replace("中", "CN").Replace("英", "EN");
        }

        // Exercise the actual tray controller from a second, background
        // process. Its only output is the text displayed in its own badge.
        private static int Listen(Application app)
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            using (Program program = (Program)Activator.CreateInstance(typeof(Program), true))
            {
                var indicator = (Indicator)Field(program, "indicator");
                var badge = (Overlay)Field(indicator, "badge");
                var options = (Options)Field(program, "options");
                options.Duration = 2000;
                options.Position = Placement.TopLeft;
                Console.WriteLine("ready");
                System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                    while (Console.ReadLine() == "status")
                        app.Dispatcher.Invoke(new Action(delegate { Console.WriteLine(VisibleText(badge)); }));
                    app.Dispatcher.BeginInvoke(new Action(app.Shutdown));
                });
                return app.Run();
            }
        }

        private static string Receive(Process listener)
        {
            var line = listener.StandardOutput.ReadLineAsync();
            Stopwatch wait = Stopwatch.StartNew();
            while (!line.IsCompleted && wait.ElapsedMilliseconds < 4000) Pump(10);
            if (!line.IsCompleted || line.Result == null) throw new Exception("Background application did not respond.");
            return line.Result;
        }

        private static string BackgroundDisplay(Process listener)
        {
            listener.StandardInput.WriteLine("status");
            return Receive(listener);
        }

        private static void TestDesktop()
        {
            var o = new Options { Duration = 2000 };
            var setup = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--listen")
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true,
                CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            using (var listener = new Process { StartInfo = setup })
            using (var ind = new Indicator(o))
            {
                var s = new Settings(o, delegate { }, ind.Preview);
                var badge = (Overlay)Field(ind, "badge");
                bool listening = false;
                try
                {
                    s.Open();
                    var handle = new System.Windows.Interop.WindowInteropHelper(s.View).Handle;
                    var edit = (TextBox)s.View.FindName("Test");
                    Pump(220);
                    s.View.Activate();
                    System.Windows.Input.Keyboard.Focus(edit);
                    Pump(420);
                    if (handle != InputMode.GetForegroundWindow())
                    {
                        Console.WriteLine("Waiting for focus in the test window (45 seconds).");
                        for (int attempt = 0; attempt < 180; attempt++)
                        {
                            Pump(250);
                            if (!s.View.IsVisible) break;
                            if (s.Testing && handle == InputMode.GetForegroundWindow()) break;
                        }
                    }
                    Console.WriteLine("Active={0} WpfFocus={1} Foreground={2}", s.View.IsActive, s.Testing,
                         handle == InputMode.GetForegroundWindow());
                    Console.WriteLine("Startup preference accessible: " + ((CheckBox)s.View.FindName("AutoStart")).IsEnabled);
                    Assert(s.Testing && handle == InputMode.GetForegroundWindow(), "test edit has keyboard focus");
                    ind.Preview();
                    Pump(110);
                    Assert(VisibleText(badge) == "ACN", "preview visible");
                    Assert((GetStyle(badge.Handle, -20) & 0x080800a8) == 0x080800a8, "topmost, click-through, no activate");
                    Bounds rect;
                    Assert(GetWindowRect(badge.Handle, out rect) && rect.Right > rect.Left + 50 &&
                        rect.Bottom > rect.Top + 40, "layered window dimensions");
                    Console.WriteLine("Overlay size: {0}x{1}", rect.Right - rect.Left, rect.Bottom - rect.Top);
                    ind.Reset(false, false);
                    listening = listener.Start();
                    Assert(Receive(listener) == "ready", "tray controller in background");
                    string before = Peer();
                    Tap(handle, 0xa0, 0x2a);
                    string first = VisibleText(badge);
                    string back1 = BackgroundDisplay(listener);
                    string after = Peer();
                    Tap(handle, 0xa0, 0x2a);
                    string second = VisibleText(badge);
                    string back2 = BackgroundDisplay(listener);
                    string restored = Peer();
                    Console.WriteLine("Shift badges: {0}, {1}. Background: {2}, {3}", first, second, back1, back2);
                    Assert(before == restored, "Shift restored state");
                    Assert(first == (after == "Chinese" ? "CN" : after == "English" ? "EN" : "?") &&
                        second == (restored == "Chinese" ? "CN" : restored == "English" ? "EN" : "?"), "Shift matches IME");
                    Assert(first == back1 && second == back2, "background Shift matches");
                    bool initial = Keyboard.CapsOn;
                    Tap(handle, 0x14, 0x3a);
                    bool on = Keyboard.CapsOn;
                    first = VisibleText(badge);
                    back1 = BackgroundDisplay(listener);
                    if (on != initial) Tap(handle, 0x14, 0x3a);
                    second = VisibleText(badge);
                    back2 = BackgroundDisplay(listener);
                    Console.WriteLine("Caps badges: {0}, {1}. Background: {2}, {3}", first, second, back1, back2);
                    Assert(initial != on && Keyboard.CapsOn == initial, "Caps toggled and restored");
                    Assert(first == (on ? "A" : "a") && second == (initial ? "A" : "a"), "Caps matches");
                    Assert(first == back1 && second == back2, "background Caps matches");
                    Assert(s.Testing && handle == InputMode.GetForegroundWindow(), "overlay preserves focus");
                    o.Duration = 500;
                    ind.Preview();
                    Pump(680);
                    Assert(!IsWindowVisible(badge.Handle), "timed fade completes");
                    o.Duration = 0;
                    ind.Reset(false, false);
                    Pump(800);
                    Console.WriteLine("Pinned badge: " + VisibleText(badge));
                    Assert(IsWindowVisible(badge.Handle) && Field(badge, "lastText").ToString().Length == 2, "pinned pair");
                    ind.Reset(true, false);
                    Assert(!IsWindowVisible(badge.Handle), "pause hides badge");
                    ComboBox drop = (ComboBox)s.View.FindName("Duration");
                    drop.IsDropDownOpen = true;
                    Pump(180);
                    Assert(drop.IsDropDownOpen && drop.ItemContainerGenerator.ContainerFromIndex(6) != null, "duration popup");
                    drop.IsDropDownOpen = false;
                    s.View.Close();
                    Assert(!s.View.IsVisible, "close hides settings");
                    s.Open();
                    Assert(s.View.IsVisible, "reopen");
                }
                finally
                {
                    s.ClosingForExit = true; s.View.Close();
                    if (listening)
                    {
                        listener.StandardInput.Close();
                        if (!listener.WaitForExit(2500)) Console.WriteLine("Background process shutdown delayed.");
                    }
                }
            }
        }
    }
}
