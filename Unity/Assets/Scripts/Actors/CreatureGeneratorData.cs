using System.IO;
using System.Text;
using Hp2.Packages;

namespace Hp2.Actors
{
    internal sealed class CreatureGeneratorData
    {
        internal struct Variant
        {
            public string Class, Animation, BumpSet;
            public float Speed, Lifetime;
        }

        public Variant[] Variants = new Variant[16];
        public string FirstPoint;
        public int TooFar, MinimumDelay, MaximumDelay, Limit;
        public float TriggerDelay;

        internal CreatureGeneratorData Copy()
        {
            var copy = (CreatureGeneratorData)MemberwiseClone();
            copy.Variants = (Variant[])Variants.Clone();
            return copy;
        }

        internal void ReadDefaults(UnrealPackage source, PackageExport type)
        {
            TaggedDefaults.TryInt(source, type, "TooFar", out TooFar);
            TaggedDefaults.TryInt(source, type, "MinDelayInSeconds", out MinimumDelay);
            TaggedDefaults.TryInt(source, type, "MaxDelayInSeconds", out MaximumDelay);
            TaggedDefaults.TryInt(source, type, "MaxCreaturesOnFastMachine", out Limit);
            TaggedDefaults.TryFloat(source, type, "TriggerWaitingTime", out TriggerDelay);
            TaggedDefaults.TryName(source, type, "FirstPatrolPoint_ObjectName", out FirstPoint);
            for (int i = 0; i < Variants.Length; i++)
            {
                ref Variant variant = ref Variants[i];
                if (TaggedDefaults.TryObject(source, type, "BaseCreatureToSpawn", out int reference, i, includeClass: true))
                    variant.Class = reference == 0 ? null : source.ObjectName(reference);
                TaggedDefaults.TryFloat(source, type, "BaseCreatureGroundSpeed", out variant.Speed, i);
                TaggedDefaults.TryFloat(source, type, "BaseCreatureLife", out variant.Lifetime, i);
                TaggedDefaults.TryName(source, type, "BaseCreatureAnim", out variant.Animation, i);
                TaggedDefaults.TryString(source, type, "BaseBumpLineSet", out variant.BumpSet, i);
            }
        }

        internal void Read(UnrealPackage map, BinaryReader reader, string name, int index, int type)
        {
            if ((uint)index >= Variants.Length) return;
            ref Variant variant = ref Variants[index];
            switch (name)
            {
                case "BaseCreatureToSpawn" when type == 5 || type == 8:
                    int reference = UnrealPackage.Compact(reader);
                    variant.Class = reference == 0 ? null : map.ObjectName(reference);
                    break;
                case "BaseCreatureGroundSpeed" when type == 4: variant.Speed = reader.ReadSingle(); break;
                case "BaseCreatureLife" when type == 4: variant.Lifetime = reader.ReadSingle(); break;
                case "BaseCreatureAnim" when type == 6:
                    variant.Animation = map.Names[UnrealPackage.Compact(reader)];
                    break;
                case "BaseBumpLineSet" when type == 13:
                    int length = UnrealPackage.Compact(reader);
                    variant.BumpSet = (length < 0 ? Encoding.Unicode : Encoding.GetEncoding(28591))
                        .GetString(reader.ReadBytes(length < 0 ? -2 * length : length)).TrimEnd('\0');
                    break;
                case "FirstPatrolPoint_ObjectName" when type == 6:
                    FirstPoint = map.Names[UnrealPackage.Compact(reader)];
                    break;
                case "TooFar" when type == 2: TooFar = reader.ReadInt32(); break;
                case "MinDelayInSeconds" when type == 2: MinimumDelay = reader.ReadInt32(); break;
                case "MaxDelayInSeconds" when type == 2: MaximumDelay = reader.ReadInt32(); break;
                case "MaxCreaturesOnFastMachine" when type == 2: Limit = reader.ReadInt32(); break;
                case "TriggerWaitingTime" when type == 4: TriggerDelay = reader.ReadSingle(); break;
            }
        }
    }
}
