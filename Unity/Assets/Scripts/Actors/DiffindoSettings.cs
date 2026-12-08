using System.IO;
using Hp2.Packages;

namespace Hp2.Actors
{
    internal sealed class DiffindoSettings
    {
        internal float duration, cutInterval;
        internal bool impactFx;
        internal string movingFx, shimmer, hitSound, cutSound;
        internal string[] burst=new string[4];

        internal DiffindoSettings Copy()
        {
            var clone=(DiffindoSettings)MemberwiseClone();
            clone.burst=(string[])burst.Clone();
            return clone;
        }

        private static string Sound(UnrealPackage owner,int reference)
        {
            if (reference>=0) return null;
            var sound=owner.Imports[-reference-1];
            return owner.ObjectName(sound.OuterIndex)+"."+sound.Name;
        }

        internal void Defaults(UnrealPackage owner,PackageExport cls)
        {
            if(TaggedDefaults.TryFloat(owner,cls,"fDiffindoTimer",out var period)) duration=period;
            if(TaggedDefaults.TryFloat(owner,cls,"fSingleCutTimer",out var interval)) cutInterval=interval;
            if(TaggedDefaults.TryBool(owner,cls,"bUseDiffindoSpellHitFX",out var use)) impactFx=use;
            if(TaggedDefaults.TryObject(owner,cls,"fxCutClass",out int fx)) movingFx=owner.ObjectName(fx);
            if(TaggedDefaults.TryObject(owner,cls,"fxShimmerClass",out fx)) shimmer=owner.ObjectName(fx);
            for(int i=0;i<burst.Length;i++)
                if(TaggedDefaults.TryObject(owner,cls,"fxExplodeClass"+i,out fx)) burst[i]=owner.ObjectName(fx);
            if(TaggedDefaults.TryObject(owner,cls,"DiffindoImpactSound",out int sound)) hitSound=Sound(owner,sound);
            if(TaggedDefaults.TryObject(owner,cls,"DiffindoCutSound",out sound)) cutSound=Sound(owner,sound);
        }

        internal void Read(UnrealPackage owner,BinaryReader r,string field)
        {
            switch(field)
            {
                case "fDiffindoTimer": duration=r.ReadSingle();break;
                case "fSingleCutTimer": cutInterval=r.ReadSingle();break;
                case "fxCutClass": movingFx=owner.ObjectName(UnrealPackage.Compact(r));break;
                case "fxShimmerClass": shimmer=owner.ObjectName(UnrealPackage.Compact(r));break;
                case "DiffindoImpactSound": hitSound=Sound(owner,UnrealPackage.Compact(r));break;
                case "DiffindoCutSound": cutSound=Sound(owner,UnrealPackage.Compact(r));break;
                case "fxExplodeClass0": case "fxExplodeClass1": case "fxExplodeClass2": case "fxExplodeClass3":
                    burst[field[field.Length-1]-'0']=owner.ObjectName(UnrealPackage.Compact(r));break;
            }
        }
    }
}
