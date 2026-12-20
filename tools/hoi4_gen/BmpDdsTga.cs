using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace DesiaHoi4Gen
{
    static class BmpDdsTga
    {
        public static byte[] ReadBmpPalette(string path, out int colorCount)
        {
            using (var fs = File.OpenRead(path))
            {
                var hdr = new byte[54];
                if (fs.Read(hdr, 0, 54) != 54) throw new InvalidDataException("Short BMP header: " + path);
                int dataOffset = BitConverter.ToInt32(hdr, 10);
                int biSize = BitConverter.ToInt32(hdr, 14);
                int palStart = 14 + biSize;
                int palBytes = Math.Max(0, dataOffset - palStart);
                var pal = new byte[1024]; // always return 256*4 BGRA entries
                // default grayscale
                for (int i = 0; i < 256; i++)
                {
                    pal[i * 4 + 0] = (byte)i;
                    pal[i * 4 + 1] = (byte)i;
                    pal[i * 4 + 2] = (byte)i;
                    pal[i * 4 + 3] = 0;
                }
                int toRead = Math.Min(palBytes, 1024);
                if (toRead > 0)
                {
                    fs.Seek(palStart, SeekOrigin.Begin);
                    var raw = new byte[toRead];
                    int read = fs.Read(raw, 0, toRead);
                    Array.Copy(raw, 0, pal, 0, read);
                }
                colorCount = Math.Min(256, palBytes / 4);
                return pal;
            }
        }

        public static void WriteBmp8(string path, int w, int h, byte[] topDownPixels, byte[] palette1024, int paletteEntries)
        {
            WriteBmp8(path, w, h, topDownPixels, palette1024, paletteEntries, paletteEntries);
        }

        public static void WriteBmp8(string path, int w, int h, byte[] topDownPixels, byte[] palette1024, int paletteEntries, int headerColorsUsed)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (paletteEntries <= 0) paletteEntries = 256;
            if (paletteEntries > 256) paletteEntries = 256;
            int stride = (w + 3) & ~3;
            int imgSize = stride * h;
            int palSize = paletteEntries * 4;
            int dataOffset = 54 + palSize;
            int fileSize = dataOffset + imgSize;

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            using (var bw = new BinaryWriter(fs))
            {
                // BITMAPFILEHEADER (14 bytes)
                bw.Write((byte)'B');
                bw.Write((byte)'M');
                bw.Write(fileSize);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write(dataOffset);
                // BITMAPINFOHEADER (40 bytes)
                bw.Write(40);
                bw.Write(w);
                bw.Write(h); // positive = bottom-up (standard BMP expected by Clausewitz)
                bw.Write((ushort)1);
                bw.Write((ushort)8);
                bw.Write(0); // BI_RGB
                bw.Write(imgSize);
                bw.Write(2835);
                bw.Write(2835);
                bw.Write(headerColorsUsed);
                bw.Write(0);
                // Palette
                bw.Write(palette1024, 0, palSize);
                // Pixels (bottom-up!)
                var pad = new byte[stride - w];
                for (int y = h - 1; y >= 0; y--)
                {
                    bw.Write(topDownPixels, y * w, w);
                    if (pad.Length > 0) bw.Write(pad);
                }
            }
        }

        public static byte[] GrayscalePalette()
        {
            var pal = new byte[1024];
            for (int i = 0; i < 256; i++)
            {
                pal[i * 4 + 0] = (byte)i;
                pal[i * 4 + 1] = (byte)i;
                pal[i * 4 + 2] = (byte)i;
                pal[i * 4 + 3] = 0;
            }
            return pal;
        }

        public static void WriteBmp24(string path, int w, int h, byte[] topDownRgb)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            int rowBytes = w * 3;
            int stride = (rowBytes + 3) & ~3;
            int imgSize = stride * h;
            int dataOffset = 54;
            int fileSize = dataOffset + imgSize;

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write((byte)'B');
                bw.Write((byte)'M');
                bw.Write(fileSize);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write(dataOffset);
                bw.Write(40);
                bw.Write(w);
                bw.Write(h); // bottom-up
                bw.Write((ushort)1);
                bw.Write((ushort)24);
                bw.Write(0);
                bw.Write(imgSize);
                bw.Write(2835);
                bw.Write(2835);
                bw.Write(0);
                bw.Write(0);

                var rowBuf = new byte[stride];
                for (int y = h - 1; y >= 0; y--)
                {
                    int src = y * w * 3;
                    for (int x = 0; x < w; x++)
                    {
                        int si = src + x * 3;
                        int di = x * 3;
                        // RGB -> BGR
                        rowBuf[di + 0] = topDownRgb[si + 2];
                        rowBuf[di + 1] = topDownRgb[si + 1];
                        rowBuf[di + 2] = topDownRgb[si + 0];
                    }
                    bw.Write(rowBuf, 0, stride);
                }
            }
        }

        public static void WriteDdsBgra32(string path, int w, int h, byte[] topDownBgra)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            using (var bw = new BinaryWriter(fs))
            {
                // Magic "DDS "
                bw.Write(0x20534444);
                // DDS_HEADER (124 bytes) - exact match with vanilla colormap_rgb_cityemissivemask_a.dds (0x100F)
                bw.Write(124); // dwSize
                bw.Write(0x1 | 0x2 | 0x4 | 0x8 | 0x1000); // CAPS | HEIGHT | WIDTH | PITCH | PIXELFORMAT (0x100F)
                bw.Write(h);
                bw.Write(w);
                bw.Write(w * 4); // dwPitchOrLinearSize
                bw.Write(0); // dwDepth
                bw.Write(1); // dwMipMapCount
                for (int i = 0; i < 11; i++) bw.Write(0); // dwReserved1
                // DDS_PIXELFORMAT (32 bytes)
                bw.Write(32); // dwSize
                bw.Write(0x41); // DDPF_RGB | DDPF_ALPHAPIXELS
                bw.Write(0); // dwFourCC
                bw.Write(32); // dwRGBBitCount
                bw.Write(0x00FF0000); // R mask
                bw.Write(0x0000FF00); // G mask
                bw.Write(0x000000FF); // B mask
                bw.Write(unchecked((int)0xFF000000)); // A mask
                // Caps
                bw.Write(0x1000); // DDSCAPS_TEXTURE
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                // Pixel data (top-down for DirectX DDS)
                bw.Write(topDownBgra, 0, w * h * 4);
            }
        }

        public static void WriteTga32(string path, int w, int h, byte[] topDownBgra)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write((byte)0); // ID length
                bw.Write((byte)0); // color map type
                bw.Write((byte)2); // uncompressed true-color
                bw.Write((ushort)0); bw.Write((ushort)0); bw.Write((byte)0); // color map spec
                bw.Write((ushort)0); bw.Write((ushort)0); // origin
                bw.Write((ushort)w);
                bw.Write((ushort)h);
                bw.Write((byte)32); // 32bpp
                bw.Write((byte)0x08); // 8 alpha bits, bottom-left origin (matches Clausewitz TGA!)
                // Write bottom-up
                int row = w * 4;
                for (int y = h - 1; y >= 0; y--)
                {
                    bw.Write(topDownBgra, y * row, row);
                }
            }
        }

        public static void WritePngRgb(string path, int w, int h, byte[] topDownRgb)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                var rect = new Rectangle(0, 0, w, h);
                var data = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                try
                {
                    var rowBuf = new byte[data.Stride];
                    for (int y = 0; y < h; y++)
                    {
                        int src = y * w * 3;
                        for (int x = 0; x < w; x++)
                        {
                            rowBuf[x * 3 + 0] = topDownRgb[src + x * 3 + 2];
                            rowBuf[x * 3 + 1] = topDownRgb[src + x * 3 + 1];
                            rowBuf[x * 3 + 2] = topDownRgb[src + x * 3 + 0];
                        }
                        Marshal.Copy(rowBuf, 0, data.Scan0 + y * data.Stride, data.Stride);
                    }
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }
    }
}
