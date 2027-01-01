using System;
using System.IO;
using System.Text;

namespace Hp2.Packages
{
    public sealed class PackageExport
    {
        public string Name { get; internal set; }
        public int ClassIndex, SuperIndex, OuterIndex, SerialSize, SerialOffset;
        public uint Flags;
    }

    public sealed class PackageImport
    {
        public string Name, ClassPackage, ClassName;
        public int OuterIndex;
    }

    public sealed class UnrealPackage
    {
        public string Path { get; private set; }
        public ushort Version { get; private set; }
        public ushort Licensee { get; private set; }
        public string[] Names { get; private set; }
        public PackageExport[] Exports { get; private set; }
        public PackageImport[] Imports { get; private set; }

        public static int Compact(BinaryReader reader)
        {
            int first = reader.ReadByte();
            long value = first & 63;
            bool more = (first & 64) != 0;
            for (int shift = 6; more; shift += 7)
            {
                if (shift > 27) throw new InvalidDataException("Invalid compact index");
                int next = reader.ReadByte();
                value |= (long)(next & 127) << shift;
                more = (next & 128) != 0;
            }
            return checked((int)((first & 128) == 0 ? value : -value));
        }

        private static int Table(BinaryReader reader, out int offset, int minBytes)
        {
            int count = reader.ReadInt32();
            offset = reader.ReadInt32();
            if (count < 0 || offset < 0 || offset > reader.BaseStream.Length ||
                (long)count * minBytes > reader.BaseStream.Length - offset)
                throw new InvalidDataException("Invalid package table");
            return count;
        }

        internal byte[] Fingerprint()
        {
            using var hash=System.Security.Cryptography.SHA256.Create();
            if(snapshot!=null) return hash.ComputeHash(snapshot);
            using var file=File.OpenRead(Path);
            return hash.ComputeHash(file);
        }

        private byte[] snapshot;
        private long modified;
        private static readonly UnrealPackage[] recent = new UnrealPackage[2];

        public static UnrealPackage Open(string path)
        {
            if (!File.Exists(path)) path = FindFile(path) ?? path;
            var file = new FileInfo(path);
            if (!file.Extension.Equals(".unr", StringComparison.OrdinalIgnoreCase) ||
                !file.Exists || file.Length > 24 * 1024 * 1024)
                return Parse(file.FullName, null);
            long ticks = file.LastWriteTimeUtc.Ticks;
            lock (recent)
            {
                for (int i = 0; i < recent.Length; i++)
                {
                    var hit = recent[i];
                    if (hit == null || hit.Path != file.FullName || hit.modified != ticks ||
                        hit.snapshot.Length != file.Length) continue;
                    recent[i] = recent[0];
                    return recent[0] = hit;
                }
            }
            // Never hold the cache lock during disk IO or deserialization.
            var map = Parse(file.FullName, File.ReadAllBytes(file.FullName));
            map.modified = ticks;
            lock (recent)
            {
                recent[1] = recent[0];
                recent[0] = map;
            }
            return map;
        }

