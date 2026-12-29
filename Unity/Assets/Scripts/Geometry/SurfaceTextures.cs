using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;

namespace Hp2.Geometry
{
    public sealed class SurfaceImage
    {
        public string Name, Package, Path;
        public int Width, Height;
        public byte[] Rgba;
    }

    public sealed class SurfaceTextures
    {
        internal enum Footstep : byte { Stone, Rug, Wood, Cave, Cloud, Wet, Grass, Metal }
        internal readonly struct FireSpark
        {
            internal readonly byte Type, Heat, X, Y, A, B, C, D;

            internal FireSpark(BinaryReader reader)
            {
                Type = reader.ReadByte();
                Heat = reader.ReadByte();
                X = reader.ReadByte();
                Y = reader.ReadByte();
                A = reader.ReadByte();
                B = reader.ReadByte();
                C = reader.ReadByte();
                D = reader.ReadByte();
            }
        }

        internal sealed class FireImage
        {
            internal string Name, PackagePath;
            internal int Offset, Width, Height, PrimeCount, SparksLimit = 1024, RenderHeat = 220;
            internal float MinFrameRate, MaxFrameRate;
            internal bool Rising, AlphaBlend;
            internal byte[] Palette;
            internal FireSpark[] Sparks;
        }

        private readonly UnrealPackage map;
        private readonly Dictionary<int,uint> drawFlags = new Dictionary<int,uint>();
        private readonly Dictionary<int, Footstep> footsteps = new Dictionary<int, Footstep>();
        private readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, UnrealPackage> opened = new Dictionary<string, UnrealPackage>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, PackageExport>> exports = new Dictionary<string, Dictionary<string, PackageExport>>(StringComparer.OrdinalIgnoreCase);

        public SurfaceTextures(UnrealPackage map)
        {
            this.map = map;
            string root = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            foreach (string folder in new[] {"Textures", "System"})
            {
                string dir = Path.Combine(root, folder);
                if (!Directory.Exists(dir)) continue;
                foreach (string path in Directory.GetFiles(dir))
                    if (String.Equals(Path.GetExtension(path), folder == "System" ? ".u" : ".utx", StringComparison.OrdinalIgnoreCase))
                        files[Path.GetFileNameWithoutExtension(path)] = path;
            }
        }

        private static string ObjectPath(UnrealPackage p, int reference)
        {
            var path = new List<string>();
            while (reference != 0)
            {
                if (path.Count > 64) throw new InvalidDataException("Cyclic object path");
                path.Add(p.ObjectName(reference));
                reference = reference > 0 ? p.Exports[reference - 1].OuterIndex : p.Imports[-reference - 1].OuterIndex;
            }
            path.Reverse();
            return String.Join(".", path.ToArray());
        }

        public SurfaceImage Read(int reference, bool masked) => Read(reference, masked, true);

        internal SurfaceImage Read(int reference, bool masked, bool extendMaskedEdges) =>
            Read(map, reference, masked, extendMaskedEdges, 0);

        internal FireImage ReadFire(int reference) =>
            ReadProceduralFire(reference) ?? throw new InvalidDataException(map.ObjectName(reference) + " is not a fire texture");

        internal FireImage ReadProceduralFire(int reference)
        {
            var package = map;
            var export = Resolve(ref package, reference);
            if (package.ClassName(export) != "FireTexture") return null;
            var fire = new FireImage { Name = export.Name, PackagePath = package.Path, Offset = export.SerialOffset };
            using var reader = new BinaryReader(new MemoryStream(package.ReadPayload(export)));
            if (package.Version == 115) UnrealPackage.Compact(reader);
            var flags = Header(package, reader, out int palette, out int format, out int source, out _, fire);
            if (format != 0 || palette <= 0 || source != 0 || reader.ReadByte() != 1)
                throw new InvalidDataException(export.Name + " fire texture header");
            if (package.Version >= 63) reader.ReadInt32();
            if (UnrealPackage.Compact(reader) != 0) throw new InvalidDataException(export.Name + " fire texture mip");
            int width = reader.ReadInt32(), height = reader.ReadInt32();
            if (width <= 0 || height <= 0 || width > 256 || height > 256)
                throw new InvalidDataException(export.Name + " fire texture size");
            fire.Width = width;
            fire.Height = height;
            fire.AlphaBlend = (flags & 0x20000000u) != 0;
            fire.Palette = ReadPalette(package, palette);
            fire.Sparks = ReadFireSparks(reader, export.Name);
            return fire;
        }

