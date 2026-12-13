using System;
using System.Buffers.Binary;
using System.Numerics;

namespace OpenVCO.Formats.IO
{
    /// <summary>Little-endian forward reader over a byte array. Throws <see cref="FormatException"/> on truncation.</summary>
    public sealed class BinaryCursor
    {
        private readonly byte[] _data;

        public BinaryCursor(byte[] data, int position = 0)
        {
            _data = data ?? throw new ArgumentNullException(nameof(data));
            Position = position;
        }

        public byte[] Data => _data;
        public int Position { get; set; }
        public int Length => _data.Length;
        public int Remaining => _data.Length - Position;

        public void Require(int count, string what)
        {
            if (count < 0 || Position < 0 || count > _data.Length - Position)
                throw new FormatException($"Truncated data reading {what}: need {count} bytes at 0x{Position:X}, have {Math.Max(0, _data.Length - Position)}.");
        }

        public ReadOnlySpan<byte> Span(int count, string what = "bytes")
        {
            Require(count, what);
            var span = new ReadOnlySpan<byte>(_data, Position, count);
            Position += count;
            return span;
        }

        public byte[] ReadBytes(int count, string what = "bytes") => Span(count, what).ToArray();

        public void Skip(int count, string what = "bytes")
        {
            Require(count, what);
            Position += count;
        }

        public byte ReadByte() => Span(1, "byte")[0];
        public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Span(2, "uint16"));
        public short ReadInt16() => BinaryPrimitives.ReadInt16LittleEndian(Span(2, "int16"));
        public int ReadInt32() => BinaryPrimitives.ReadInt32LittleEndian(Span(4, "int32"));
        public uint ReadUInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Span(4, "uint32"));
        public float ReadSingle() => BitConverter.Int32BitsToSingle(ReadInt32());
        public Vector2 ReadVector2() => new Vector2(ReadSingle(), ReadSingle());
        public Vector3 ReadVector3() => new Vector3(ReadSingle(), ReadSingle(), ReadSingle());
        public Quaternion ReadQuaternion() => new Quaternion(ReadSingle(), ReadSingle(), ReadSingle(), ReadSingle());

        /// <summary>Reads a non-negative count, rejecting absurd values.</summary>
        public int ReadCount(string what, int max = 1 << 26)
        {
            int value = ReadInt32();
            if (value < 0 || value > max)
                throw new FormatException($"Invalid {what} count {value} at 0x{Position - 4:X}.");
            return value;
        }

        public static int Int32At(ReadOnlySpan<byte> span, int offset) => BinaryPrimitives.ReadInt32LittleEndian(span.Slice(offset, 4));
        public static uint UInt32At(ReadOnlySpan<byte> span, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(offset, 4));
        public static float SingleAt(ReadOnlySpan<byte> span, int offset) => BitConverter.Int32BitsToSingle(Int32At(span, offset));
        public static Vector3 Vector3At(ReadOnlySpan<byte> span, int offset) => new Vector3(SingleAt(span, offset), SingleAt(span, offset + 4), SingleAt(span, offset + 8));
    }
}
