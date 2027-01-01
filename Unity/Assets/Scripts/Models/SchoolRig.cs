using System;
using System.IO;
using System.Collections.Generic;

namespace Hp2.Models
{
    internal static class SchoolRig
    {
        // The fitted skirt shares leg rotation with the front panel. Keep
        // heel clearance at a walk, easing off as the rear leg extends.
        internal static float PleatedReach(float reach)
        {
            return reach*(.81f-.40f*Math.Min(reach,.575f));
        }

        // Positions are in the pelvis bind frame, scaled by standing hip height.
        internal static float HemReach(float forward,float height,bool hero)
        {
            float heel=(-forward-.16f)*1.23f+Math.Max(0,height-.22f)*.82f;
            return Math.Clamp(heel+(hero ? .12f : 0),0,1);
        }

        internal static bool IsTrain(float across,float height,float forward,string joint)
        {
            if(height>=.99f || forward>=.08f || (height>.64f && Math.Abs(across)>.32f))return false;
            return joint.IndexOf("arm",StringComparison.OrdinalIgnoreCase)<0 &&
                   joint.IndexOf("hand",StringComparison.OrdinalIgnoreCase)<0 &&
                   joint.IndexOf("finger",StringComparison.OrdinalIgnoreCase)<0;
        }

        internal static int[] Map(BinaryReader input,string[] names,out int house)
        {
            if(input.ReadUInt32()!=0x32314353) throw new InvalidDataException("Expected SC12");
            house=input.ReadInt32();
            if(house < -1 || house>3) throw new InvalidDataException("Invalid house");
            int n=input.ReadInt32();
            if(n!=names.Length) throw new InvalidDataException("Different school skeleton");
            var indices=new int[n];
            // The package importer preserves order even for duplicate bone labels.
            for(int i=0;i<n;i++)
            {
                var name=input.ReadString();
                if(name!=names[i] && !name.StartsWith(names[i]+".",StringComparison.Ordinal))
                    throw new InvalidDataException($"Unexpected bone {i}: {name} vs {names[i]}");
                indices[i]=i;
            }
            return indices;
        }

        internal static int House(string texture,int fallback)
        {
            if(string.IsNullOrEmpty(texture) || !texture.StartsWith("skhp2_gen",StringComparison.OrdinalIgnoreCase)) return fallback;
            int start=texture.LastIndexOf('_')+1;
            if(start<=0 || start>=texture.Length) return fallback;
            int variant=texture[start]-'0';
            return variant>=0 && variant<8 ? variant/2 : fallback;
        }
    }
}
