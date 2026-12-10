using System;
using System.IO;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    internal sealed class GenericSpawnerData
    {
        internal string[] Classes = new string[8];
        internal int[] Counts = new int[8];
        internal int Lives, Minimum, Maximum;
        internal string Opening, Closing, Start, End, Event, Bone, BaseParticles;
        internal Vector3 StartPoint, Velocity;
        internal float Delay, BaseDelay;
        internal string OpeningSound, ClosingSound, SpawnSound;
        internal bool DestroyOnEnd;

        internal GenericSpawnerData Copy()
        {
            var copy = (GenericSpawnerData)MemberwiseClone();
            copy.Classes = (string[])Classes.Clone();
            copy.Counts = (int[])Counts.Clone();
            return copy;
        }

        internal void ReadDefaults(UnrealPackage source, PackageExport cls)
        {
            if (TaggedDefaults.TryInt(source,cls,"Lives",out int lives)) Lives = lives;
            if (TaggedDefaults.TryStruct(source,cls,"Limits","MaxMin",0,out var range))
            {
                Maximum = BitConverter.ToInt32(range,0);
                Minimum = BitConverter.ToInt32(range,4);
            }
            if (TaggedDefaults.TryStruct(source,cls,"Anims","Animations",0,out var names))
                using (var reader = new BinaryReader(new MemoryStream(names))) ReadAnimations(source,reader);
            if (TaggedDefaults.TryStruct(source, cls, "Snds", "Sounds", 0, out var sounds))
                using (var reader = new BinaryReader(new MemoryStream(sounds))) ReadSounds(source, reader);
            if (TaggedDefaults.TryVector(source,cls,"StartPos",out float x,out float y,out float z))
                StartPoint = new Vector3(y,z,x) * .0254f;
            for (int i = 0; i < Classes.Length; i++)
            {
                if (TaggedDefaults.TryObject(source,cls,"GoodieToSpawn",out int reference,i))
                    Classes[i] = source.ObjectName(reference);
                if (TaggedDefaults.TryInt(source,cls,"GoodiesNumber",out int count,i)) Counts[i] = count;
            }
            if (TaggedDefaults.TryName(source,cls,"EventName",out string eventName)) Event = eventName;
            if (TaggedDefaults.TryName(source,cls,"StartBone",out string bone)) Bone = bone;
            if (TaggedDefaults.TryObject(source, cls, "BaseParticles", out int effect, includeClass: true))
                BaseParticles = source.ObjectName(effect);
            if (TaggedDefaults.TryVector(source,cls,"StartVel",out x,out y,out z))
                Velocity = new Vector3(y,z,x) * .0254f;
            if (TaggedDefaults.TryFloat(source,cls,"GoodieDelay",out float delay)) Delay = delay;
            if (TaggedDefaults.TryFloat(source,cls,"BaseDelay",out delay)) BaseDelay = delay;
            if (TaggedDefaults.TryBool(source,cls,"bDestroable",out bool destroy)) DestroyOnEnd = destroy;
        }

        private void ReadAnimations(UnrealPackage source, BinaryReader r)
        {
            Opening = source.Names[UnrealPackage.Compact(r)];
            Closing = source.Names[UnrealPackage.Compact(r)];
            Start = source.Names[UnrealPackage.Compact(r)];
            End = source.Names[UnrealPackage.Compact(r)];
        }

        private void ReadSounds(UnrealPackage source, BinaryReader reader)
        {
            OpeningSound = MapSoundEffects.ImportedSoundKey(source, UnrealPackage.Compact(reader));
            ClosingSound = MapSoundEffects.ImportedSoundKey(source, UnrealPackage.Compact(reader));
            SpawnSound = MapSoundEffects.ImportedSoundKey(source, UnrealPackage.Compact(reader));
        }

        internal void Read(UnrealPackage source, BinaryReader reader, string name, int index)
        {
            switch (name)
            {
                case "GoodieToSpawn": if ((uint)index < 8) Classes[index] = source.ObjectName(UnrealPackage.Compact(reader)); break;
                case "GoodiesNumber": if ((uint)index < 8) Counts[index] = reader.ReadInt32(); break;
                case "EventName": Event = source.Names[UnrealPackage.Compact(reader)]; break;
                case "StartBone": Bone = source.Names[UnrealPackage.Compact(reader)]; break;
                case "BaseParticles": BaseParticles = source.ObjectName(UnrealPackage.Compact(reader)); break;
                case "StartPos": StartPoint = ContainerLoot.Vector(reader.ReadBytes(12)); break;
                case "StartVel": Velocity = ContainerLoot.Vector(reader.ReadBytes(12)); break;
                case "Limits": Maximum = reader.ReadInt32(); Minimum = reader.ReadInt32(); break;
                case "Anims": ReadAnimations(source,reader); break;
                case "Snds": ReadSounds(source, reader); break;
                case "GoodieDelay": Delay = reader.ReadSingle(); break;
                case "BaseDelay": BaseDelay = reader.ReadSingle(); break;
                case "Lives": Lives = reader.ReadInt32(); break;
            }
        }
    }
}
