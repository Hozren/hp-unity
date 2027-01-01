using System;
using System.IO;
using System.Collections.Generic;

namespace Hp2.Models
{
    // The rest pose lives in HPModels.u. Only resolve the exported vertex groups by name.
    internal static class StudioBuffer
    {
        internal static int[] ReadRig(BinaryReader reader, string[] names)
        {
            if (reader.ReadUInt32()!=0x31315048) throw new InvalidDataException("Expected HarryStudio V11");
            var lookup=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            for (int i=0;i<names.Length;i++) lookup[names[i]]=i;
            int count=reader.ReadInt32();
            if (count<1 || count>256) throw new InvalidDataException("Invalid studio rig");
            var map=new int[count];
            for(int i=0;i<count;i++)
            {
                var name=reader.ReadString();
                if(!lookup.TryGetValue(name,out map[i])) throw new InvalidDataException("Unknown Harry bone "+name);
            }
            return map;
        }
    }
}
