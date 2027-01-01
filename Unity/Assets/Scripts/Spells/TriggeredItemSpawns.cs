using System;
using System.Collections.Generic;
using System.Globalization;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class TriggeredItemSpawns : MonoBehaviour, IMapCheckpoint
    {
        private sealed class Source
        {
            internal string Name, Type;
            internal ActorProperties Data;
            internal bool ThrowItem;
            internal int Emissions;
        }

        [Serializable]
        private sealed class SourceState { public string name; public int emissions; }

        [Serializable]
        private sealed class Snapshot { public List<SourceState> sources = new List<SourceState>(); }

        private readonly Dictionary<string, List<Source>> byTag = new Dictionary<string, List<Source>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Source> byName = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
        private ContainerDrops drops;

        internal static void Install(UnrealPackage map, Transform root, ContainerDrops drops,
            MapLightSettings settings, string stateAtLoad)
        {
            TriggeredItemSpawns component = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!string.Equals(map.ClassName(actor), "SpawnThingy", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor);
                int spawnClass = data.SpawnClass;
                if (!data.PresentIn(stateAtLoad) || spawnClass == 0 || spawnClass > map.Exports.Length ||
                    spawnClass < -map.Imports.Length ||
                    string.IsNullOrEmpty(data.Tag) || data.Tag.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                var type = map.ObjectName(spawnClass);
                bool isBean = MapBeanPickups.IsBean(type);
                if (!isBean && !PotionIngredientPickup.IsIngredient(type))
                {
                    var item = settings.Resolve(map, spawnClass);
                    if (!item.WizardCard && !HealthPickup.IsHealth(item) && type != "VendorNimbusBroom" && type != "QArmor") continue;
                }
                if (!component)
                {
                    component = root.gameObject.AddComponent<TriggeredItemSpawns>();
                    component.drops = drops;
                }
                var source = new Source {
                    Name = actor.Name, Type = type, Data = data,
                    ThrowItem = data.SpawnThrowsItem || (isBean && data.SpawnDirectional)
                };
                component.byName.Add(source.Name, source);
                if (!component.byTag.TryGetValue(data.Tag, out var recipients))
                    component.byTag.Add(data.Tag, recipients = new List<Source>());
                recipients.Add(source);
            }
        }

        internal bool Receive(string tag)
        {
            if (!byTag.TryGetValue(tag, out var sources)) return false;
            foreach (var source in sources)
            {
                var data = source.Data;
                string id = source.Name + "/" + source.Emissions.ToString(CultureInfo.InvariantCulture);
                source.Emissions++;
                if (MapBeanPickups.IsBean(source.Type)) id = drops.FreshBeanId(id);
                var body = drops.Spawn(source.Type, id, data.Position, data.Rotation, false, out _,
                    verticalOnly: data.SpawnVerticalOnly);
                if (!body) continue;
                if (source.ThrowItem && !body.isKinematic)
                {
                    var localVelocity = new Vector3(0f, 40f + data.SpawnExtraHeightVelocity,
                        UnityEngine.Random.Range(64, 128)) * (.0254f * data.SpawnVelocityMultiplier);
                    body.linearVelocity = data.Rotation * localVelocity;
                }
                Debug.Log($"Triggered item {source.Name} ({source.Type}) at {body.position} from {tag}");
            }
            return true;
        }

        public string CaptureCheckpoint()
        {
            var snapshot = new Snapshot();
            foreach (var source in byName.Values)
                if (source.Emissions > 0)
                    snapshot.sources.Add(new SourceState { name = source.Name, emissions = source.Emissions });
            return JsonUtility.ToJson(snapshot);
        }

        public void RestoreCheckpoint(string json)
        {
            foreach (var source in byName.Values) source.Emissions = 0;
            var snapshot = JsonUtility.FromJson<Snapshot>(json);
            if (snapshot?.sources == null) return;
            foreach (var state in snapshot.sources)
                if (state?.name != null && byName.TryGetValue(state.name, out var source))
                    source.Emissions = Math.Max(0, state.emissions);
        }
    }
}
