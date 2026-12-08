using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;

namespace Hp2.Models
{
    internal readonly struct MeshNotify
    {
        internal readonly float Phase;
        internal readonly string Function;

        internal MeshNotify(float phase, string function)
        {
            Phase = phase;
            Function = function;
        }
    }

    public sealed class MeshSequence
    {
        public string Name;
        public int Frames;
        public float Rate, TrackTime;
        public MeshTrack[] Tracks;
        internal MeshNotify[] Notifications;

        internal bool CanSample => Frames > 0 && Rate > 0 && !float.IsInfinity(Rate);
        internal float CycleSeconds => Frames / Rate;
        internal float EndSeconds => (Frames - 1) / Rate;
        internal float FrameAt(float seconds, bool loop)
        {
            float frame = seconds * Rate;
            return loop ? frame % Frames : Math.Min(frame, Frames - 1);
        }
        internal float TrackSeconds(float frame) => frame / Frames * TrackTime;
    }

    public sealed class MeshTrack
    {
        public int Bone, FirstRotation, FirstPosition, FirstTime, Count, Positions;
        public float PositionScale, TimeScale;
    }

    public sealed class ModelAnimations
    {
        public string[] Bones;
        public readonly Dictionary<string,MeshSequence> Sequences =
            new Dictionary<string,MeshSequence>(StringComparer.OrdinalIgnoreCase);
        private short[] rotations, positions;
        private byte[] times;

        private static int Count(BinaryReader r)
        {
            int value = UnrealPackage.Compact(r);
            if (value < 0 || value > r.BaseStream.Length) throw new InvalidDataException("Invalid animation count");
            return value;
        }

        public static ModelAnimations Read(UnrealPackage p, PackageExport export)
        {
            if (p.Version != 115 || p.ClassName(export) != "Animation")
                throw new NotSupportedException("Expected a version-115 Animation");
            using (var r = new BinaryReader(new MemoryStream(p.ReadPayload(export),false)))
            {
                if (p.Names[UnrealPackage.Compact(r)] != "None" || p.Names[UnrealPackage.Compact(r)] != "None")
                    throw new InvalidDataException("Unexpected animation properties");
                var bank = new ModelAnimations();
                bank.Bones = new string[Count(r)];
                for (int i=0; i<bank.Bones.Length; i++)
                {
                    bank.Bones[i] = p.Names[UnrealPackage.Compact(r)];
                    r.ReadUInt32(); r.ReadInt32(); // flags and parent in animation skeleton
                }
                var moves = new MeshSequence[Count(r)];
                int allRotations=0, allPositions=0, allTimes=0;
                for (int i=0; i<moves.Length; i++)
                {
                    var clip = new MeshSequence();
                    r.BaseStream.Position += 12; // root speed
                    clip.TrackTime = r.ReadSingle();
                    r.ReadInt32(); r.ReadUInt32(); // start bone and flags
                    var indices = new int[Count(r)];
                    for (int b=0; b<indices.Length; b++) indices[b] = r.ReadInt32();
                    clip.Tracks = new MeshTrack[Count(r)];
                    if (indices.Length != 0 && indices.Length != clip.Tracks.Length)
                        throw new InvalidDataException("Animation bone map length");
                    for (int b=0; b<clip.Tracks.Length; b++)
                    {
                        r.ReadUInt32();
                        int quats=Count(r), pos=Count(r), delta=Count(r);
                        int index=indices.Length == 0 ? b : indices[b];
                        if (quats != delta || (pos != 1 && pos != delta) || (uint)index >= bank.Bones.Length)
                            throw new InvalidDataException("Invalid animation track layout");
                        clip.Tracks[b] = new MeshTrack { Bone=index, FirstRotation=allRotations,
                            FirstPosition=allPositions, FirstTime=allTimes, Count=delta, Positions=pos,
                            PositionScale=r.ReadSingle(), TimeScale=r.ReadSingle() };
                        allRotations=checked(allRotations+quats);
                        allPositions=checked(allPositions+pos);
                        allTimes=checked(allTimes+delta);
                    }
                    moves[i]=clip;
                }
                if (Count(r) != moves.Length) throw new InvalidDataException("Animation sequence count");
                foreach(var clip in moves)
                {
                    clip.Name = p.Names[UnrealPackage.Compact(r)];
                    UnrealPackage.Compact(r); r.ReadInt32(); // group and first frame
                    clip.Frames = r.ReadInt32();
                    int notifyCount=Count(r);
                    if (notifyCount > 0) clip.Notifications = new MeshNotify[notifyCount];
                    for (int n = 0; n < notifyCount; n++)
                    {
                        float phase = r.ReadSingle();
                        int function = UnrealPackage.Compact(r);
                        if ((uint)function < p.Names.Length)
                            clip.Notifications[n] = new MeshNotify(phase, p.Names[function]);
                    }
                    clip.Rate = r.ReadSingle();
                    bank.Sequences[clip.Name]=clip;
                }
                bank.rotations = PackedVectors(r,allRotations);
                bank.positions = PackedVectors(r,allPositions);
                if (Count(r) != allTimes) throw new InvalidDataException("Animation delta count");
                bank.times=r.ReadBytes(allTimes);
                if (bank.times.Length != allTimes || r.BaseStream.Position != r.BaseStream.Length)
                    throw new InvalidDataException("Unexpected end of animation bank");
                return bank;
            }
        }

        private static short[] PackedVectors(BinaryReader r,int expected)
        {
            if (Count(r)!=expected) throw new InvalidDataException("Animation key count");
            var data=new short[checked(expected*3)];
            for(int k=0; k<data.Length; k++) data[k]=r.ReadInt16();
            return data;
        }

        public void Keys(MeshTrack track,float seconds,float duration,out int lower,out int upper,out float blend)
        {
            lower=upper=0; blend=0;
            if(track.Count<=1) return;
            float from=0;
            for(int i=1; i<track.Count; i++)
            {
                float to=from + times[track.FirstTime+i]*track.TimeScale;
                if(seconds < to)
                {
                    lower=i-1; upper=i; blend=(seconds-from)/(to-from); return;
                }
                from=to;
            }
            lower=track.Count-1;
            if(duration>from) blend=Math.Min(1f,Math.Max(0f,(seconds-from)/(duration-from)));
        }

        public MeshPoint Position(MeshTrack track,int frame)
        {
            int i=3*(track.FirstPosition+(track.Positions==1 ? 0 : frame));
            float scale=track.PositionScale/32767f;
            return new MeshPoint { X=positions[i]*scale,Y=positions[i+1]*scale,Z=positions[i+2]*scale };
        }

        public void Rotation(MeshTrack track,int frame,out float x,out float y,out float z,out float w)
        {
            int i=(track.FirstRotation+frame)*3;
            const float scale=1.57079633f/32767f;
            x=(float)Math.Sin(rotations[i]*scale); y=(float)Math.Sin(rotations[i+1]*scale);
            z=(float)Math.Sin(rotations[i+2]*scale);
            w=(float)Math.Sqrt(Math.Max(0f,1f-x*x-y*y-z*z));
        }
    }
}
