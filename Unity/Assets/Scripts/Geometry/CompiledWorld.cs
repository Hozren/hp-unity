using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Hp2.Packages;

namespace Hp2.Geometry
{
    public sealed partial class BspWorld
    {
        // The editor and player run on little-endian Windows. Store packed arrays
        // of value types only. Any schema change requires a new version.
        const int Version=0x48503201;
        internal bool Precompiled;
        internal static volatile string PackageFolder;

        static void Write<T>(BinaryWriter w,T[] items) where T:unmanaged
        {
            if(items==null){ w.Write(-1);return; }
            var bytes=MemoryMarshal.AsBytes(items.AsSpan());
            w.Write(bytes.Length);
            w.BaseStream.Write(bytes);
        }

        static T[] Read<T>(BinaryReader r) where T:unmanaged
        {
            int size=r.ReadInt32();
            if(size==-1) return null;
            int stride=MemoryMarshal.AsBytes(new T[1].AsSpan()).Length;
            if(size<0 || size%stride!=0 || size>r.BaseStream.Length-r.BaseStream.Position)
                throw new InvalidDataException();
            var items=new T[size/stride];
            var span=MemoryMarshal.AsBytes(items.AsSpan());
            while(span.Length!=0)
            {
                int n=r.BaseStream.Read(span);
                if(n==0) throw new EndOfStreamException();
                span=span.Slice(n);
            }
            return items;
        }

        static string Target(string directory,UnrealPackage map)=>
            Path.Combine(directory,Path.GetFileName(map.Path)+".bspbin");

        public static void Compile(string directory,UnrealPackage map)
        {
            Directory.CreateDirectory(directory);
            string path=Target(directory,map);
            if(TryRead(directory,map)!=null) return;
            var b=Load(map);
            using var data=new MemoryStream();
            using var w=new BinaryWriter(data);
            w.Write(Version);
            w.Write(map.Fingerprint());
            w.Write(b.rootOutside);
            w.Write(b.editorPolys);
            Write(w,b.Points); Write(w,b.Vectors); Write(w,b.Nodes); Write(w,b.Surfaces);
            Write(w,b.VertexPool); Write(w,b.leafHulls); Write(w,b.LightMaps); Write(w,b.LightActors);
            Write(w,b.ZoneActors); Write(w,b.Visibility); Write(w,b.Connectivity);
            Write(w,b.leafLightStarts); Write(w,b.LightBits);
            using var hash=SHA256.Create();
            w.Write(hash.ComputeHash(data.GetBuffer(),0,(int)data.Length));
            File.WriteAllBytes(path,data.ToArray());
        }

        internal static BspWorld TryRead(string folder,UnrealPackage p)
        {
            if(string.IsNullOrEmpty(folder)) return null;
            var path=Target(folder,p);
            if(!File.Exists(path)) return null;
            try
            {
                var file=new FileInfo(path);
                if(file.Length<68 || file.Length>96*1024*1024) return null;
                var bytes=File.ReadAllBytes(path);
                int end=bytes.Length-32;
                using var hash=SHA256.Create();
                if(!bytes.AsSpan(end).SequenceEqual(hash.ComputeHash(bytes,0,end))) return null;
                using var r=new BinaryReader(new MemoryStream(bytes,0,end,false));
                if(r.ReadInt32()!=Version || !r.ReadBytes(32).AsSpan().SequenceEqual(p.Fingerprint())) return null;
                var b=new BspWorld {rootOutside=r.ReadBoolean(),editorPolys=r.ReadInt32(),
                    Points=Read<BspVector>(r),Vectors=Read<BspVector>(r),Nodes=Read<BspNode>(r),
                    Surfaces=Read<BspSurface>(r),VertexPool=Read<int>(r),leafHulls=Read<int>(r),
                    LightMaps=Read<LightMapIndex>(r),LightActors=Read<int>(r),ZoneActors=Read<int>(r),
                    Visibility=Read<ulong>(r),Connectivity=Read<ulong>(r),
                    leafLightStarts=Read<int>(r),LightBits=Read<byte>(r),Precompiled=true};
                return r.BaseStream.Position==end ? b : null;
            }
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
            { return null; }
        }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnrealPackage,BspWorld> cooked=new();
        static BspWorld Resolve(UnrealPackage p)
        {
            var folder=PackageFolder;
            if(folder==null) return prepared.GetValue(p,Load);
            return cooked.GetValue(p,key=>TryRead(folder,key)??prepared.GetValue(key,Load));
        }
    }
}
