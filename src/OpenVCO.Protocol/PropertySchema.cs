using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenVCO.Protocol
{
    /// <summary>Wire type of an object property or table column.</summary>
    public enum PropertyType : byte
    {
        U8 = 0,
        U16 = 1,
        U32 = 2,
        Float = 3,
        /// <summary>u8 length + Latin-1 bytes.</summary>
        String = 4,
        /// <summary>u16 length + Latin-1 bytes.</summary>
        LongString = 5,
    }

    public sealed class PropertyDefinition
    {
        public string Name { get; set; } = "";
        public PropertyType Type { get; set; }
    }

    public sealed record TableColumn(string Name, PropertyType Type);

    public sealed record TableDefinition(byte Id, string Name, TableColumn[] Columns);

    /// <summary>
    /// The property dictionary the server announces with <see cref="ServerMsg.PropertyTable"/> (0x09).
    /// Property values on the wire are (u16 index, value) pairs; the index refers to this list.
    /// The server builds one from data/game/properties.json; a client builds one from the 0x09 message.
    /// </summary>
    public sealed class PropertySchema
    {
        // replaced whole on Define (never mutated in place): a reader on another thread sees the old table or the new one
        private Dictionary<string, int> _index = new Dictionary<string, int>();
        private IReadOnlyList<PropertyDefinition> _definitions = Array.Empty<PropertyDefinition>();

        public IReadOnlyList<PropertyDefinition> Definitions => _definitions;

        public void Define(IReadOnlyList<PropertyDefinition> definitions)
        {
            var index = new Dictionary<string, int>(definitions.Count);
            for (int i = 0; i < definitions.Count; i++) index[definitions[i].Name] = i;
            lock (this)
            {
                _index = index;
                _definitions = definitions;
            }
        }

        public bool Has(string name) => _index.ContainsKey(name);

        public bool TryGetIndex(string name, out int index) => _index.TryGetValue(name, out index);

        public PropertyDefinition? At(int index) => index >= 0 && index < _definitions.Count ? _definitions[index] : null;

        public object? Parse(string name, string text)
        {
            if (!_index.TryGetValue(name, out int index)) return null;
            switch (_definitions[index].Type)
            {
                case PropertyType.String:
                case PropertyType.LongString:
                    return text;
                case PropertyType.Float:
                    return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : (object?)null;
                default:
                    return long.TryParse(text, out long integer) ? integer : (object?)null;
            }
        }

        /// <summary>Writes u16 count followed by (u16 index, value) pairs.</summary>
        public PacketWriter WriteValues(PacketWriter writer, IReadOnlyDictionary<string, object> values)
        {
            writer.WriteUInt16((ushort)values.Count);
            foreach (KeyValuePair<string, object> pair in values)
            {
                if (!_index.TryGetValue(pair.Key, out int index))
                    throw new InvalidOperationException($"property '{pair.Key}' is not in data\\game\\properties.json");
                writer.WriteUInt16((ushort)index);
                WriteValue(writer, _definitions[index].Type, pair.Value);
            }
            return writer;
        }

        /// <summary>Reads u16 count followed by (u16 index, value) pairs. Unknown indices stop the read (the rest cannot be sized).</summary>
        public Dictionary<string, object> ReadValues(PacketReader reader)
        {
            var values = new Dictionary<string, object>();
            int count = reader.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                int index = reader.ReadUInt16();
                PropertyDefinition? definition = At(index);
                if (definition == null)
                    throw new InvalidOperationException($"property index {index} is not in the announced property table ({_definitions.Count} entries)");
                values[definition.Name] = ReadValue(reader, definition.Type);
            }
            return values;
        }

        public static PacketWriter WriteValue(PacketWriter writer, PropertyType type, object value)
        {
            switch (type)
            {
                case PropertyType.U8:
                    writer.WriteByte(unchecked((byte)Convert.ToInt64(value, CultureInfo.InvariantCulture)));
                    break;
                case PropertyType.U16:
                    writer.WriteUInt16(unchecked((ushort)Convert.ToInt64(value, CultureInfo.InvariantCulture)));
                    break;
                case PropertyType.U32:
                    writer.WriteUInt32(unchecked((uint)Convert.ToInt64(value, CultureInfo.InvariantCulture)));
                    break;
                case PropertyType.Float:
                    writer.WriteSingle(Convert.ToSingle(value, CultureInfo.InvariantCulture));
                    break;
                case PropertyType.String:
                    writer.WriteShortString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                    break;
                default:
                    writer.WriteLongString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                    break;
            }
            return writer;
        }

        /// <summary>Integers come back as <see cref="long"/> (U32 values are unsigned), floats as <see cref="float"/>, strings as <see cref="string"/>.</summary>
        public static object ReadValue(PacketReader reader, PropertyType type)
        {
            switch (type)
            {
                case PropertyType.U8: return (long)reader.ReadByte();
                case PropertyType.U16: return (long)reader.ReadUInt16();
                case PropertyType.U32: return (long)reader.ReadUInt32();
                case PropertyType.Float: return reader.ReadSingle();
                case PropertyType.String: return reader.ReadShortString();
                case PropertyType.LongString: return reader.ReadLongString();
                default: throw new InvalidOperationException($"unknown property type {type}");
            }
        }
    }
}
