using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Misc
{
    /// <summary>One file listed in a folderinfo.dat.</summary>
    public sealed class FolderInfoEntry
    {
        public string Name { get; set; } = string.Empty;
        public uint Size { get; set; }
        /// <summary>Per-file revision used by the patcher (1 for most files, up to 14).</summary>
        public uint Version { get; set; }

        public override string ToString() => $"{Name} ({Size} bytes, v{Version})";
    }

    /// <summary>
    /// folderinfo.dat: the patcher's per-directory manifest (one in every directory of the client).
    /// 6 reserved bytes (always 0), uint32 count, then count x { uint16 nameLength, name bytes, uint32 size, uint32 version }.
    /// Only files of that directory are listed (sub-folders have their own manifest). Not needed for rendering.
    /// </summary>
    public sealed class FolderInfo
    {
        public byte[] Reserved { get; set; } = new byte[6];
        public List<FolderInfoEntry> Entries { get; } = new List<FolderInfoEntry>();

        public static FolderInfo Load(string path) => Read(File.ReadAllBytes(path));

        public static FolderInfo Read(byte[] data)
        {
            var c = new BinaryCursor(data);
            var info = new FolderInfo { Reserved = c.ReadBytes(6, "reserved") };
            uint count = c.ReadUInt32();
            if (count > 1_000_000) throw new FormatException($"Invalid folderinfo count {count}.");
            for (uint i = 0; i < count; i++)
            {
                int length = c.ReadUInt16();
                var entry = new FolderInfoEntry { Name = Latin1.GetString(c.Span(length, "name")) };
                entry.Size = c.ReadUInt32();
                entry.Version = c.ReadUInt32();
                info.Entries.Add(entry);
            }
            if (c.Remaining != 0) throw new FormatException($"{c.Remaining} trailing bytes in folderinfo.dat.");
            return info;
        }
    }
}