        private static FireSpark[] ReadFireSparks(BinaryReader reader, string name)
        {
            reader.ReadUInt16(); // Mip width and height exponents.
            int count = UnrealPackage.Compact(reader);
            if (count < 0 || count > (reader.BaseStream.Length - reader.BaseStream.Position) / 8)
                throw new InvalidDataException(name + " spark count");
            var sparks = new FireSpark[count];
            for (int i = 0; i < sparks.Length; i++) sparks[i] = new FireSpark(reader);
            return sparks;
        }

        private static byte[] ReadPalette(UnrealPackage package, int reference)
        {
            using var reader = new BinaryReader(new MemoryStream(package.ReadPayload(package.Exports[reference - 1])));
            if (package.Version == 115) UnrealPackage.Compact(reader);
            Header(package, reader, out _, out _, out _);
            if (UnrealPackage.Compact(reader) != 256) throw new InvalidDataException("Palette size");
            var table = reader.ReadBytes(1024);
            if (table.Length != 1024) throw new InvalidDataException("Incomplete palette");
            return table;
        }

        private SurfaceImage Read(UnrealPackage p, int reference, bool masked, bool extendMaskedEdges, int depth)
        {
            if (depth > 8) throw new InvalidDataException("Texture source cycle");
            if (reference == 0) return null;
            var e = Resolve(ref p, reference);
            return ReadBitmap(p, e, masked, extendMaskedEdges, depth);
        }

        internal (int Width, int Height, byte[] Blocks, int CompFormat) ReadCompressed(int reference)
        {
            var package = map;
            var export = Resolve(ref package, reference);
            using var reader = new BinaryReader(new MemoryStream(package.ReadPayload(export)));
            if (package.Version == 115) UnrealPackage.Compact(reader);
            Header(package, reader, out _, out _, out _, out int compressedFormat);
            // HP2 stores DXT1 as format 5 and DXT5 as format 7 in a second mip
            // array after the optional palette mips.
            if (package.Version != 115 || (compressedFormat != 5 && compressedFormat != 7))
                throw new NotSupportedException("Compressed texture: " + export.Name);
            int mipCount = UnrealPackage.Compact(reader);
            if (mipCount < 0 || mipCount > 15) throw new InvalidDataException(export.Name);
            for (int mip = 0; mip < mipCount; mip++)
            {
                reader.ReadInt32();
                int length = UnrealPackage.Compact(reader);
                if (length < 0 || length > reader.BaseStream.Length - reader.BaseStream.Position - 10)
                    throw new InvalidDataException(export.Name);
                reader.BaseStream.Position += length + 10; // USize, VSize, UBits, VBits
            }
            if (UnrealPackage.Compact(reader) <= 0) throw new InvalidDataException("No compressed mips: " + export.Name);
            reader.ReadInt32();
            int size = UnrealPackage.Compact(reader);
            if (size <= 0 || size > reader.BaseStream.Length - reader.BaseStream.Position - 8)
                throw new InvalidDataException(export.Name);
            var blocks = reader.ReadBytes(size);
            int width = reader.ReadInt32(), height = reader.ReadInt32();
            int blockBytes = compressedFormat == 7 ? 16 : 8;
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384 ||
                ((width + 3) / 4) * ((height + 3) / 4) * blockBytes != size)
                throw new InvalidDataException("Invalid compressed dimensions: " + export.Name);
            return (width, height, blocks, compressedFormat);
        }

        internal (int Width, int Height, byte[] Blocks) ReadDxt5(int reference)
        {
            var compressed = ReadCompressed(reference);
            if (compressed.CompFormat != 7)
                throw new NotSupportedException("DXT5 texture");
            return (compressed.Width, compressed.Height, compressed.Blocks);
        }

        public uint Flags(int reference)
        {
            if (reference == 0) return 0;
            if (drawFlags.TryGetValue(reference, out uint flags)) return flags;
            var p = map;
            try
            {
                var e = Resolve(ref p, reference);
                using (var r = new BinaryReader(new MemoryStream(p.ReadPayload(e))))
                {
                    if (p.Version == 115) UnrealPackage.Compact(r);
                    flags = Header(p,r,out _,out _,out _);
                }
            }
            catch (IOException) { flags = 0; }
            catch (InvalidDataException) { flags = 0; }
            drawFlags.Add(reference, flags);
            return flags;
        }

