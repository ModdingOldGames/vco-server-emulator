using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>The ground of an outdoor room (kind "trail"): one height for every corner of a square grid, in centimetres, and which of
    /// its squares nobody can stand on (cliffs, water, the land around). One line in the .room file.</summary>
    public sealed class RoomGround
    {
        /// <summary>The corner with the smallest x and z, and the side of a square (m).</summary>
        public readonly float X, Z, Step;
        /// <summary>Corners along x and along z.</summary>
        public readonly int Columns, Rows;
        private readonly short[] _height;
        private readonly bool[] _closed;

        /// <param name="height">Of every corner (m), row by row from the smallest z.</param>
        /// <param name="closed">Of every square, (columns - 1) in a row.</param>
        public RoomGround(float x, float z, float step, int columns, int rows, IReadOnlyList<float> height, IReadOnlyList<bool> closed)
        {
            X = x; Z = z; Step = step; Columns = columns; Rows = rows;
            _height = new short[columns * rows]; _closed = new bool[(columns - 1) * (rows - 1)];
            for (int i = 0; i < _height.Length; i++) _height[i] = (short)Math.Round(Math.Max(-300, Math.Min(300, height[i])) * 100);
            for (int i = 0; i < _closed.Length; i++) _closed[i] = closed[i];
        }

        private RoomGround(float x, float z, float step, int columns, int rows)
        {
            X = x; Z = z; Step = step; Columns = columns; Rows = rows;
            _height = new short[columns * rows]; _closed = new bool[(columns - 1) * (rows - 1)];
        }

        public float Corner(int column, int row) => _height[row * Columns + column] / 100f;
        public bool Closed(int column, int row) => _closed[row * (Columns - 1) + column];
        public Vector3 At(int column, int row) => new Vector3(X + column * Step, Corner(column, row), Z + row * Step);

        /// <summary>The square a point lies in; false beside the grid.</summary>
        private bool Square(float x, float z, out int c, out int r, out float u, out float v)
        {
            float fx = (x - X) / Step, fz = (z - Z) / Step;
            c = (int)Math.Floor(fx); r = (int)Math.Floor(fz);
            if (c == Columns - 1 && fx <= Columns - 1 + 1e-4f) c--;
            if (r == Rows - 1 && fz <= Rows - 1 + 1e-4f) r--;
            u = fx - c; v = fz - r;
            return c >= 0 && r >= 0 && c < Columns - 1 && r < Rows - 1;
        }

        /// <summary>The land's height, also where nobody walks; null beside the grid. Every square is cut from its (0, 0) to its (1, 1)
        /// corner, as it is drawn.</summary>
        public float? LandAt(float x, float z)
        {
            if (!Square(x, z, out int c, out int r, out float u, out float v)) return null;
            float a = Corner(c, r), b = Corner(c + 1, r), d = Corner(c, r + 1), e = Corner(c + 1, r + 1);
            return u >= v ? a + (b - a) * u + (e - b) * v : a + (d - a) * v + (e - d) * u;
        }

        /// <summary>The height where one can stand, else null.</summary>
        public float? HeightAt(float x, float z) => Square(x, z, out int c, out int r, out _, out _) && !Closed(c, r) ? LandAt(x, z) : null;

        /// <summary>The ground one can stand on, two triangles a square.</summary>
        public IEnumerable<(Vector3 A, Vector3 B, Vector3 C)> Triangles()
        {
            for (int r = 0; r < Rows - 1; r++)
                for (int c = 0; c < Columns - 1; c++)
                    if (!Closed(c, r))
                    {
                        yield return (At(c, r), At(c + 1, r + 1), At(c + 1, r));
                        yield return (At(c, r), At(c, r + 1), At(c + 1, r + 1));
                    }
        }

        /// <summary>Heights as steps from the corner before, squares as bits, packed, in letters.</summary>
        public string Pack()
        {
            var data = new byte[_height.Length * 2 + (_closed.Length + 7) / 8];
            for (int i = 0; i < _height.Length; i++)
            {
                short step = (short)(_height[i] - (i % Columns > 0 ? _height[i - 1] : i > 0 ? _height[i - Columns] : 0));
                ushort zigzag = (ushort)(step << 1 ^ step >> 15);
                data[i] = (byte)zigzag; data[_height.Length + i] = (byte)(zigzag >> 8);
            }
            for (int i = 0; i < _closed.Length; i++) if (_closed[i]) data[_height.Length * 2 + i / 8] |= (byte)(1 << i % 8);
            using var packed = new MemoryStream();
            using (var deflate = new DeflateStream(packed, CompressionLevel.Optimal, true)) deflate.Write(data, 0, data.Length);
            return Convert.ToBase64String(packed.ToArray());
        }

        public static RoomGround Unpack(float x, float z, float step, int columns, int rows, string text)
        {
            if (!(step > 0) || columns < 2 || rows < 2 || (long)columns * rows > 1000000) throw new FormatException("the ground's size");
            var g = new RoomGround(x, z, step, columns, rows);
            var data = new byte[g._height.Length * 2 + (g._closed.Length + 7) / 8];
            using var deflate = new DeflateStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            try
            {
                for (int n = 0; n < data.Length;) { int got = deflate.Read(data, n, data.Length - n); if (got == 0) throw new FormatException("the ground is cut short"); n += got; }
            }
            catch (InvalidDataException e) { throw new FormatException("the ground: " + e.Message); }
            for (int i = 0; i < g._height.Length; i++)
            {
                int zigzag = data[i] | data[g._height.Length + i] << 8;
                int step1 = zigzag >> 1 ^ -(zigzag & 1);
                g._height[i] = (short)(step1 + (i % columns > 0 ? g._height[i - 1] : i > 0 ? g._height[i - columns] : 0));
            }
            for (int i = 0; i < g._closed.Length; i++) g._closed[i] = (data[g._height.Length * 2 + i / 8] >> i % 8 & 1) != 0;
            return g;
        }
    }
}
