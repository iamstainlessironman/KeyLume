using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using Microsoft.Win32;

namespace KeyLume
{
    internal enum Placement { TopLeft, TopRight, Center, BottomLeft, BottomRight }
    internal enum DisplayTarget { ActiveWindow, Pointer, Primary }

    internal sealed class Options
    {
        internal static readonly int[] Durations = { 500, 1000, 1500, 2000, 3000, 5000, 0 };
        internal static readonly int[] Sizes = { 56, 76, 100 };
        internal bool Caps = true, Ime = true, Light = false;
        internal int Duration = 1000, Size = 76, Opacity = 95, Margin = 28;
        internal Placement Position = Placement.BottomRight;
        internal DisplayTarget Screen = DisplayTarget.ActiveWindow;
        internal Detection Method = Detection.Automatic;
        internal bool Pinned { get { return Duration == 0; } }

        internal static readonly string ConfigPath =
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "键语灯.ini");

        private static int ReadInt(Dictionary<string, string> pairs, string key, int fallback, int min, int max)
        {
            string text;
            int value;
            return pairs.TryGetValue(key, out text) && int.TryParse(text, out value) && value >= min && value <= max
                ? value : fallback;
        }

        private static T ReadEnum<T>(Dictionary<string, string> pairs, string key, T fallback) where T : struct
        {
            string text;
            T result;
            return pairs.TryGetValue(key, out text) && Enum.TryParse<T>(text, true, out result) &&
                Enum.IsDefined(typeof(T), result) ? result : fallback;
        }

        internal static Options Load(string path)
        {
            Options o = new Options();
            if (!File.Exists(path)) return o;
            var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                int equal = line.IndexOf('=');
                if (equal > 0 && !line.StartsWith("#"))
                    pairs[line.Substring(0, equal).Trim()] = line.Substring(equal + 1).Trim();
            }
            o.Caps = ReadInt(pairs, "Caps", 1, 0, 1) == 1;
            o.Ime = ReadInt(pairs, "Ime", 1, 0, 1) == 1;
            o.Light = ReadInt(pairs, "Light", 0, 0, 1) == 1;
            int ms = ReadInt(pairs, "DurationMs", o.Duration, 0, 5000);
            if (Array.IndexOf(Durations, ms) >= 0) o.Duration = ms;
            int size = ReadInt(pairs, "Size", o.Size, 56, 100);
            if (Array.IndexOf(Sizes, size) >= 0) o.Size = size;
            o.Opacity = ReadInt(pairs, "Opacity", o.Opacity, 40, 100);
            o.Margin = ReadInt(pairs, "Margin", o.Margin, 0, 100);
            o.Position = ReadEnum(pairs, "Position", o.Position);
            o.Screen = ReadEnum(pairs, "Screen", o.Screen);
            o.Method = ReadEnum(pairs, "Detection", o.Method);
            return o;
        }

        internal void Save(string path)
        {
            string[] lines = {
                "# 键语灯 / KeyLume", "Caps=" + (Caps ? 1 : 0), "Ime=" + (Ime ? 1 : 0),
                "Light=" + (Light ? 1 : 0), "DurationMs=" + Duration, "Size=" + Size,
                "Opacity=" + Opacity, "Margin=" + Margin, "Position=" + Position,
                "Screen=" + Screen, "Detection=" + Method
            };
            string temp = path + ".new";
            File.WriteAllLines(temp, lines, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }

    internal static class Startup
    {
        private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Value = "KeyLume";
        private static string Command
        {
            get { return "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --startup"; }
        }

        internal static bool IsEnabled()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Run))
                return key != null && string.Equals(key.GetValue(Value) as string, Command, StringComparison.OrdinalIgnoreCase);
        }

        internal static void Change(bool enable)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Run))
            {
                if (enable) key.SetValue(Value, Command, RegistryValueKind.String);
                else if (string.Equals(key.GetValue(Value) as string, Command, StringComparison.OrdinalIgnoreCase))
                    key.DeleteValue(Value, false);
            }
        }
    }
}
