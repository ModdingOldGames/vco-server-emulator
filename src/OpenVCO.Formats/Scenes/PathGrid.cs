using System;
using System.IO;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>
    /// resource/PATH/&lt;scene&gt;.path: coarse walkability grid. int columns, int rows, then signed int32 run lengths:
    /// a positive run of n = n open cells, a negative run = |n| blocked cells, row-major from row 0. The world frame is not
    /// stored; the server takes it from ini/window/map/&lt;scene&gt;.ini [Path] centerx/centerz/width/height
    /// (row 0 is the max-Z edge).
    /// </summary>
    public sealed class PathGrid
    {
        public int Columns { get; set; }
        public int Rows { get; set; }
        /// <summary>Row-major, true = blocked.</summary>
        public bool[] Blocked { get; set; } = Array.Empty<bool>();

        public bool IsOpen(int column, int row) =>
            column >= 0 && row >= 0 && column < Columns && row < Rows && !Blocked[row * Columns + column];

        public static PathGrid Load(string path) => Read(File.ReadAllBytes(path));

        public static PathGrid Read(byte[] data)
        {
            var c = new BinaryCursor(data);
            int columns = c.ReadInt32(), rows = c.ReadInt32();
            if (columns < 1 || rows < 1 || columns > 4096 || rows > 4096)
                throw new FormatException($"Invalid PATH size {columns}x{rows}.");
            var grid = new PathGrid { Columns = columns, Rows = rows, Blocked = new bool[columns * rows] };
            int at = 0;
            while (c.Remaining > 0)
            {
                int run = c.ReadInt32();
                long count = Math.Abs((long)run);
                if (count == 0 || at + count > grid.Blocked.Length)
                    throw new FormatException($"Invalid PATH run {run} at cell {at}.");
                for (long i = 0; i < count; i++) grid.Blocked[at++] = run < 0;
            }
            if (at != grid.Blocked.Length) throw new FormatException($"PATH covers {at} of {grid.Blocked.Length} cells.");
            return grid;
        }
    }
}
