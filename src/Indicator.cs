using System;
using System.Threading;
using System.Windows.Threading;

namespace KeyLume
{
    // Timers are idle between key events unless the user pins the indicator
    // or focuses the test box. Only the small IME queries run off the UI thread.
    internal sealed class Indicator : IDisposable
    {
        private readonly Options options;
        private readonly Overlay badge = new Overlay();
        private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        private readonly DispatcherTimer follow = new DispatcherTimer();
        private readonly DispatcherTimer afterKey = new DispatcherTimer();
        private readonly Keyboard keyboard;
        private Trigger pending;
        private int step, generation, query, latest;
        private bool presented, testing, disposed;
        internal bool Paused { get; private set; }
        internal event Action<string> TestUpdate;

        internal Indicator(Options options)
        {
            this.options = options;
            follow.Interval = TimeSpan.FromMilliseconds(450);
            follow.Tick += delegate { Refresh(); };
            afterKey.Tick += delegate { AfterKey(); };
            keyboard = new Keyboard(OnTrigger);
            Reset(false, false);
        }

        internal static string Text(bool capsEnabled, bool imeEnabled, bool caps, Language language)
        {
            string a = capsEnabled ? (caps ? "A" : "a") : "";
            return a + (imeEnabled ? (language == Language.Chinese ? "中" :
                        language == Language.English ? "英" : "?") : "");
        }

        private bool Pinned { get { return !Paused && options.Pinned && (options.Caps || options.Ime); } }

        internal void Reset(bool paused, bool test)
        {
            Paused = paused;
            generation++;
            afterKey.Stop();
            badge.Hide();
            SetTesting(test);
        }

        internal void SetTesting(bool value)
        {
            testing = value;
            follow.IsEnabled = Pinned || testing;
            if (follow.IsEnabled) Refresh();
        }

        internal void Preview()
        {
            if (Pinned) { Refresh(); return; }
            generation++;
            afterKey.Stop();
            bool bothOff = !options.Caps && !options.Ime;
            badge.Show(Text(options.Caps || bothOff, options.Ime || bothOff, true, Language.Chinese),
                options, options.Pinned ? 1800 : options.Duration, true);
        }

        private void OnTrigger(Trigger which)
        {
            if (Paused && !testing) return;
            if (!testing && !(which == Trigger.Caps ? options.Caps : options.Ime)) return;
            generation++;
            afterKey.Stop();
            step = 0;
            presented = false;
            pending = which;
            afterKey.Interval = TimeSpan.FromMilliseconds(which == Trigger.Caps ? 28 : 72);
            afterKey.Start();
        }

        private void AfterKey()
        {
            afterKey.Stop();
            step++;
            Trigger which = pending;
            if (which == Trigger.Caps)
            {
                if (testing || Pinned) Refresh();
                if (!Paused && !options.Pinned && options.Caps)
                    Present(Text(true, false, Keyboard.CapsOn, Language.Unknown));
            }
            else ReadLanguage(true, step == 3);
            if (step < (which == Trigger.Caps ? 2 : 3))
            {
                afterKey.Interval = TimeSpan.FromMilliseconds(step == 1 ? 92 : 155);
                afterKey.Start();
            }
        }

        private void Present(string text)
        {
            if (!presented || badge.Visible) badge.Show(text, options, options.Duration, !presented);
            presented = true;
        }

        private void Refresh()
        {
            if (testing || (Pinned && options.Ime)) ReadLanguage(false, true);
            else if (Pinned) badge.Show(Text(true, false, Keyboard.CapsOn, Language.Unknown), options, 0, false);
        }

        private void ReadLanguage(bool fromShift, bool final)
        {
            int expected = generation, id = ++query;
            ThreadPool.QueueUserWorkItem(delegate {
                ModeSample sample = InputMode.Read();
                dispatcher.BeginInvoke(new Action(delegate {
                    if (disposed || expected != generation || id <= latest) return;
                    latest = id;
                    Language language = sample.Interpret(options.Method);
                    if (language == Language.Unknown && !final) return;
                    bool caps = Keyboard.CapsOn;
                    if (testing && TestUpdate != null)
                        TestUpdate(Text(true, false, caps, language) + "  ·  " + Text(false, true, caps, language));
                    if (Pinned) badge.Show(Text(options.Caps, options.Ime, caps, language), options, 0, false);
                    else if (fromShift && options.Ime && !Paused && !options.Pinned &&
                        (language != Language.Unknown || !presented)) Present(Text(false, true, caps, language));
                }));
            });
        }

        public void Dispose()
        {
            disposed = true;
            afterKey.Stop();
            follow.Stop();
            keyboard.Dispose();
            badge.Dispose();
        }
    }
}
