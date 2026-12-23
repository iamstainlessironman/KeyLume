using System;
using System.IO;
using System.Drawing.Imaging;

namespace KeyLume
{
    internal static class MakeIcon
    {
        private static void Main(string[] args)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
            byte[][] images = new byte[sizes.Length][];
            using (var writer = new BinaryWriter(File.Create(args[0])))
            {
                writer.Write((short)0);
                writer.Write((short)1);
                writer.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    using (var img = Art.Logo(sizes[i]))
                    using (var buffer = new MemoryStream())
                    {
                        img.Save(buffer, ImageFormat.Png);
                        images[i] = buffer.ToArray();
                    }
                    writer.Write((byte)sizes[i]);
                    writer.Write((byte)sizes[i]);
                    writer.Write((short)0);
                    writer.Write((short)1);
                    writer.Write((short)32);
                    writer.Write(images[i].Length);
                    writer.Write(offset);
                    offset += images[i].Length;
                }
                foreach (var img in images) writer.Write(img);
            }
        }
    }
}
