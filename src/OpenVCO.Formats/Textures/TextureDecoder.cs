using System;

namespace OpenVCO.Formats.Textures
{
    /// <summary>CPU decoders from the .tx pixel formats to RGBA32 (byte order R,G,B,A; rows top-to-bottom).</summary>
    public static class TextureDecoder
    {
        public static byte[] DecodeToRgba32(TxFormat format, int width, int height, ReadOnlySpan<byte> data) =>
            DecodeToRgba32(format, width, height, data, null);

        /// <summary>As above; <paramref name="palette"/> (256 x R,G,B,flags bytes) is needed for P8. Palette entries carry no
        /// alpha (the fourth byte is a Windows PALETTEENTRY flag), so P8 decodes opaque.</summary>
        public static byte[] DecodeToRgba32(TxFormat format, int width, int height, ReadOnlySpan<byte> data, byte[]? palette)
        {
            var output = new byte[width * height * 4];
            switch (format)
            {
                case TxFormat.Dxt1:
                    DecodeBlocks(data, width, height, 8, output, BlockKind.Dxt1);
                    break;
                case TxFormat.Dxt2:
                case TxFormat.Dxt3:
                    DecodeBlocks(data, width, height, 16, output, BlockKind.Dxt3);
                    break;
                case TxFormat.Dxt4:
                case TxFormat.Dxt5:
                    DecodeBlocks(data, width, height, 16, output, BlockKind.Dxt5);
                    break;
                case TxFormat.A8R8G8B8:
                case TxFormat.X8R8G8B8:
                    for (int i = 0; i < width * height; i++)
                    {
                        output[i * 4] = data[i * 4 + 2];
                        output[i * 4 + 1] = data[i * 4 + 1];
                        output[i * 4 + 2] = data[i * 4];
                        output[i * 4 + 3] = format == TxFormat.X8R8G8B8 ? (byte)255 : data[i * 4 + 3];
                    }
                    break;
                case TxFormat.R5G6B5:
                    for (int i = 0; i < width * height; i++)
                    {
                        int v = data[i * 2] | (data[i * 2 + 1] << 8);
                        output[i * 4] = Expand5(v >> 11);
                        output[i * 4 + 1] = Expand6(v >> 5);
                        output[i * 4 + 2] = Expand5(v);
                        output[i * 4 + 3] = 255;
                    }
                    break;
                case TxFormat.A1R5G5B5:
                    for (int i = 0; i < width * height; i++)
                    {
                        int v = data[i * 2] | (data[i * 2 + 1] << 8);
                        output[i * 4] = Expand5(v >> 10);
                        output[i * 4 + 1] = Expand5(v >> 5);
                        output[i * 4 + 2] = Expand5(v);
                        output[i * 4 + 3] = (v & 0x8000) != 0 ? (byte)255 : (byte)0;
                    }
                    break;
                case TxFormat.A4R4G4B4:
                    for (int i = 0; i < width * height; i++)
                    {
                        int v = data[i * 2] | (data[i * 2 + 1] << 8);
                        output[i * 4] = (byte)(((v >> 8) & 0xF) * 17);
                        output[i * 4 + 1] = (byte)(((v >> 4) & 0xF) * 17);
                        output[i * 4 + 2] = (byte)((v & 0xF) * 17);
                        output[i * 4 + 3] = (byte)(((v >> 12) & 0xF) * 17);
                    }
                    break;
                case TxFormat.P8:
                    if (palette == null || palette.Length < 1024) throw new NotSupportedException("P8 texture without a palette.");
                    for (int i = 0; i < width * height; i++)
                    {
                        int p = data[i] * 4;
                        output[i * 4] = palette[p];
                        output[i * 4 + 1] = palette[p + 1];
                        output[i * 4 + 2] = palette[p + 2];
                        output[i * 4 + 3] = 255;
                    }
                    break;
                case TxFormat.L8:
                    for (int i = 0; i < width * height; i++)
                    {
                        output[i * 4] = output[i * 4 + 1] = output[i * 4 + 2] = data[i];
                        output[i * 4 + 3] = 255;
                    }
                    break;
                case TxFormat.V8U8:
                    // signed du (byte 0) and dv (byte 1) stored as 0..255 around 128, like a normal map
                    for (int i = 0; i < width * height; i++)
                    {
                        output[i * 4] = (byte)((sbyte)data[i * 2] + 128);
                        output[i * 4 + 1] = (byte)((sbyte)data[i * 2 + 1] + 128);
                        output[i * 4 + 2] = 255;
                        output[i * 4 + 3] = 255;
                    }
                    break;
                case TxFormat.L6V5U5:
                    for (int i = 0; i < width * height; i++)
                    {
                        int v = data[i * 2] | (data[i * 2 + 1] << 8);
                        int du = (v & 0x1F) >= 16 ? (v & 0x1F) - 32 : v & 0x1F;
                        int dv = ((v >> 5) & 0x1F) >= 16 ? ((v >> 5) & 0x1F) - 32 : (v >> 5) & 0x1F;
                        output[i * 4] = (byte)(du * 8 + 128);
                        output[i * 4 + 1] = (byte)(dv * 8 + 128);
                        output[i * 4 + 2] = 255;
                        output[i * 4 + 3] = (byte)(((v >> 10) & 0x3F) * 255 / 63);
                    }
                    break;
                default:
                    throw new NotSupportedException($"Cannot decode format {format}.");
            }
            return output;
        }

