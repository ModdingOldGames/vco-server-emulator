using System;
using System.Buffers.Binary;
using System.IO;

namespace OpenVCO.Protocol
{
    /// <summary>Little-endian builder for one message body. The first two bytes are the message id.</summary>
    public sealed class PacketWriter
    {
        private readonly MemoryStream _stream = new MemoryStream();

        public PacketWriter()
        {
        }

        public PacketWriter(ServerMsg id) => WriteUInt16((ushort)id);

        public PacketWriter(ClientMsg id) => WriteUInt16((ushort)id);

        public int Length => (int)_stream.Length;

        public PacketWriter WriteByte(byte value)
        {
            _stream.WriteByte(value);
            return this;
        }

        public PacketWriter WriteUInt16(ushort value)
        {
            Span<byte> buffer = stackalloc byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
            _stream.Write(buffer);
            return this;
        }

        public PacketWriter WriteInt16(short value) => WriteUInt16(unchecked((ushort)value));

        public PacketWriter WriteUInt32(uint value)
        {
            Span<byte> buffer = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
            _stream.Write(buffer);
            return this;
        }

        public PacketWriter WriteInt32(int value) => WriteUInt32(unchecked((uint)value));

        public PacketWriter WriteSingle(float value) => WriteUInt32(unchecked((uint)BitConverter.SingleToInt32Bits(value)));

        public PacketWriter WriteBytes(ReadOnlySpan<byte> value)
        {
            _stream.Write(value);
            return this;
        }

        public PacketWriter WriteZeros(int count) => WriteBytes(new byte[count]);

        public PacketWriter WriteFixedString(string value, int size)
        {
            byte[] field = new byte[size];
            byte[] text = Latin1(value);
            Array.Copy(text, field, WireText.CutLength(text, size));
            return WriteBytes(field);
        }

        public PacketWriter WriteCString(string value) => WriteBytes(Latin1(value)).WriteByte(0);

        public PacketWriter WriteShortString(string value)
        {
            byte[] text = Latin1(value);
            int length = WireText.CutLength(text, 255);
            return WriteByte((byte)length).WriteBytes(text.AsSpan(0, length));
        }

        public PacketWriter WriteLongString(string value)
        {
            byte[] text = Latin1(value);
            return WriteUInt16((ushort)text.Length).WriteBytes(text);
        }

        public byte[] ToArray() => _stream.ToArray();

        public static byte[] Latin1(string value) => Protocol.Latin1.GetBytes(value);
    }
}
