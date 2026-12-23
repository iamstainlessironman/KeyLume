using System;
using System.Runtime.InteropServices;

namespace KeyLume
{
    internal enum Language { Unknown, Chinese, English }
    internal enum Detection { Automatic, Conversion, OpenStatus }

    // Open and conversion are distinct IME properties. A successful zero is
    // meaningful. Timeouts and rejected requests must stay distinguishable.
    internal struct ModeSample
    {
        internal IntPtr Target;
        internal int LangId;
        internal int? Open;
        internal int? Conversion;

        internal Language Interpret(Detection method)
        {
            if (LangId == 0) return Language.Unknown;
            if ((LangId & 0x3ff) != 4) return Language.English;
            if (method == Detection.OpenStatus && Open.HasValue)
                return Open.Value != 0 ? Language.Chinese : Language.English;
            if (method == Detection.Automatic && Open == 0) return Language.English;
            if (Conversion.HasValue)
                return (Conversion.Value & 1) != 0 ? Language.Chinese : Language.English;
            if (Open.HasValue) return Open.Value != 0 ? Language.Chinese : Language.English;
            return Language.Unknown;
        }
    }

    internal static class InputMode
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct GuiInfo
        {
            public int Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);
        [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
        [DllImport("imm32.dll")] private static extern IntPtr ImmGetDefaultIMEWnd(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr param,
            IntPtr value, uint flags, uint milliseconds, out IntPtr result);

        private static int? Query(IntPtr ime, int command)
        {
            IntPtr result;
            // WM_IME_CONTROL; SMTO_BLOCK | SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT.
            if (SendMessageTimeout(ime, 0x0283, new IntPtr(command), IntPtr.Zero,
                0x23, 40, out result) == IntPtr.Zero || result.ToInt64() < 0) return null;
            return unchecked((int)result.ToInt64());
        }

        internal static ModeSample Read()
        {
            ModeSample sample = new ModeSample();
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return sample;
            uint thread = GetWindowThreadProcessId(foreground, IntPtr.Zero);
            if (thread == 0) return sample;
            GuiInfo info = new GuiInfo();
            info.Size = Marshal.SizeOf(info);
            IntPtr target = GetGUIThreadInfo(thread, ref info) && info.Focus != IntPtr.Zero ?
                info.Focus : foreground;
            uint focusedThread = GetWindowThreadProcessId(target, IntPtr.Zero);
            if (focusedThread != 0) thread = focusedThread;
            sample.Target = target;
            sample.LangId = (int)(GetKeyboardLayout(thread).ToInt64() & 0xffff);
            if ((sample.LangId & 0x3ff) != 4) return sample;
            IntPtr ime = ImmGetDefaultIMEWnd(target);
            if (ime == IntPtr.Zero && target != foreground)
                ime = ImmGetDefaultIMEWnd(foreground);
            if (ime != IntPtr.Zero)
            {
                sample.Open = Query(ime, 5);       // IMC_GETOPENSTATUS
                sample.Conversion = Query(ime, 1); // IMC_GETCONVERSIONMODE
            }
            return sample;
        }
    }
}
