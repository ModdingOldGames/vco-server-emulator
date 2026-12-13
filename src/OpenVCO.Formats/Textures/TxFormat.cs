namespace OpenVCO.Formats.Textures
{
    /// <summary>Pixel format field of a .tx file. Values are Direct3D 8 D3DFORMAT codes (FourCC for DXTn).</summary>
    public enum TxFormat : uint
    {
        Unknown = 0,
        /// <summary>D3DFMT_A8R8G8B8 (21): 32 bpp, bytes B,G,R,A.</summary>
        A8R8G8B8 = 21,
        /// <summary>D3DFMT_X8R8G8B8 (22): 32 bpp, bytes B,G,R,X.</summary>
        X8R8G8B8 = 22,
        /// <summary>D3DFMT_R5G6B5 (23): 16 bpp.</summary>
        R5G6B5 = 23,
        /// <summary>D3DFMT_A1R5G5B5 (25): 16 bpp.</summary>
        A1R5G5B5 = 25,
        /// <summary>D3DFMT_A4R4G4B4 (26): 16 bpp.</summary>
        A4R4G4B4 = 26,
        /// <summary>D3DFMT_P8 (41): 8-bit palette index; the 256-entry palette follows the header (flag 0x1).</summary>
        P8 = 41,
        /// <summary>D3DFMT_L8 (50): 8-bit luminance.</summary>
        L8 = 50,
        /// <summary>D3DFMT_V8U8 (60): signed 8:8 bump (du, dv).</summary>
        V8U8 = 60,
        /// <summary>D3DFMT_L6V5U5 (61): signed 5:5 bump + 6-bit luminance.</summary>
        L6V5U5 = 61,
        Dxt1 = 0x31545844,
        Dxt2 = 0x32545844,
        Dxt3 = 0x33545844,
        Dxt4 = 0x34545844,
        Dxt5 = 0x35545844,
    }

    public static class TxFormatInfo
    {
        public static bool IsBlockCompressed(TxFormat format) =>
            format == TxFormat.Dxt1 || format == TxFormat.Dxt2 || format == TxFormat.Dxt3 || format == TxFormat.Dxt4 || format == TxFormat.Dxt5;

        /// <summary>Bytes per 4x4 block (DXTn) or per pixel (uncompressed); 0 when unknown.</summary>
        public static int UnitSize(TxFormat format)
        {
            switch (format)
            {
                case TxFormat.Dxt1: return 8;
                case TxFormat.Dxt2:
                case TxFormat.Dxt3:
                case TxFormat.Dxt4:
                case TxFormat.Dxt5: return 16;
                case TxFormat.A8R8G8B8:
                case TxFormat.X8R8G8B8: return 4;
                case TxFormat.R5G6B5:
                case TxFormat.A1R5G5B5:
                case TxFormat.A4R4G4B4:
                case TxFormat.V8U8:
                case TxFormat.L6V5U5: return 2;
                case TxFormat.P8:
                case TxFormat.L8: return 1;
                default: return 0;
            }
        }

        public static bool IsKnown(TxFormat format) => UnitSize(format) != 0;

        /// <summary>Byte size of one mip level of the given dimensions.</summary>
        public static int LevelSize(TxFormat format, int width, int height)
        {
            width = width < 1 ? 1 : width;
            height = height < 1 ? 1 : height;
            int unit = UnitSize(format);
            if (IsBlockCompressed(format)) return ((width + 3) / 4) * ((height + 3) / 4) * unit;
            return width * height * unit;
        }

        public static bool HasAlpha(TxFormat format) =>
            format != TxFormat.X8R8G8B8 && format != TxFormat.R5G6B5 && format != TxFormat.Unknown
            && format != TxFormat.L8 && format != TxFormat.V8U8 && format != TxFormat.L6V5U5 && format != TxFormat.P8;
    }
}
