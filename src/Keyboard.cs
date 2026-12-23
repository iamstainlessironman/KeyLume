using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace KeyLume
{
    internal enum Trigger { None, Caps, Shift }

    // Only retain the state of Caps Lock, the two Shift keys and a chord flag.
    internal sealed class KeyState
    {
        private int shifts;
        private bool chord, capsHeld;

        internal Trigger Process(int key, int scan, bool released, bool otherModifier)
        {
            if (key == 0x10 || key == 0xA0 || key == 0xA1)
            {
                int mask = key == 0xA1 || (key == 0x10 && scan == 0x36) ? 2 : 1;
                if (!released)
                {
                    if ((shifts & mask) == 0)
                    {
                        chord = shifts != 0 || otherModifier;
                        shifts |= mask;
                    }
                }
                else if ((shifts & mask) != 0)
                {
                    shifts &= ~mask;
                    if (shifts == 0 && !chord && !otherModifier) return Trigger.Shift;
                }
                return Trigger.None;
            }
            if (shifts != 0) chord = true;
            if (key == 0x14)
            {
                bool first = !capsHeld && !released;
                capsHeld = !released;
                if (first) return Trigger.Caps;
            }
            return Trigger.None;
        }
    }

    internal sealed class Keyboard : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Device
        {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Target;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Header
        {
            public uint Type, Size;
            public IntPtr Device, Param;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Packet
        {
            public Header Header;
            public ushort Scan, Flags, Reserved, Key;
            public uint Message, Extra;
        }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(Device[] devices, uint count, uint size);
        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr data, uint command, out Packet packet,
            ref uint size, uint headerSize);
        [DllImport("user32.dll")] private static extern short GetKeyState(int key);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

        internal static bool CapsOn { get { return (GetKeyState(0x14) & 1) != 0; } }
        private static bool Modified()
        {
            return GetAsyncKeyState(0x11) < 0 || GetAsyncKeyState(0x12) < 0 ||
                GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0 ||
                GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0;
        }

        private readonly HwndSource source;
        private readonly Action<Trigger> onTrigger;
        private readonly KeyState state = new KeyState();
        private readonly uint packetSize = (uint)Marshal.SizeOf(typeof(Packet));
        private readonly uint headerSize = (uint)Marshal.SizeOf(typeof(Header));

        internal Keyboard(Action<Trigger> callback)
        {
            onTrigger = callback;
            var config = new HwndSourceParameters("KeyLume.Input");
            config.ParentWindow = new IntPtr(-3); // HWND_MESSAGE
            config.WindowStyle = 0;
            config.Width = config.Height = 0;
            source = new HwndSource(config);
            source.AddHook(Receive);
            Device[] devices = { new Device { Page = 1, Usage = 6, Flags = 0x100, Target = source.Handle } };
            if (!RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf(typeof(Device))))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法接收键盘状态通知。");
        }

        private IntPtr Receive(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == 0xFF) // WM_INPUT; leave normal keyboard processing intact
            {
                Packet p;
                uint size = packetSize;
                if (GetRawInputData(l, 0x10000003, out p, ref size, headerSize) == packetSize &&
                    p.Header.Type == 1 && p.Key != 0xff)
                {
                    bool shift = p.Key == 0x10 || p.Key == 0xa0 || p.Key == 0xa1;
                    Trigger trigger = state.Process(p.Key, p.Scan, (p.Flags & 1) != 0, shift && Modified());
                    if (trigger != Trigger.None) onTrigger(trigger);
                }
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Device[] remove = { new Device { Page = 1, Usage = 6, Flags = 1 } };
            RegisterRawInputDevices(remove, 1, (uint)Marshal.SizeOf(typeof(Device)));
            source.RemoveHook(Receive);
            source.Dispose();
        }
    }
}
