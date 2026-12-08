using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Packages;

namespace Hp2.Models
{
    // v115 stores tagged class defaults at the end of each UClass payload.
    // Resolve explicit Mesh references through their owning package
    // before considering the parent class.
    public sealed class ClassModelCatalog
    {
        private readonly UnrealPackage classes, models;
        private readonly Dictionary<string, PackageExport> byClass =
            new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PackageExport> byMesh =
            new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, PackageExport> cache =
            new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);

        public ClassModelCatalog(UnrealPackage classes, UnrealPackage models)
        {
            this.classes = classes;
            this.models = models;
            foreach (var e in classes.Exports)
                if (classes.ClassName(e) == "Class") byClass[e.Name] = e;
            foreach (var e in models.Exports)
                if (models.ClassName(e) == "SkeletalMesh") byMesh[e.Name] = e;
        }

        public bool TryFind(string className, out PackageExport mesh)
        {
            if (cache.TryGetValue(className, out mesh)) return mesh != null;
            mesh = null;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string current = className;
            PackageExport cls;
            while (byClass.TryGetValue(current, out cls) && seen.Add(current))
            {
                if (TryExplicitMesh(cls, out mesh)) break;
                current = classes.ObjectName(cls.SuperIndex);
            }
            cache[className] = mesh;
            return mesh != null;
        }

        private readonly Dictionary<string,string> defaultCutNames =
            new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);

        public string CutName(string className, string instanceName, string configured)
        {
            if (configured == null && !defaultCutNames.TryGetValue(className, out configured))
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string current = className;
                PackageExport cls;
                while (byClass.TryGetValue(current, out cls) && seen.Add(current))
                {
                    if (TaggedDefaults.TryString(classes, cls, "CutName", out configured)) break;
                    current = classes.ObjectName(cls.SuperIndex);
                }
                defaultCutNames[className] = configured;
            }
            if (!String.IsNullOrEmpty(configured)) return configured;
            // Characters and HPawn set an empty CutName to the instance name on startup.
            var ancestry = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (string current=className; ancestry.Add(current) && byClass.TryGetValue(current, out var cls);
                current=classes.ObjectName(cls.SuperIndex))
                if (current.Equals("Characters", StringComparison.OrdinalIgnoreCase) ||
                    current.Equals("HPawn", StringComparison.OrdinalIgnoreCase)) return instanceName;
            return null;
        }

        private bool TryExplicitMesh(PackageExport cls, out PackageExport mesh)
        {
            mesh = null;
            if (!TaggedDefaults.TryObject(classes, cls, "Mesh", out int reference)) return false;
            if (reference == 0) return true;
            if (reference > 0)
            {
                if (classes.Path.Equals(models.Path, StringComparison.OrdinalIgnoreCase))
                {
                    var local = classes.Exports[reference - 1];
                    if (classes.ClassName(local) == "SkeletalMesh") mesh = local;
                }
                return true;
            }
            var imp = classes.Imports[-reference - 1];
            if (imp.ClassName == "SkeletalMesh" && imp.OuterIndex < 0 &&
                classes.ObjectName(imp.OuterIndex).Equals(Path.GetFileNameWithoutExtension(models.Path),
                    StringComparison.OrdinalIgnoreCase))
                byMesh.TryGetValue(imp.Name, out mesh);
            return true;
        }
    }
}
