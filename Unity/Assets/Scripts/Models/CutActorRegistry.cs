using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hp2.Models
{
    public sealed class CutActorRegistry : MonoBehaviour
    {
        private readonly Dictionary<string,int> counts = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,CharacterModel> visuals = new Dictionary<string,CharacterModel>(StringComparer.OrdinalIgnoreCase);

        internal CharacterModel Player { get; private set; }
        internal readonly Dictionary<string,string> PatrolStarts = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal string PlayerCutName { get; private set; } = "Harry";

        internal bool IsPlayer(string name) => string.Equals(name, PlayerCutName, StringComparison.OrdinalIgnoreCase);

        internal void BindPlayer(string cutName, CharacterModel model)
        {
            if (Player) return;
            Player = model;
            PlayerCutName = cutName;
        }

        internal void Declare(string cutName)
        {
            if (String.IsNullOrEmpty(cutName)) return;
            counts.TryGetValue(cutName, out int count);
            counts[cutName] = count+1;
        }

        internal void Bind(string cutName,CharacterModel model)
        {
            if (!String.IsNullOrEmpty(cutName) && !visuals.ContainsKey(cutName)) visuals.Add(cutName, model);
        }

        public bool Unique(string name)
        {
            return counts.TryGetValue(name, out int count) && count == 1;
        }

        public bool IsDeclared(string cutName)
        {
            return cutName != null && counts.ContainsKey(cutName);
        }

        // CutScript.CaptureActor and camera commands both use the first matching actor in level iteration order.
        internal bool TryFindCameraTarget(string cutName, out CharacterModel model) => visuals.TryGetValue(cutName, out model);

        public bool TryFind(string cutName,out CharacterModel model)
        {
            return visuals.TryGetValue(cutName, out model);
        }
    }
}


