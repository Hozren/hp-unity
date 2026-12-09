using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace Hp2.Packages
{
    internal static class TaggedDefaults
    {
        private sealed class Tag
        {
            public string Name, Struct;
            public int Type, Index, Start, Size;
            public bool Flag;
        }

        private sealed class Defaults
        {
            public byte[] Data;
            public List<Tag> Tags;
        }

        private static readonly ConditionalWeakTable<PackageExport, Defaults> Cache =
            new ConditionalWeakTable<PackageExport, Defaults>();

        private static bool ValidReference(UnrealPackage p, int reference)
        {
            return reference >= -p.Imports.Length && reference <= p.Exports.Length && reference != 0;
        }

        private static int Size(BinaryReader r, int info)
        {
            switch ((info >> 4) & 7)
            {
                case 0: return 1;
                case 1: return 2;
                case 2: return 4;
                case 3: return 12;
                case 4: return 16;
                case 5: return r.ReadByte();
                case 6: return r.ReadUInt16();
                default: return r.ReadInt32();
            }
        }

        private static int ArrayIndex(BinaryReader r)
        {
            int first = r.ReadByte();
            if (first < 128) return first;
            if (first < 192) return ((first & 127) << 8) | r.ReadByte();
            return ((first & 63) << 24) | (r.ReadByte() << 16) | (r.ReadByte() << 8) | r.ReadByte();
        }

        private static bool SkipNativeText(BinaryReader r)
        {
            int chars = UnrealPackage.Compact(r);
            long length = chars < 0 ? -2L * chars : chars;
            if (length > r.BaseStream.Length - r.BaseStream.Position) return false;
            if (length == 0) return true;
            r.BaseStream.Position += length - (chars < 0 ? 2 : 1);
            return (chars < 0 ? r.ReadUInt16() : r.ReadByte()) == 0;
        }

        // UClass dependencies begin with the class itself and its superclass.
        // Both script and native classes can include additional compiler dependencies.
        private static List<Tag> ReadCandidate(UnrealPackage p, PackageExport cls, int self, BinaryReader r)
        {
            int dependencies = UnrealPackage.Compact(r);
            if (dependencies < (cls.SuperIndex == 0 ? 1 : 2) ||
                dependencies * 9L > r.BaseStream.Length - r.BaseStream.Position) return null;
            for (int i = 0; i < dependencies; i++)
            {
                int reference = UnrealPackage.Compact(r);
                if (!ValidReference(p, reference) || (i == 0 && reference != self) ||
                    (i == 1 && cls.SuperIndex != 0 && reference != cls.SuperIndex)) return null;
                if (r.ReadUInt32() > 1) return null;
                r.ReadUInt32(); // script CRC
            }
            int imports = UnrealPackage.Compact(r);
            if (imports < 1 || imports > p.Names.Length) return null;
            for (int i = 0; i < imports; i++)
                if ((uint)UnrealPackage.Compact(r) >= p.Names.Length) return null;
            if (!ValidReference(p, UnrealPackage.Compact(r)) || (uint)UnrealPackage.Compact(r) >= p.Names.Length ||
                !SkipNativeText(r)) return null;
            int categories = UnrealPackage.Compact(r);
            if (categories < 0 || categories > p.Names.Length) return null;
            for (int i = 0; i < categories; i++)
                if ((uint)UnrealPackage.Compact(r) >= p.Names.Length) return null;

            return ReadTags(p, r, requireEnd: true);
        }

        private static List<Tag> ReadTags(UnrealPackage p, BinaryReader r, bool requireEnd)
        {
            var tags = new List<Tag>();
            while (r.BaseStream.Position < r.BaseStream.Length)
            {
                int name = UnrealPackage.Compact(r);
                if ((uint)name >= p.Names.Length) return null;
                if (p.Names[name] == "None") return !requireEnd || r.BaseStream.Position == r.BaseStream.Length ? tags : null;
                int info = r.ReadByte();
                var tag = new Tag { Name = p.Names[name], Type = info & 15, Flag = (info & 128) != 0 };
                if (tag.Type == 0) return null;
                if (tag.Type == 10)
                {
                    int structName = UnrealPackage.Compact(r);
                    if ((uint)structName >= p.Names.Length) return null;
                    tag.Struct = p.Names[structName];
                }
                int size = Size(r, info);
                if (tag.Type != 3 && tag.Flag) tag.Index = ArrayIndex(r);
                tag.Size = tag.Type == 3 ? 0 : size;
                tag.Start = (int)r.BaseStream.Position;
                if (tag.Size < 0 || tag.Start + (long)tag.Size > r.BaseStream.Length) return null;
                r.BaseStream.Position += tag.Size;
                tags.Add(tag);
            }
            return null;
        }

        private static Defaults ReadInstance(UnrealPackage p, PackageExport actor)
        {
            var result = new Defaults { Data = p.ReadPayload(actor) };
            using var r = new BinaryReader(new MemoryStream(result.Data, false));
            try
            {
                if ((actor.Flags & 0x02000000) != 0)
                {
                    int node = UnrealPackage.Compact(r);
                    UnrealPackage.Compact(r);
                    r.ReadUInt64();
                    r.ReadInt32();
                    if (node != 0) UnrealPackage.Compact(r);
                }
                result.Tags = ReadTags(p, r, requireEnd: false);
            }
            catch (IOException) { }
            catch (InvalidDataException) { }
            catch (OverflowException) { }
            return result;
        }

        private static Defaults Read(UnrealPackage p, PackageExport cls)
        {
            var result = new Defaults();
            int self = Array.IndexOf(p.Exports, cls) + 1;
            if (self == 0) return result;
            if (cls.ClassIndex != 0) return ReadInstance(p, cls);
            if (p.Version != 115) return result;
            byte[] bytes = p.ReadPayload(cls);
            int signature = (self & 63) | (self >= 64 ? 64 : 0);
            using (var r = new BinaryReader(new MemoryStream(bytes, false)))
            {
                for (int i = 1; i < bytes.Length; i++)
                {
                    if (bytes[i] != signature) continue;
                    // A compact dependency count occupies at most five bytes preceding self.
                    for (int start = i - 1; start >= 0 && start >= i - 5; start--)
                    {
                        if ((bytes[start] & 128) != 0) continue;
                        try
                        {
                            r.BaseStream.Position = start;
                            int count = UnrealPackage.Compact(r);
                            if (r.BaseStream.Position != i || count < 1 ||
                                (i - start > 1 && bytes[i - 1] == 0)) continue;
                            r.BaseStream.Position = start;
                            var tags = ReadCandidate(p, cls, self, r);
                            if (tags == null) continue;
                            if (result.Tags != null) return new Defaults();
                            result.Tags = tags;
                            result.Data = bytes;
                        }
                        catch (IOException) { }
                        catch (InvalidDataException) { }
                        catch (OverflowException) { }
                    }
                }
            }
            return result;
        }

        internal static bool HasLayout(UnrealPackage p, PackageExport cls)
        {
            return cls != null && cls.ClassIndex == 0 && Cache.GetValue(cls, key => Read(p, key)).Tags != null;
        }

        private static Tag Find(UnrealPackage p, PackageExport cls, string name, int type, int index, out byte[] bytes)
        {
            bytes = null;
            if (cls == null) return null;
            var defaults = Cache.GetValue(cls, key => Read(p, key));
            if (defaults.Tags == null) return null;
            bytes = defaults.Data;
            return defaults.Tags.Find(tag => tag.Name.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                tag.Type == type && tag.Index == index);
        }

        internal static bool TryByte(UnrealPackage p, PackageExport cls, string name, ref byte value, int index = 0)
        {
            var tag = Find(p, cls, name, 1, index, out var bytes);
            if (tag == null || tag.Size != 1) return false;
            value = bytes[tag.Start];
            return true;
        }

        internal static bool TryInt(UnrealPackage p, PackageExport cls, string name, out int value, int index = 0)
        {
            var tag = Find(p, cls, name, 2, index, out var bytes);
            value = tag != null && tag.Size == 4 ? BitConverter.ToInt32(bytes, tag.Start) : 0;
            return tag != null && tag.Size == 4;
        }

        internal static bool TryFloat(UnrealPackage p, PackageExport cls, string name, out float value, int index = 0)
        {
            var tag = Find(p, cls, name, 4, index, out var bytes);
            value = tag != null && tag.Size == 4 ? BitConverter.ToSingle(bytes, tag.Start) : 0;
            return tag != null && tag.Size == 4;
        }

        internal static bool TryBool(UnrealPackage p, PackageExport cls, string name, out bool value)
        {
            var tag = Find(p, cls, name, 3, 0, out _);
            value = tag != null && tag.Flag;
            return tag != null;
        }

        internal static bool TryVector(UnrealPackage package, PackageExport type, string name, out float x, out float y, out float z,
            int index = 0)
        {
            var tag = Find(package, type, name, 10, index, out var bytes);
            if (tag == null) tag = Find(package, type, name, 11, index, out bytes);
            if (tag == null || tag.Size != 12)
            {
                x = y = z = 0f;
                return false;
            }
            x = BitConverter.ToSingle(bytes, tag.Start);
            y = BitConverter.ToSingle(bytes, tag.Start + 4);
            z = BitConverter.ToSingle(bytes, tag.Start + 8);
            return true;
        }

        internal static bool TryStruct(UnrealPackage p, PackageExport cls, string name, string type, int index, out byte[] value)
        {
            var tag = Find(p, cls, name, 10, index, out var bytes);
            value = null;
            if (tag == null || !String.Equals(tag.Struct, type, StringComparison.OrdinalIgnoreCase)) return false;
            value = new byte[tag.Size];
            Buffer.BlockCopy(bytes, tag.Start, value, 0, tag.Size);
            return true;
        }

        internal static bool TryRotatorYaw(UnrealPackage p, PackageExport cls, string name, out int yaw) =>
            TryRotator(p, cls, name, out _, out yaw, out _);

        internal static bool TryRotator(UnrealPackage p, PackageExport cls, string name, out int pitch, out int yaw, out int roll)
        {
            var tag = Find(p, cls, name, 12, 0, out var bytes);
            if (tag == null)
            {
                tag = Find(p, cls, name, 10, 0, out bytes);
                if (tag != null && !String.Equals(tag.Struct, "Rotator", StringComparison.OrdinalIgnoreCase)) tag = null;
            }
            bool present = tag != null && tag.Size == 12;
            pitch = present ? BitConverter.ToInt32(bytes, tag.Start) : 0;
            yaw = present ? BitConverter.ToInt32(bytes, tag.Start + 4) : 0;
            roll = present ? BitConverter.ToInt32(bytes, tag.Start + 8) : 0;
            return present;
        }

        internal static bool TryName(UnrealPackage p, PackageExport cls, string property, out string value, int index = 0)
        {
            var tag = Find(p, cls, property, 6, index, out var bytes);
            value = null;
            if (tag == null) return false;
            using (var r = new BinaryReader(new MemoryStream(bytes, tag.Start, tag.Size, false)))
            {
                int id = UnrealPackage.Compact(r);
                if ((uint)id >= p.Names.Length || r.BaseStream.Position != tag.Size) return false;
                value = p.Names[id];
                return true;
            }
        }

        internal static bool TryObject(UnrealPackage p, PackageExport cls, string name, out int reference, int index = 0,
            bool includeClass = false)
        {
            var tag = Find(p, cls, name, 5, index, out var bytes);
            if (tag == null && includeClass) tag = Find(p, cls, name, 8, index, out bytes);
            reference = 0;
            if (tag == null) return false;
            using (var r = new BinaryReader(new MemoryStream(bytes, tag.Start, tag.Size, false)))
            {
                reference = UnrealPackage.Compact(r);
                return r.BaseStream.Position == tag.Size && (reference == 0 || ValidReference(p, reference));
            }
        }

        internal static bool TryString(UnrealPackage p, PackageExport cls, string name, out string value, int index = 0)
        {
            var tag = Find(p, cls, name, 13, index, out var bytes);
            value = null;
            if (tag == null) return false;
            using (var r = new BinaryReader(new MemoryStream(bytes, tag.Start, tag.Size, false)))
            {
                int chars = UnrealPackage.Compact(r);
                long length = chars < 0 ? -2L * chars : chars;
                if (length != tag.Size - r.BaseStream.Position) return false;
                value = (chars < 0 ? Encoding.Unicode : Encoding.GetEncoding(28591))
                    .GetString(r.ReadBytes((int)length)).TrimEnd('\0');
                return true;
            }
        }

        internal static byte[] ReadArray(UnrealPackage p, PackageExport cls, string name)
        {
            var tag = Find(p, cls, name, 9, 0, out var bytes);
            if (tag == null) return null;
            var value = new byte[tag.Size];
            Buffer.BlockCopy(bytes, tag.Start, value, 0, tag.Size);
            return value;
        }
    }
}