        private static UnrealPackage Parse(string path, byte[] bytes)
        {
            var p = new UnrealPackage { Path = path, snapshot = bytes };
            using (var reader = new BinaryReader(bytes == null ? (Stream)File.OpenRead(path) : new MemoryStream(bytes, false)))
            {
                if (reader.ReadUInt32() != 0x9E2A83C1) throw new InvalidDataException("Invalid package tag");
                p.Version = reader.ReadUInt16();
                p.Licensee = reader.ReadUInt16();
                reader.ReadUInt32();
                int names, exports, imports;
                p.Names = new string[Table(reader, out names, 5)];
                p.Exports = new PackageExport[Table(reader, out exports, 12)];
                p.Imports = new PackageImport[Table(reader, out imports, 7)];
                reader.BaseStream.Position = names;
                for (int i = 0; i < p.Names.Length; i++)
                {
                    p.Names[i] = ReadName(reader, p.Version);
                    reader.ReadUInt32();
                }
                reader.BaseStream.Position = imports;
                for (int i = 0; i < p.Imports.Length; i++)
                    p.Imports[i] = new PackageImport {
                        ClassPackage = p.ReadNameRef(reader), ClassName = p.ReadNameRef(reader),
                        OuterIndex = reader.ReadInt32(), Name = p.ReadNameRef(reader)
                    };
                reader.BaseStream.Position = exports;
                for (int i = 0; i < p.Exports.Length; i++)
                {
                    var e = new PackageExport {
                        ClassIndex = Compact(reader), SuperIndex = Compact(reader), OuterIndex = reader.ReadInt32(),
                        Name = p.ReadNameRef(reader), Flags = reader.ReadUInt32(), SerialSize = Compact(reader)
                    };
                    if (e.SerialSize != 0) e.SerialOffset = Compact(reader);
                    if (e.SerialSize < 0 || e.SerialOffset < 0 || (long)e.SerialOffset + e.SerialSize > reader.BaseStream.Length)
                        throw new InvalidDataException("Invalid export bounds");
                    p.Exports[i] = e;
                }
            }
            return p;
        }

        internal static string FindFile(string path)
        {
            // Unreal references use Windows filename rules. Return the spelling stored on disk on every platform.
            path = System.IO.Path.GetFullPath(path);
            string directory = System.IO.Path.GetDirectoryName(path);
            string name = System.IO.Path.GetFileName(path);
            if (!Directory.Exists(directory)) return null;
            string fallback = null;
            foreach (string file in Directory.EnumerateFiles(directory))
            {
                string actual = System.IO.Path.GetFileName(file);
                if (actual.Equals(name, StringComparison.Ordinal)) return file;
                if (fallback == null && actual.Equals(name, StringComparison.OrdinalIgnoreCase)) fallback = file;
            }
            return fallback;
        }

        private string ReadNameRef(BinaryReader reader)
        {
            int index = Compact(reader);
            if ((uint)index >= Names.Length) throw new InvalidDataException("Invalid name reference");
            return Names[index];
        }

        private static string ReadName(BinaryReader reader, int version)
        {
            if (version < 64)
            {
                var result = new StringBuilder();
                for (int c; (c = reader.ReadByte()) != 0;) result.Append((char)c);
                return result.ToString();
            }
            int count = Compact(reader);
            bool wide = count < 0;
            int bytes = wide ? checked(-count * 2) : count;
            if (bytes > reader.BaseStream.Length - reader.BaseStream.Position)
                throw new InvalidDataException("Invalid name length");
            var data = reader.ReadBytes(bytes);
            if (wide) return Encoding.Unicode.GetString(data).TrimEnd('\0');
            return Encoding.GetEncoding(28591).GetString(data).TrimEnd('\0');
        }

        public string ObjectName(int reference)
        {
            if (reference > 0) return Exports[reference - 1].Name;
            if (reference < 0) return Imports[-reference - 1].Name;
            return "None";
        }

        public string ClassName(PackageExport e) { return e.ClassIndex == 0 ? "Class" : ObjectName(e.ClassIndex); }

        public byte[] ReadPayload(PackageExport e)
        {
            if (snapshot != null)
            {
                if (e.SerialOffset < 0 || e.SerialSize < 0 || e.SerialOffset > snapshot.Length - e.SerialSize)
                    throw new EndOfStreamException();
                var copy = new byte[e.SerialSize];
                Buffer.BlockCopy(snapshot, e.SerialOffset, copy, 0, copy.Length);
                return copy;
            }
            using (var reader = new BinaryReader(File.OpenRead(Path)))
            {
                reader.BaseStream.Position = e.SerialOffset;
                var data = reader.ReadBytes(e.SerialSize);
                if (data.Length != e.SerialSize) throw new EndOfStreamException();
                return data;
            }
        }
    }
}
