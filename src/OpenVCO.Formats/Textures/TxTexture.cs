using System;
using System.IO;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Textures
{
    /// <summary>
    /// A decoded .tx texture (the client's resource/TEXTURES/**/*.tga.tx / *.bmp.tx, also next to models).
    /// Raw level data is exactly what Direct3D 8 would get from LockRect: DXTn blocks or packed
    /// little-endian pixels, rows top-to-bottom, no row padding. See docs/formats.md.
    /// </summary>
    /// <summary>A cube-map face (Direct3D D3DCUBEMAP_FACES order).</summary>
    public enum TxCubeFace
    {
        PositiveX = 0,
        NegativeX = 1,
        PositiveY = 2,
        NegativeY = 3,
        PositiveZ = 4,
        NegativeZ = 5,
    }

    public sealed class TxTexture
    {
        /// <summary>Flag bit 0: a 256-entry palette (4 bytes each: R, G, B, flags) follows the 24-byte header (Storm .tx rule;
        /// no shipped file uses it).</summary>
        public const uint PaletteFlag = 0x1;
        /// <summary>Flag bit 1: cube map. With face bits (10..15, DDSCAPS2-like, VCO's variant) the stored faces are the selected
        /// ones in the order +X,-X,+Y,-Y,+Z,-Z; without face bits all six faces are stored in the engine's own order
        /// +Z, +X, -Z, -X, +Y, -Y (front, right, back, left, top, bottom).</summary>
        public const uint CubeMapFlag = 0x2;
        /// <summary>Bytes of the palette block.</summary>
        public const int PaletteSize = 1024;

        /// <summary>Face order of a Storm-layout cube map (flag 0x2 without face bits).</summary>
        public static readonly TxCubeFace[] StormCubeOrder =
            { TxCubeFace.PositiveZ, TxCubeFace.PositiveX, TxCubeFace.NegativeZ, TxCubeFace.NegativeX, TxCubeFace.PositiveY, TxCubeFace.NegativeY };

        public TxTexture(uint flags, int width, int height, int mipCountField, TxFormat format, int firstLevelSize, byte[][][] faces)
        {
            Flags = flags;
            Width = width;
            Height = height;
            MipCountField = mipCountField;
            Format = format;
            FirstLevelSize = firstLevelSize;
            Faces = faces;
        }

        /// <summary>Header word 0. 0 for ordinary 2D textures; bit 1 = cube map.</summary>
        public uint Flags { get; }
        public int Width { get; }
        public int Height { get; }
        /// <summary>Header word 3 as stored (mip level count for 2D textures).</summary>
        public int MipCountField { get; }
        public TxFormat Format { get; }
        /// <summary>The int32 that follows the 20-byte header: byte size of the top level (D3D "linear size").</summary>
        public int FirstLevelSize { get; }
        /// <summary>[face][level] raw level bytes. 2D textures have one face.</summary>
        public byte[][][] Faces { get; }

        public bool IsCubeMap => (Flags & CubeMapFlag) != 0;
        public bool HasPalette => (Flags & PaletteFlag) != 0;
        /// <summary>The palette (256 x R, G, B, flags) when <see cref="HasPalette"/>, else null.</summary>
        public byte[]? Palette { get; private set; }
        /// <summary>A cube map without face bits: six faces in the engine's order (<see cref="StormCubeOrder"/>).</summary>
        public bool IsStormCubeLayout => IsCubeMap && ((Flags >> 10) & 0x3F) == 0;

        /// <summary>The cube face each stored face is (empty for 2D textures).</summary>
        public TxCubeFace[] CubeFaces
        {
            get
            {
                if (!IsCubeMap) return Array.Empty<TxCubeFace>();
                if (IsStormCubeLayout) return (TxCubeFace[])StormCubeOrder.Clone();
                var faces = new System.Collections.Generic.List<TxCubeFace>();
                for (int bit = 0; bit < 6; bit++)
                    if ((Flags & (1u << (10 + bit))) != 0) faces.Add((TxCubeFace)bit);
                return faces.ToArray();
            }
        }

        /// <summary>Index of the stored face that is the given cube face, or -1.</summary>
        public int FaceIndex(TxCubeFace face) => Array.IndexOf(CubeFaces, face);
        public int FaceCount => Faces.Length;
        public int LevelCount => Faces.Length == 0 ? 0 : Faces[0].Length;
        public bool IsBlockCompressed => TxFormatInfo.IsBlockCompressed(Format);
        public bool HasAlpha => TxFormatInfo.HasAlpha(Format);

        public int LevelWidth(int level) => Math.Max(1, Width >> level);
        public int LevelHeight(int level) => Math.Max(1, Height >> level);

        public byte[] GetLevel(int level = 0, int face = 0) => Faces[face][level];

        /// <summary>CPU-decodes one level to RGBA32 (R,G,B,A bytes, top row first).</summary>
        public byte[] DecodeRgba32(int level = 0, int face = 0) =>
            TextureDecoder.DecodeToRgba32(Format, LevelWidth(level), LevelHeight(level), Faces[face][level], Palette);

        public static TxTexture Load(string path) => Read(File.ReadAllBytes(path));

        public static TxTexture Read(Stream stream)
        {
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return Read(memory.ToArray());
        }

        public static TxTexture Read(byte[] data)
        {
            var cursor = new BinaryCursor(data);
            uint flags = cursor.ReadUInt32();
            int width = cursor.ReadInt32();
            int height = cursor.ReadInt32();
            int mipField = cursor.ReadInt32();
            var format = (TxFormat)cursor.ReadUInt32();
            int firstLevelSize = cursor.ReadInt32();
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384)
                throw new FormatException($"Invalid .tx dimensions {width}x{height}.");
            if (!TxFormatInfo.IsKnown(format))
                throw new FormatException($"Unsupported .tx pixel format 0x{(uint)format:X}.");

            byte[]? palette = (flags & PaletteFlag) != 0 ? cursor.ReadBytes(PaletteSize, "palette") : null;
            bool cube = (flags & CubeMapFlag) != 0;
            int faceCount = 1;
            if (cube)
            {
                int faceBits = (int)((flags >> 10) & 0x3F);
                faceCount = faceBits == 0 ? 6 : PopCount(faceBits);
            }

            int levels = ResolveLevelCount(format, width, height, mipField, faceCount, cursor.Remaining);
            var faces = new byte[faceCount][][];
            for (int f = 0; f < faceCount; f++)
            {
                faces[f] = new byte[levels][];
                for (int level = 0; level < levels; level++)
                {
                    int size = TxFormatInfo.LevelSize(format, Math.Max(1, width >> level), Math.Max(1, height >> level));
                    faces[f][level] = cursor.ReadBytes(size, $"face {f} level {level}");
                }
            }
            return new TxTexture(flags, width, height, mipField, format, firstLevelSize, faces) { Palette = palette };
        }

        private static int ResolveLevelCount(TxFormat format, int width, int height, int mipField, int faces, int remaining)
        {
            int maxLevels = 1;
            while ((width >> maxLevels) > 0 || (height >> maxLevels) > 0) maxLevels++;
            int preferred = Math.Max(1, Math.Min(mipField, maxLevels));
            if (faces * ChainSize(format, width, height, preferred) == remaining) return preferred;
            // Cube maps with face bits store a single level per face while word 3 holds the face count.
            for (int levels = 1; levels <= maxLevels; levels++)
                if (faces * ChainSize(format, width, height, levels) == remaining) return levels;
            if (faces * ChainSize(format, width, height, preferred) <= remaining) return preferred;
            throw new FormatException($"Truncated .tx: {remaining} data bytes for {faces} face(s) of {width}x{height} {format} with {mipField} level(s).");
        }

        private static int ChainSize(TxFormat format, int width, int height, int levels)
        {
            int total = 0;
            for (int level = 0; level < levels; level++)
                total += TxFormatInfo.LevelSize(format, Math.Max(1, width >> level), Math.Max(1, height >> level));
            return total;
        }

        private static int PopCount(int value)
        {
            int count = 0;
            for (; value != 0; value &= value - 1) count++;
            return count;
        }
    }
}
