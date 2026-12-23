using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("键语灯")]
[assembly: AssemblyDescription("大小写和中英文输入状态指示器")]
[assembly: AssemblyProduct("键语灯 KeyLume")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace KeyLume
{
    internal sealed class Program : IDisposable
    {
        private readonly Options options;
        private readonly Indicator indicator;
        private readonly Icon icon;
        private readonly Forms.NotifyIcon tray;
        private readonly Forms.ContextMenuStrip menu;
        private readonly Forms.ToolStripMenuItem pause;
        private readonly DispatcherTimer saveTimer = new DispatcherTimer();
        private Settings settings;
        private bool warned, disposed;

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                bool startup = Array.IndexOf(args, "--startup") >= 0;
                bool first;
                using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset,
                           @"Local\KeyLume.Settings.381162C5", out first))
                {
                    if (!first) { if (!startup) signal.Set(); return 0; }
                    Forms.Application.EnableVisualStyles();
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    using (var program = new Program())
                    {
                        var wait = ThreadPool.RegisterWaitForSingleObject(signal, delegate {
                            app.Dispatcher.BeginInvoke(new Action(program.Open));
                        }, null, Timeout.Infinite, false);
                        app.SessionEnding += delegate { program.PrepareExit(); };
                        try
                        {
                            if (!startup) program.Open();
                            return app.Run();
                        }
                        finally { wait.Unregister(null); }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("键语灯运行遇到问题。\n" + ex.GetBaseException().Message,
                    "键语灯", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        private Program()
        {
            try { options = Options.Load(Options.ConfigPath); }
            catch (Exception ex)
            {
                options = new Options();
                Warn("无法读取设置，暂时采用默认值。", ex);
            }
            indicator = new Indicator(options);
            indicator.TestUpdate += delegate(string state) { if (settings != null) settings.ShowTest(state); };
            saveTimer.Interval = TimeSpan.FromMilliseconds(240);
            saveTimer.Tick += delegate { Save(); };
            menu = new Forms.ContextMenuStrip();
            menu.Font = new Font("Microsoft YaHei UI", 9.5f);
            menu.Items.Add("打开设置", null, delegate { Open(); });
            menu.Items.Add("预览效果", null, delegate { indicator.Preview(); });
            pause = new Forms.ToolStripMenuItem("暂停提示");
            pause.Click += delegate { TogglePause(); };
            menu.Items.Add(pause);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出键语灯", null, delegate { Quit(); });
            icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Icon = icon, ContextMenuStrip = menu, Visible = true };
            tray.MouseDoubleClick += delegate(object sender, Forms.MouseEventArgs e) {
                if (e.Button == Forms.MouseButtons.Left) Open();
            };
            UpdateStatus();
        }

        private void TogglePause()
        {
            indicator.Reset(!indicator.Paused, settings != null && settings.Testing);
            UpdateStatus();
        }

        private void Quit()
        {
            PrepareExit();
            Application.Current.Shutdown();
        }

        private void PrepareExit()
        {
            if (settings != null) settings.ClosingForExit = true;
            Save();
        }

        private void Open()
        {
            if (disposed) return;
            if (settings == null)
            {
                settings = new Settings(options, OptionsChanged, indicator.Preview);
                settings.TestChanged += delegate { indicator.SetTesting(settings.Testing); };
                settings.TogglePause += TogglePause;
                settings.ExitRequested += Quit;
            }
            UpdateStatus();
            settings.Open();
        }

        private void UpdateStatus()
        {
            pause.Text = indicator.Paused ? "继续提示" : "暂停提示";
            tray.Text = "键语灯  ·  " + (indicator.Paused ? "已暂停" : "双击打开设置");
            if (settings != null) settings.UpdateStatus(indicator.Paused);
        }

        private void OptionsChanged()
        {
            indicator.Reset(indicator.Paused, settings.Testing);
            UpdateStatus();
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void Save()
        {
            if (!saveTimer.IsEnabled) return;
            saveTimer.Stop();
            try { options.Save(Options.ConfigPath); warned = false; }
            catch (Exception ex)
            {
                if (!warned)
                {
                    warned = true;
                    Warn("设置仅对本次运行生效。请确认程序所在文件夹可写。", ex);
                }
            }
        }

        private static void Warn(string text, Exception ex)
        {
            MessageBox.Show(text + "\n" + ex.Message, "键语灯", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        public void Dispose()
        {
            disposed = true;
            PrepareExit();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            indicator.Dispose();
        }
    }
}
