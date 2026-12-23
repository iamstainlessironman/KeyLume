using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace KeyLume
{
    internal sealed class Settings
    {
        internal readonly Window View;
        internal bool ClosingForExit;
        internal bool Testing { get { return View.IsVisible && edit.IsKeyboardFocused; } }
        internal event Action TestChanged;
        internal event Action TogglePause, ExitRequested;
        private readonly MenuItem pause = new MenuItem();
        private readonly Options options;
        private readonly Action changed;
        private readonly CheckBox caps, ime, startup;
        private readonly ComboBox duration, display, method;
        private readonly RadioButton[] positions, sizes, colors;
        private readonly Slider alpha;
        private readonly TextBox edit;
        private bool loading;

        private T Find<T>(string name) where T : FrameworkElement
        {
            return (T)View.FindName(name);
        }

        private static SolidColorBrush Brush(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        private RadioButton[] Buttons(params string[] names)
        {
            return Array.ConvertAll(names, delegate(string name) { return Find<RadioButton>(name); });
        }

        internal Settings(Options options, Action changed, Action preview)
        {
            this.options = options;
            this.changed = changed;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("KeyLume.Settings.xaml"))
                View = (Window)XamlReader.Load(stream);
            WindowChrome.SetWindowChrome(View, new WindowChrome {
                CaptionHeight = 0, CornerRadius = new CornerRadius(0),
                GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0),
                UseAeroCaptionButtons = false
            });
            View.MaxHeight = Math.Max(310, SystemParameters.WorkArea.Height - 24);
            View.MaxWidth = Math.Max(600, SystemParameters.WorkArea.Width - 20);
            using (var img = Art.Logo(96))
            using (var stream = new MemoryStream())
            {
                img.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                stream.Position = 0;
                var logo = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                View.Icon = logo;
                Find<Image>("Logo").Source = logo;
            }
            caps = Find<CheckBox>("Caps");
            ime = Find<CheckBox>("Ime");
            startup = Find<CheckBox>("AutoStart");
            duration = Find<ComboBox>("Duration");
            display = Find<ComboBox>("Screen");
            method = Find<ComboBox>("Detection");
            positions = Buttons(Enum.GetNames(typeof(Placement)));
            sizes = Buttons("Small", "Medium", "Large");
            colors = Buttons("Dark", "Light");
            alpha = Find<Slider>("Alpha");
            edit = Find<TextBox>("Test");
            duration.ItemsSource = new[] { "0.5 秒", "1 秒", "1.5 秒", "2 秒", "3 秒", "5 秒", "常驻桌面" };
            display.ItemsSource = new[] { "跟随当前窗口", "跟随鼠标", "主显示器" };
            method.ItemsSource = new[] { "自动识别", "读取转换模式", "读取开关状态" };
            LoadValues(options);
            foreach (var group in new[] { positions, sizes, colors })
                foreach (RadioButton radio in group) radio.Checked += Apply;
            caps.Click += Apply;
            ime.Click += Apply;
            duration.SelectionChanged += Apply;
            display.SelectionChanged += Apply;
            method.SelectionChanged += Apply;
            alpha.ValueChanged += Apply;
            startup.Click += delegate {
                try { Startup.Change(startup.IsChecked == true); }
                catch (Exception ex)
                {
                    ReloadStartup();
                    MessageBox.Show(View, "未能更改开机自启。\n" + ex.Message, "键语灯",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            };
            Find<Button>("Reset").Click += delegate {
                var defaults = new Options();
                options.Margin = defaults.Margin;
                LoadValues(defaults);
                Apply(null, null);
            };
            Find<Button>("Preview").Click += delegate { preview(); };
            Button pill = Find<Button>("StatusPill");
            var menu = new ContextMenu {
                PlacementTarget = pill, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                VerticalOffset = 5, FontFamily = View.FontFamily, FontSize = 13, MinWidth = 146
            };
            pause.Click += delegate { if (TogglePause != null) TogglePause(); };
            var quit = new MenuItem { Header = "退出键语灯" };
            quit.Click += delegate { if (ExitRequested != null) ExitRequested(); };
            menu.Items.Add(pause);
            menu.Items.Add(new Separator());
            menu.Items.Add(quit);
            pill.Click += delegate { menu.IsOpen = true; };
            Find<Button>("Minimize").Click += delegate { View.Hide(); };
            Find<Button>("CloseWindow").Click += delegate { View.Hide(); };
            Find<Grid>("DragBar").MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ButtonState == MouseButtonState.Pressed) View.DragMove();
            };
            View.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                if (!ClosingForExit) { e.Cancel = true; View.Hide(); }
            };
            View.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape && !e.Handled) View.Hide();
            };
            View.StateChanged += delegate {
                if (View.WindowState == WindowState.Minimized) View.Hide();
            };
            View.IsVisibleChanged += delegate {
                if (!View.IsVisible) { edit.Clear(); KeyboardFocusClear(); }
            };
            edit.GotKeyboardFocus += delegate { SetTestFocus(true); };
            edit.LostKeyboardFocus += delegate { KeyboardFocusClear(); };
            ReloadStartup();
            UpdateColors(options);
            UpdateStatus(false);
        }

        private void KeyboardFocusClear()
        {
            edit.Clear();
            SetTestFocus(false);
        }

        private void SetTestFocus(bool focused)
        {
            Find<TextBlock>("Hint").Visibility = focused ? Visibility.Hidden : Visibility.Visible;
            Find<Border>("TestBorder").BorderBrush = Brush(focused ? "#008A77" : "#DCE4E9");
            if (!focused) Find<TextBlock>("TestStatus").Text = "";
            if (TestChanged != null) TestChanged();
        }

        internal void ShowTest(string state)
        {
            if (Testing) Find<TextBlock>("TestStatus").Text = state;
        }

        internal void UpdateStatus(bool paused)
        {
            string text = paused ? "已暂停" : (!options.Caps && !options.Ime ? "提示已关闭" : "运行中");
            bool live = text == "运行中";
            Find<TextBlock>("Status").Text = text;
            Find<TextBlock>("Status").Foreground = Brush(live ? "#006E5F" : "#665228");
            Find<Button>("StatusPill").Background = Brush(live ? "#D9F1EA" : "#FFF0D5");
            Find<System.Windows.Shapes.Ellipse>("StatusDot").Fill = Brush(live ? "#04997E" : "#CD8C27");
            pause.Header = paused ? "继续提示" : "暂停提示";
        }

        private void LoadValues(Options o)
        {
            loading = true;
            caps.IsChecked = o.Caps;
            ime.IsChecked = o.Ime;
            positions[(int)o.Position].IsChecked = true;
            sizes[Array.IndexOf(Options.Sizes, o.Size)].IsChecked = true;
            colors[o.Light ? 1 : 0].IsChecked = true;
            duration.SelectedIndex = Array.IndexOf(Options.Durations, o.Duration);
            display.SelectedIndex = (int)o.Screen;
            method.SelectedIndex = (int)o.Method;
            alpha.Value = o.Opacity;
            loading = false;
        }

        private static int Selected(RadioButton[] group)
        {
            return Math.Max(0, Array.FindIndex(group, delegate(RadioButton item) { return item.IsChecked == true; }));
        }

        private void Apply(object sender, RoutedEventArgs e)
        {
            if (loading || duration.SelectedIndex < 0 || display.SelectedIndex < 0 || method.SelectedIndex < 0) return;
            options.Caps = caps.IsChecked == true;
            options.Ime = ime.IsChecked == true;
            options.Duration = Options.Durations[duration.SelectedIndex];
            options.Size = Options.Sizes[Selected(sizes)];
            options.Light = colors[1].IsChecked == true;
            options.Opacity = (int)alpha.Value;
            options.Position = (Placement)Selected(positions);
            options.Screen = (DisplayTarget)display.SelectedIndex;
            options.Method = (Detection)method.SelectedIndex;
            UpdateColors(options);
            changed();
        }

        private void UpdateColors(Options o)
        {
            string[] names = { "左上角", "右上角", "屏幕中央", "左下角", "右下角" };
            Find<TextBlock>("PlaceName").Text = names[(int)o.Position];
            Find<TextBlock>("Percent").Text = o.Opacity.ToString() + "%";
            foreach (RadioButton button in positions)
            {
                button.Tag = Brush(o.Light ? "#FAFCFF" : "#1C2A3D");
                button.Foreground = Brush(o.Light ? "#1C2A3D" : "#FFFFFF");
                button.Content = o.Caps || !o.Ime ? "A" : "中";
            }
        }

        private void ReloadStartup()
        {
            try { startup.IsChecked = Startup.IsEnabled(); startup.IsEnabled = true; }
            catch { startup.IsEnabled = false; startup.ToolTip = "无法读取当前用户的启动项。"; }
        }

        internal void Open()
        {
            ReloadStartup();
            if (View.WindowState == WindowState.Minimized) View.WindowState = WindowState.Normal;
            if (!View.IsVisible) View.Show();
            View.Activate();
        }
    }
}