        internal Footstep ReadFootstep(int reference)
        {
            if (reference == 0) return Footstep.Stone;
            if (footsteps.TryGetValue(reference, out var cached)) return cached;
            byte step = (byte)Footstep.Stone;
            try
            {
                var package = map;
                var texture = Resolve(ref package, reference);
                using var reader = new BinaryReader(new MemoryStream(package.ReadPayload(texture), false));
                if (package.Version == 115) UnrealPackage.Compact(reader);
                Header(package, reader, out _, out _, out _, out _, out step);
            }
            catch (IOException) { }
            catch (InvalidDataException) { }
            var result = (Footstep)step;
            footsteps.Add(reference, result);
            return result;
        }

        private PackageExport Resolve(ref UnrealPackage p, int reference)
        {
            PackageExport e;
            if (reference > 0) e = p.Exports[reference - 1];
            else
            {
                string full = ObjectPath(p, reference);
                int dot = full.IndexOf('.');
                if (dot < 1) throw new InvalidDataException(full);
                string package = full.Substring(0, dot);
                if (!opened.TryGetValue(package, out p))
                {
                    string path;
                    if (!files.TryGetValue(package, out path)) throw new FileNotFoundException(package);
                    p = UnrealPackage.Open(path);
                    opened.Add(package, p);
                    var table = new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < p.Exports.Length; i++) table[ObjectPath(p, i + 1)] = p.Exports[i];
                    exports.Add(package, table);
                }
                if (!exports[package].TryGetValue(full.Substring(dot + 1), out e)) throw new InvalidDataException(full);
            }
            return e;
        }

        private static uint Header(UnrealPackage p, BinaryReader r, out int palette, out int format, out int sourceTexture)
            => Header(p, r, out palette, out format, out sourceTexture, out _);

        private static uint Header(UnrealPackage p, BinaryReader r, out int palette, out int format,
            out int sourceTexture, out int compressedFormat, FireImage fire = null)
            => Header(p, r, out palette, out format, out sourceTexture, out compressedFormat, out _, fire);

        private static uint Header(UnrealPackage p, BinaryReader r, out int palette, out int format,
            out int sourceTexture, out int compressedFormat, out byte footstep, FireImage fire = null)
        {
            footstep = (byte)Footstep.Stone;
            uint flags = 0;
            sourceTexture = 0;
            palette = 0;
            format = 0;
            compressedFormat = 0;
            while (true)
            {
                string name = p.Names[UnrealPackage.Compact(r)];
                if (name == "None") return flags;
                byte info = r.ReadByte();
                int type = info & 15;
                if (type == 10) UnrealPackage.Compact(r);
                int size;
                switch ((info >> 4) & 7)
                {
                    case 0: size = 1; break;
                    case 1: size = 2; break;
                    case 2: size = 4; break;
                    case 3: size = 12; break;
                    case 4: size = 16; break;
                    case 5: size = r.ReadByte(); break;
                    case 6: size = r.ReadUInt16(); break;
                    default: size = r.ReadInt32(); break;
                }
                if (type == 3)
                {
                    if (fire != null && name == "bRising") fire.Rising = (info & 128) != 0;
                    if ((info & 128) != 0) switch (name)
                    {
                        case "bMasked": flags |= 2u; break;
                        case "bTransparent": flags |= 4u; break;
                        case "bModulate": flags |= 0x40u; break;
                        case "bFakeBackdrop": flags |= 0x80u; break;
                        case "bTwoSided": flags |= 0x100u; break;
                        case "bUnlit": flags |= 0x400000u; break;
                        case "bAlphaBlend": flags |= 0x20000000u; break;
                        case "bOcclude": flags |= 0x80000000u; break;
                    }
                    continue;
                }
                if ((info & 128) != 0)
                {
                    int index = r.ReadByte();
                    if (index >= 128) r.ReadByte();
                    if (index >= 192) r.ReadUInt16();
                }
                long end = r.BaseStream.Position + size;
                if (size < 0 || end > r.BaseStream.Length) throw new InvalidDataException(name);
                if (name == "Palette") palette = UnrealPackage.Compact(r);
                if (name == "SourceTexture") sourceTexture = UnrealPackage.Compact(r);
                if (name == "Format") format = r.ReadByte();
                if (name == "CompFormat") compressedFormat = r.ReadByte();
                if (name == "FootstepSound" && type == 1 && size == 1) footstep = r.ReadByte();
                if (fire != null) switch (name)
                {
                    case "RenderHeat" when size == 1: fire.RenderHeat = r.ReadByte(); break;
                    case "PrimeCount" when size == 1: fire.PrimeCount = r.ReadByte(); break;
                    case "SparksLimit" when size == 4: fire.SparksLimit = r.ReadInt32(); break;
                    case "MinFrameRate" when size == 4: fire.MinFrameRate = r.ReadSingle(); break;
                    case "MaxFrameRate" when size == 4: fire.MaxFrameRate = r.ReadSingle(); break;
                }
                r.BaseStream.Position = end;
            }
        }

        private SurfaceImage ReadBitmap(UnrealPackage p, PackageExport e, bool masked, bool extendMaskedEdges, int depth)
        {
            using (var r = new BinaryReader(new MemoryStream(p.ReadPayload(e))))
            {
                int palette, format, sourceTexture;
                if (p.Version == 115) UnrealPackage.Compact(r);
                uint flags = Header(p, r, out palette, out format, out sourceTexture);
                if (sourceTexture != 0) return Read(p, sourceTexture, masked, extendMaskedEdges, depth + 1);
                if (r.ReadByte() == 0) throw new InvalidDataException("No mipmaps in " + e.Name);
                if (p.Version >= 63) r.ReadInt32(); // lazy array end in package
                int size = UnrealPackage.Compact(r);
                if (size < 0 || size > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException(e.Name);
                byte[] source = r.ReadBytes(size);
                int width = r.ReadInt32(), height = r.ReadInt32();
                if (width <= 0 || height <= 0 || width > 16384 || height > 16384) throw new InvalidDataException(e.Name);
                int pixels = checked(width * height);
                if (size == 0 && format == 0 && palette > 0 && p.ClassName(e) == "FireTexture")
                {
                    source = new byte[pixels];
                    foreach (var spark in ReadFireSparks(r, e.Name))
                    {
                        for (int dy = -3; dy <= 3; dy++)
                            for (int dx = -3; dx <= 3; dx++)
                            {
                                int sx = spark.X + dx, sy = spark.Y + dy;
                                if (sx < 0 || sx >= width || sy < 0 || sy >= height) continue;
                                int at = sy * width + sx;
                                source[at] = (byte)Math.Max(source[at], spark.Heat / (1 + dx * dx + dy * dy));
                            }
                    }
                    size = pixels;
                }
                if (format != 0 || palette <= 0 || size != pixels)
                    throw new NotSupportedException(e.Name + " format=" + format + " palette=" + palette + " bytes=" + size + " dimensions=" + width + "x" + height);
                byte[] rgba = new byte[checked(pixels * 4)];
                var table = ReadPalette(p, palette);
                for (int i = 0; i < pixels; i++)
                {
                    int src = source[i] * 4;
                    int dst = i * 4;
                    rgba[dst] = table[src];
                    rgba[dst+1] = table[src+1];
                    rgba[dst+2] = table[src+2];
                    rgba[dst+3] = masked && source[i] == 0 ? (byte)0 :
                        (flags & 0x20000000u) != 0 ? table[src+3] : (byte)255;
                }
                if (masked && extendMaskedEdges) ExtendMaskedEdges(rgba, source, width, height);
                int exportReference = Array.IndexOf(p.Exports, e) + 1;
                string imagePath = ObjectPath(p, exportReference);
                string packageName = Path.GetFileNameWithoutExtension(p.Path);
                if (imagePath.StartsWith(packageName + ".", StringComparison.OrdinalIgnoreCase))
                    imagePath = imagePath.Substring(packageName.Length + 1);
                return new SurfaceImage
                {
                    Name = e.Name, Package = packageName, Path = imagePath,
                    Width = width, Height = height, Rgba = rgba
                };
            }
        }

        // Transparent palette entries can be bright green or black. Keep alpha untouched
        // and extend the adjacent visible colours for bilinear filtering and mip generation.
        private static void ExtendMaskedEdges(byte[] rgba, byte[] indices, int width, int height)
        {
            if (Array.IndexOf(indices, (byte)0) < 0) return;
            var queue = new Queue<int>();
            for (int i = 0; i < indices.Length; i++)
            {
                if (indices[i] == 0) continue;
                int x = i % width;
                if ((x > 0 && indices[i-1] == 0) || (x+1 < width && indices[i+1] == 0) ||
                    (i >= width && indices[i-width] == 0) || (i+width < indices.Length && indices[i+width] == 0))
                    queue.Enqueue(i);
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int x = i % width;
                if (x > 0) Copy(i, i-1);
                if (x+1 < width) Copy(i, i+1);
                if (i >= width) Copy(i, i-width);
                if (i+width < indices.Length) Copy(i, i+width);
            }
            void Copy(int from, int to)
            {
                if (indices[to] != 0) return;
                indices[to] = indices[from];
                int s = from * 4, d = to * 4;
                rgba[d] = rgba[s]; rgba[d+1] = rgba[s+1]; rgba[d+2] = rgba[s+2];
                queue.Enqueue(to);
            }
        }
    }
}
