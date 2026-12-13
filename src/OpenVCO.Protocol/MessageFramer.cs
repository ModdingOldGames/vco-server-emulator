using System;
using System.Collections.Generic;

namespace OpenVCO.Protocol
{
    /// <summary>
    /// Stream framing used in both directions: every 0xEE byte inside a message body is followed by 0x00,
    /// and a message ends with the two bytes EE EE. There is no length prefix.
    /// </summary>
    public static class MessageFramer
    {
        public const byte Marker = 0xEE;

        public static byte[] Frame(ReadOnlySpan<byte> body)
        {
            var framed = new List<byte>(body.Length + 8);
            foreach (byte value in body)
            {
                framed.Add(value);
                if (value == Marker) framed.Add(0);
            }
            framed.Add(Marker);
            framed.Add(Marker);
            return framed.ToArray();
        }
    }

    /// <summary>Incremental decoder for <see cref="MessageFramer"/> framing. Not thread-safe; one per connection.</summary>
    public sealed class MessageDeframer
    {
        private readonly List<byte> _buffer = new List<byte>();
        private byte _previous;

        /// <summary>Upper bound for one message body; a peer exceeding it is broken or hostile.</summary>
        public int MaxMessageSize { get; set; } = 4 * 1024 * 1024;

        public List<byte[]> Feed(ReadOnlySpan<byte> data)
        {
            var messages = new List<byte[]>();
            foreach (byte value in data)
            {
                if (value == MessageFramer.Marker && _previous == MessageFramer.Marker)
                {
                    if (_buffer.Count > 1) messages.Add(_buffer.GetRange(0, _buffer.Count - 1).ToArray());
                    _buffer.Clear();
                    _previous = 0;
                    continue;
                }
                if (!(value == 0 && _previous == MessageFramer.Marker)) _buffer.Add(value);
                _previous = value;
                if (_buffer.Count > MaxMessageSize)
                    throw new InvalidOperationException($"framed message exceeds {MaxMessageSize} bytes");
            }
            return messages;
        }
    }
}
