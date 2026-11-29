using MechForge.Cad.Properties;
using System.Buffers.Binary;
using System.IO.Compression;
using MechForge.Core.Domain;

namespace MechForge.Cad;

/// <summary>
/// Dependency-free PNG rasterizer generating a clean technical shaded preview thumbnail
/// of the stepped shaft (stored in CadFiles.PreviewImagePng and displayed in WPF).
/// </summary>
internal static class ShaftPngRenderer
{
    public static byte[] RenderThumbnailPng(ShaftPart shaft, int width = 360, int height = 180)
    {
        // RGBA buffer
        byte[] pixels = new byte[width * height * 4];

        // Fill soft slate background (#F8FAFC)
        FillRect(pixels, width, height, 0, 0, width, height, 248, 250, 252, 255);

        // Subtle engineering grid
        for (int gx = 0; gx < width; gx += 20)
            FillRect(pixels, width, height, gx, 0, 1, height, 232, 238, 245, 255);
        for (int gy = 0; gy < height; gy += 20)
            FillRect(pixels, width, height, 0, gy, width, 1, 232, 238, 245, 255);

        if (shaft.Steps.Count > 0)
        {
            double totalL = Math.Max(1.0, shaft.TotalLengthMm);
            double maxD = Math.Max(1.0, shaft.MaxDiameterMm);

            double marginX = 28.0;
            double marginY = 26.0;
            double scaleX = (width - 2 * marginX) / totalL;
            double scaleY = (height - 2 * marginY) / maxD;

            double curX = marginX;
            int centerY = height / 2;

            foreach (var step in shaft.Steps)
            {
                int x0 = (int)Math.Round(curX);
                int w = Math.Max(4, (int)Math.Round(step.LengthMm * scaleX));
                int h = Math.Max(8, (int)Math.Round(step.DiameterMm * scaleY));
                int y0 = centerY - h / 2;

                // Cylindrical metallic shading gradient across height
                for (int dy = 0; dy < h; dy++)
                {
                    double norm = (double)dy / Math.Max(1, h - 1); // 0..1
                    double highlight = Math.Sin(norm * Math.PI);     // brightest near middle-top
                    byte r = (byte)(120 + 95 * highlight);
                    byte g = (byte)(145 + 90 * highlight);
                    byte b = (byte)(175 + 75 * highlight);
                    FillRect(pixels, width, height, x0, y0 + dy, w, 1, r, g, b, 255);
                }

                // Step outline
                DrawRectOutline(pixels, width, height, x0, y0, w, h, 30, 41, 59, 255);

                // Keyways on this step
                foreach (var kw in step.Keyways)
                {
                    int kx = x0 + (int)Math.Round(kw.OffsetFromStepStartMm * scaleX);
                    int kwW = Math.Max(4, (int)Math.Round(kw.LengthMm * scaleX));
                    int kwH = Math.Max(4, (int)Math.Round(kw.WidthMm * scaleY * 0.75));
                    int ky = centerY - kwH / 2;
                    FillRect(pixels, width, height, kx, ky, kwW, kwH, 51, 65, 85, 255);
                    DrawRectOutline(pixels, width, height, kx, ky, kwW, kwH, 15, 23, 42, 255);
                }

                curX += w;
            }

            // Red dashed centerline
            for (int cx = 12; cx < width - 12; cx += 8)
                FillRect(pixels, width, height, cx, centerY, 4, 1, 220, 38, 38, 220);
        }

        return EncodePng(pixels, width, height);
    }

    private static void FillRect(byte[] buf, int imgW, int imgH, int x, int y, int w, int h, byte r, byte g, byte b, byte a)
    {
        int x1 = Math.Clamp(x, 0, imgW);
        int y1 = Math.Clamp(y, 0, imgH);
        int x2 = Math.Clamp(x + w, 0, imgW);
        int y2 = Math.Clamp(y + h, 0, imgH);

        for (int py = y1; py < y2; py++)
        {
            int row = py * imgW * 4;
            for (int px = x1; px < x2; px++)
            {
                int idx = row + px * 4;
                buf[idx] = r;
                buf[idx + 1] = g;
                buf[idx + 2] = b;
                buf[idx + 3] = a;
            }
        }
    }

    private static void DrawRectOutline(byte[] buf, int imgW, int imgH, int x, int y, int w, int h, byte r, byte g, byte b, byte a)
    {
        FillRect(buf, imgW, imgH, x, y, w, 1, r, g, b, a);
        FillRect(buf, imgW, imgH, x, y + h - 1, w, 1, r, g, b, a);
        FillRect(buf, imgW, imgH, x, y, 1, h, r, g, b, a);
        FillRect(buf, imgW, imgH, x + w - 1, y, 1, h, r, g, b, a);
    }

    private static byte[] EncodePng(byte[] rgba, int width, int height)
    {
        using var ms = new MemoryStream();
        // PNG Signature
        ms.Write([137, 80, 78, 71, 13, 10, 26, 10]);

        // IHDR
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4, 4), height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // RGBA
        WriteChunk(ms, Resources.PngChunk_Ihdr, ihdr);

        // Raw scanlines with filter byte 0
        byte[] raw = new byte[height * (1 + width * 4)];
        for (int y = 0; y < height; y++)
        {
            raw[y * (1 + width * 4)] = 0;
            Buffer.BlockCopy(rgba, y * width * 4, raw, y * (1 + width * 4) + 1, width * 4);
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(raw, 0, raw.Length);
        }
        WriteChunk(ms, Resources.PngChunk_Idat, compressed.ToArray());
        WriteChunk(ms, Resources.PngChunk_Iend, []);

        return ms.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> lenBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lenBytes, data.Length);
        stream.Write(lenBytes);

        byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);

        uint crc = Crc32(typeBytes, data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        stream.Write(crcBytes);
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (byte b in type)
            crc = UpdateCrc(crc, b);
        foreach (byte b in data)
            crc = UpdateCrc(crc, b);
        return crc ^ 0xFFFFFFFF;
    }

    private static uint UpdateCrc(uint crc, byte b)
    {
        uint c = crc ^ b;
        for (int k = 0; k < 8; k++)
            c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }
}