        private enum BlockKind
        {
            Dxt1,
            Dxt3,
            Dxt5,
        }

        private static byte Expand5(int v) => (byte)(((v & 0x1F) * 527 + 23) >> 6);
        private static byte Expand6(int v) => (byte)(((v & 0x3F) * 259 + 33) >> 6);

        private static void DecodeBlocks(ReadOnlySpan<byte> data, int width, int height, int blockSize, byte[] output, BlockKind kind)
        {
            int blocksX = (width + 3) / 4, blocksY = (height + 3) / 4;
            Span<byte> colors = stackalloc byte[16];
            Span<byte> alpha = stackalloc byte[16];
            Span<byte> alphaPalette = stackalloc byte[8];
            for (int by = 0; by < blocksY; by++)
            {
                for (int bx = 0; bx < blocksX; bx++)
                {
                    var block = data.Slice((by * blocksX + bx) * blockSize, blockSize);
                    var colorBlock = kind == BlockKind.Dxt1 ? block : block.Slice(8, 8);
                    int c0 = colorBlock[0] | (colorBlock[1] << 8);
                    int c1 = colorBlock[2] | (colorBlock[3] << 8);
                    colors[0] = Expand5(c0 >> 11); colors[1] = Expand6(c0 >> 5); colors[2] = Expand5(c0); colors[3] = 255;
                    colors[4] = Expand5(c1 >> 11); colors[5] = Expand6(c1 >> 5); colors[6] = Expand5(c1); colors[7] = 255;
                    if (kind != BlockKind.Dxt1 || c0 > c1)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            colors[8 + k] = (byte)((2 * colors[k] + colors[4 + k] + 1) / 3);
                            colors[12 + k] = (byte)((colors[k] + 2 * colors[4 + k] + 1) / 3);
                        }
                        colors[11] = 255;
                        colors[15] = 255;
                    }
                    else
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            colors[8 + k] = (byte)((colors[k] + colors[4 + k]) / 2);
                            colors[12 + k] = 0;
                        }
                        colors[11] = 255;
                        colors[15] = 0;
                    }

                    if (kind == BlockKind.Dxt3)
                    {
                        for (int i = 0; i < 16; i++)
                        {
                            int nibble = (block[i / 2] >> ((i & 1) * 4)) & 0xF;
                            alpha[i] = (byte)(nibble * 17);
                        }
                    }
                    else if (kind == BlockKind.Dxt5)
                    {
                        byte a0 = block[0], a1 = block[1];
                        alphaPalette[0] = a0;
                        alphaPalette[1] = a1;
                        if (a0 > a1)
                        {
                            for (int i = 1; i < 7; i++) alphaPalette[1 + i] = (byte)(((7 - i) * a0 + i * a1 + 3) / 7);
                        }
                        else
                        {
                            for (int i = 1; i < 5; i++) alphaPalette[1 + i] = (byte)(((5 - i) * a0 + i * a1 + 2) / 5);
                            alphaPalette[6] = 0;
                            alphaPalette[7] = 255;
                        }
                        ulong bits = 0;
                        for (int i = 0; i < 6; i++) bits |= (ulong)block[2 + i] << (8 * i);
                        for (int i = 0; i < 16; i++) alpha[i] = alphaPalette[(int)((bits >> (3 * i)) & 7)];
                    }

                    uint indices = (uint)(colorBlock[4] | (colorBlock[5] << 8) | (colorBlock[6] << 16) | (colorBlock[7] << 24));
                    for (int py = 0; py < 4; py++)
                    {
                        int y = by * 4 + py;
                        if (y >= height) break;
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px;
                            if (x >= width) continue;
                            int i = py * 4 + px;
                            int index = (int)((indices >> (2 * i)) & 3);
                            int o = (y * width + x) * 4;
                            output[o] = colors[index * 4];
                            output[o + 1] = colors[index * 4 + 1];
                            output[o + 2] = colors[index * 4 + 2];
                            output[o + 3] = kind == BlockKind.Dxt1 ? colors[index * 4 + 3] : alpha[i];
                        }
                    }
                }
            }
        }
    }
}
