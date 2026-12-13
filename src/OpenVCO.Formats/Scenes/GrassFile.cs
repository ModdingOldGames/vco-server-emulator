using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>
    /// resource/MODELS/grass/&lt;FILENAME&gt;.grs: grass tufts baked for one hidden scene model (<c>grass=&lt;type&gt;</c>,
    /// <c>Technic=Grass</c>). Layout (0.70 EffectAction.dll, class AncGrass in MyGrass.cpp):
    /// 28-byte header ("Grss1.00", int columns, int rows, float originX, float originZ, int tuftCount), then
    /// columns*rows 28-byte <see cref="GrassCell"/> records (row-major, X fastest), then tuftCount 10-byte
    /// <see cref="GrassTuft"/> records. The file size is exactly tuftCount*10 + (columns*rows + 1)*28.
    /// The cell size is not stored: it is <c>BlockDist</c> of the grass type in ini/grass.ini (<see cref="GrassIni"/>).
    /// </summary>
    public sealed class GrassFile
    {
        public const string Magic = "Grss1.00";
        public const int HeaderSize = 28;
        public const int CellSize = 28;
        public const int TuftSize = 10;
        /// <summary>A tuft offset inside its cell is a 6-bit value: offset = byte * BlockDist / 64.</summary>
        public const int SubCellSteps = 64;

        public int Columns { get; set; }
        public int Rows { get; set; }
        /// <summary>World X of the cell grid's corner (column 0 starts here).</summary>
        public float OriginX { get; set; }
        /// <summary>World Z of the cell grid's corner (row 0 starts here).</summary>
        public float OriginZ { get; set; }
        /// <summary>Number of tufts (header field; equals <see cref="Tufts"/>.Length).</summary>
        public int Count { get; set; }
        /// <summary>Everything after the header (cells then tufts), kept for compatibility.</summary>
        public byte[] Body { get; set; } = Array.Empty<byte>();

        /// <summary>columns*rows cells, index = row*Columns + column.</summary>
        public GrassCell[] Cells { get; set; } = Array.Empty<GrassCell>();
        /// <summary>All tufts, grouped by cell (cell i owns Tufts[FirstTuft .. FirstTuft+Count)).</summary>
        public GrassTuft[] Tufts { get; set; } = Array.Empty<GrassTuft>();

        public GrassCell GetCell(int column, int row) => Cells[row * Columns + column];

        /// <summary>World-space centre of a cell's ground square (Y not included).</summary>
        public Vector2 CellCenter(int column, int row, float blockDist) =>
            new Vector2(OriginX + (column + 0.5f) * blockDist, OriginZ + (row + 0.5f) * blockDist);

        /// <summary>World position of a tuft's root (bottom centre of its quad): X/Z from its cell and 1/64 sub-cell offset, Y stored.</summary>
        public Vector3 TuftPosition(in GrassTuft tuft, float blockDist) =>
            new Vector3(OriginX + (tuft.Column + tuft.OffsetX / (float)SubCellSteps) * blockDist, tuft.Y,
                        OriginZ + (tuft.Row + tuft.OffsetZ / (float)SubCellSteps) * blockDist);

        /// <summary>Enumerates every tuft with its world root position.</summary>
        public IEnumerable<(GrassTuft Tuft, Vector3 Position)> Positions(float blockDist)
        {
            for (int i = 0; i < Tufts.Length; i++) yield return (Tufts[i], TuftPosition(Tufts[i], blockDist));
        }

        /// <summary>The path the client loads for a scene model: "MODELS/grass/&lt;FILENAME&gt;.grs" (FILENAME= of the MODEL section).</summary>
        /// <summary>
        /// The real vertical extent of a cell's tufts: lowest root Y and highest card top (root Y + full card height of the
        /// grass type). The file's own +24 field was meant to hold the top (the engine's grass format calls it the cell's
        /// max height) but VCO's baker wrote a tuft height step there, so cull with this instead (docs/formats.md "Grass").
        /// Null for an empty cell.
        /// </summary>
        public (float MinY, float MaxY)? CellExtent(in GrassCell cell, GrassType type)
        {
            if (cell.Count <= 0) return null;
            float min = float.MaxValue, max = float.MinValue;
            int end = System.Math.Min(Tufts.Length, cell.FirstTuft + cell.Count);
            for (int i = cell.FirstTuft; i < end; i++)
            {
                var tuft = Tufts[i];
                if (tuft.Y < min) min = tuft.Y;
                float top = tuft.Y + tuft.Height(type);
                if (top > max) max = top;
            }
            return min <= max ? (min, max) : ((float, float)?)null;
        }

        public static string RelativePathFor(string modelFileName) => "MODELS/grass/" + modelFileName + ".grs";

        public static GrassFile Load(string path) => Read(File.ReadAllBytes(path));

        public static GrassFile Read(byte[] data)
        {
            if (data.Length < HeaderSize || Encoding.ASCII.GetString(data, 0, 8) != Magic)
                throw new FormatException("Not a GRS file.");
            var c = new BinaryCursor(data, 8);
            var grass = new GrassFile
            {
                Columns = c.ReadInt32(),
                Rows = c.ReadInt32(),
                OriginX = c.ReadSingle(),
                OriginZ = c.ReadSingle(),
                Count = c.ReadInt32(),
            };
            grass.Body = new byte[c.Remaining];
            Array.Copy(data, HeaderSize, grass.Body, 0, grass.Body.Length);
            // The client accepts 1..100000 columns/rows and checks the exact size.
            if (grass.Columns <= 0 || grass.Columns > 100000 || grass.Rows <= 0 || grass.Rows > 100000 || grass.Count < 0)
                throw new FormatException($"Bad GRS grid {grass.Columns}x{grass.Rows}, {grass.Count} tufts.");
            long cellCount = (long)grass.Columns * grass.Rows;
            long expected = grass.Count * (long)TuftSize + (cellCount + 1) * CellSize;
            if (data.Length != expected)
                throw new FormatException($"GRS size {data.Length} != {expected} ({grass.Columns}x{grass.Rows} cells, {grass.Count} tufts).");

            var cells = new GrassCell[cellCount];
            var tufts = new GrassTuft[grass.Count];
            int tuftBase = HeaderSize + (int)cellCount * CellSize;
            int next = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                int at = HeaderSize + i * CellSize;
                var span = new ReadOnlySpan<byte>(data, at, CellSize);
                var cell = new GrassCell(i % grass.Columns, i / grass.Columns,
                    BinaryCursor.Int32At(span, 0), BinaryCursor.Int32At(span, 4), BinaryCursor.Int32At(span, 8),
                    BinaryCursor.Int32At(span, 12), BinaryCursor.Int32At(span, 16),
                    BinaryCursor.SingleAt(span, 20), BinaryCursor.SingleAt(span, 24));
                // The client rejects a file whose cells are not consecutive runs ("incorrect file data -> minimap").
                if (cell.FirstTuft != next || cell.Count < 0 || next + cell.Count > grass.Count)
                    throw new FormatException($"GRS cell {i} starts at tuft {cell.FirstTuft}, expected {next}.");
                for (int k = 0; k < cell.Count; k++)
                {
                    int t = cell.FirstTuft + k;
                    var ts = new ReadOnlySpan<byte>(data, tuftBase + t * TuftSize, TuftSize);
                    tufts[t] = new GrassTuft(cell.Column, cell.Row, k, ts[0], ts[1], ts[2], ts[3], BinaryCursor.SingleAt(ts, 4), ts[8], ts[9]);
                }
                next += cell.Count;
                cells[i] = cell;
            }
            grass.Cells = cells;
            grass.Tufts = tufts;
            return grass;
        }
    }

    /// <summary>One 28-byte cell record.</summary>
    public readonly struct GrassCell
    {
        public GrassCell(int column, int row, int firstTuft, int count, int lod1Count, int lod2Count, int lod3Count, float minY, float boundsTop)
        {
            Column = column; Row = row; FirstTuft = firstTuft; Count = count;
            Lod1Count = lod1Count; Lod2Count = lod2Count; Lod3Count = lod3Count;
            MinY = minY; BoundsTop = boundsTop;
        }

        public int Column { get; }
        public int Row { get; }
        /// <summary>+0: index of the cell's first tuft (running sum of the counts before it).</summary>
        public int FirstTuft { get; }
        /// <summary>+4: tufts drawn at LOD 0 (all of the cell's tufts, 0..18).</summary>
        public int Count { get; }
        /// <summary>+8, +12, +16: tufts drawn at LOD 1..3; always Count&gt;&gt;1, Count&gt;&gt;2, Count&gt;&gt;3 (the first n tufts of the cell).</summary>
        public int Lod1Count { get; }
        public int Lod2Count { get; }
        public int Lod3Count { get; }
        /// <summary>+20: lowest tuft Y in the cell. Empty cells hold the ray-cast top (model bbox top + 10) here.</summary>
        public float MinY { get; }
        /// <summary>
        /// +24: meant as the top of the cell's culling box, but the generator stores the height step (0..15) of a tuft,
        /// not a world Y (original bug; values are whole numbers). Empty cells hold the ray-cast bottom (bbox bottom - 10).
        /// Do not use it as a bound; use MinY + GrassMaxHigh.
        /// </summary>
        public float BoundsTop { get; }

        public bool IsEmpty => Count == 0;

        /// <summary>Tufts drawn at LOD level 0..3 (Count, Lod1Count, Lod2Count, Lod3Count) and 0 for level 4 (beyond LOD 3).</summary>
        public int CountAtLod(int lod) => lod switch { 0 => Count, 1 => Lod1Count, 2 => Lod2Count, 3 => Lod3Count, _ => 0 };
    }

    /// <summary>One 10-byte tuft record (one textured quad).</summary>
    public readonly struct GrassTuft
    {
        public GrassTuft(int column, int row, int indexInCell, byte offsetX, byte offsetZ, byte size, byte frame, float y, byte rotation, byte reserved)
        {
            Column = column; Row = row; IndexInCell = indexInCell; OffsetX = offsetX; OffsetZ = offsetZ;
            Size = size; Frame = frame; Y = y; Rotation = rotation; Reserved = reserved;
        }

        public int Column { get; }
        public int Row { get; }
        /// <summary>Position in its cell's run; LOD keeps the first <see cref="GrassCell.CountAtLod"/> tufts.</summary>
        public int IndexInCell { get; }
        /// <summary>+0: X offset inside the cell in 1/64 of BlockDist (0..63).</summary>
        public byte OffsetX { get; }
        /// <summary>+1: Z offset inside the cell in 1/64 of BlockDist (0..63).</summary>
        public byte OffsetZ { get; }
        /// <summary>+2: low nibble = width step, high nibble = height step (0..15 each).</summary>
        public byte Size { get; }
        /// <summary>+3: atlas frame selector (column = Frame &amp; (cols-1), row = (Frame / rows) &amp; (rows-1)).</summary>
        public byte Frame { get; }
        /// <summary>+4: world Y of the ground under the tuft (ray hit on the grass model).</summary>
        public float Y { get; }
        /// <summary>+8: yaw in 1/255 turns (yaw = Rotation / 255 * 2pi radians).</summary>
        public byte Rotation { get; }
        /// <summary>+9: always 0.</summary>
        public byte Reserved { get; }

        public int WidthStep => Size & 0x0F;
        public int HeightStep => Size >> 4;

        /// <summary>Half the quad width: (0.8 + WidthStep * 0.2/15) * GrassMaxWidth, i.e. 0.8..1.0 x GrassMaxWidth.</summary>
        public float HalfWidth(GrassType type) => (0.8f + WidthStep * 0.0133333337f) * type.MaxWidth;

        /// <summary>Quad height before the LOD shrink: (0.7 + HeightStep * 0.02) * GrassMaxHigh, i.e. 0.7..1.0 x GrassMaxHigh.</summary>
        public float Height(GrassType type) => (0.7f + HeightStep * 0.02f) * type.MaxHeight;

        /// <summary>Stored yaw in radians (the client adds asin(lean ratio) at draw time, see docs).</summary>
        public float YawRadians => Rotation * (1f / 255f) * 6.28318548f;

        /// <summary>Atlas cell (column, row) of this tuft for a type's frame grid.</summary>
        public (int Column, int Row) FrameCell(GrassType type) =>
            (Frame & (type.FrameColumns - 1), (Frame / type.FrameRows) & (type.FrameRows - 1));

        /// <summary>
        /// D3D texture rectangle (u0, v0 = top-left; v grows downwards). Bottom vertices use v0 + 1/rows, top vertices v0.
        /// </summary>
        public (float U0, float V0, float U1, float V1) FrameUV(GrassType type)
        {
            var (col, row) = FrameCell(type);
            float du = 1f / type.FrameColumns, dv = 1f / type.FrameRows;
            return (col * du, row * dv, col * du + du, row * dv + dv);
        }
    }
}
