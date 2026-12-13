using System;
using System.IO;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>
    /// .col baked vertex lighting: one D3DCOLOR (uint 0xAARRGGBB, bytes B,G,R,A) per vertex of the matching GM,
    /// all vertex buffers concatenated in order; no header. Files are named &lt;model&gt;_&lt;n&gt;.COL with n = 0..4
    /// (lighting variants, selected by time of day; LIGHT_0..2 in day/night sub-folders).
    /// 0.70 ships five damaged files whose size is not a multiple of 4 (e.g. scene/011/001/SENG_3.COL, two bytes lost
    /// mid-file); they are read leniently: the trailing partial colour is dropped (see &lt;see cref="IsWholeSize"/&gt;).
    /// </summary>
    public static class ColFile
    {
        public static uint[] Load(string path) => Read(File.ReadAllBytes(path));

        /// <summary>False for a damaged file whose byte size is not a whole number of colours.</summary>
        public static bool IsWholeSize(long byteSize) => byteSize % 4 == 0;

        public static uint[] Read(byte[] data)
        {
            var colors = new uint[data.Length / 4];
            Buffer.BlockCopy(data, 0, colors, 0, colors.Length * 4);
            if (!BitConverter.IsLittleEndian)
                for (int i = 0; i < colors.Length; i++)
                    colors[i] = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(colors[i]);
            return colors;
        }
    }
}
