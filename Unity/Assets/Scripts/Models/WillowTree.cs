using System;
using System.Collections;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Packages;
using Hp2.Music;
using Hp2.Preview;
using Random = UnityEngine.Random;
using UnityEngine;

namespace Hp2.Models
{
    internal sealed class WillowTree : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private enum Phase { Waiting, Raising, Raised, Lowering, Lowered }
        [Serializable] private sealed class RootState
        {
            public int stage;
            public Phase phase;
            public float progress, tween, wait;
            public bool struck, disabled;
        }
        [Serializable] private sealed class Snapshot { public RootState[] roots; }
        private RootState[] motion = { new RootState(), new RootState(), new RootState() };
        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot { roots = motion });
        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved.roots != null && saved.roots.Length == 3) motion = saved.roots;
        }
        private string eventTag;
        private CharacterModel model;
        private CharacterController player;
        private readonly Vector4[,] timing = new Vector4[3,10];
        private readonly Collider[,] roots = new Collider[3,3];
        private readonly float[] upContact = new float[3], downContact = new float[3];
        private readonly AudioSource[] rootSounds = new AudioSource[3];
        private MapSoundEffects sounds;
        private MapParticleEffects particles;
        private readonly int[] damage = new int[3];
        private PreviewMovement movement;
        private MapSavePoints vitality;

        internal static void Install(UnrealPackage map, PackageExport actor, ActorProperties properties,
            CharacterModel model, CharacterController player, UnrealPackage classes)
        {
            var tree = model.gameObject.AddComponent<WillowTree>();
            tree.model = model;
            tree.player = player;
            tree.eventTag = properties.Tag;
            var typeDefaults = Array.Find(classes.Exports,e => e.Name == "WhompingWillow" && e.ClassIndex == 0);
            for (int root = 0; root < 3; root++)
            {
                TaggedDefaults.TryInt(classes, typeDefaults, "Damage" + (root + 1), out tree.damage[root]);
                if (properties.WillowDamage?[root] is int placedDamage) tree.damage[root] = placedDamage;
            }
            for (int root=0; root<3; root++)
                for (int stage=0; stage<10; stage++)
                {
                    var placed = properties.WillowTiming?[root,stage];
                    if (placed.HasValue) tree.timing[root,stage] = placed.Value;
                    else if (TaggedDefaults.TryStruct(classes,typeDefaults,"Root"+(root+1)+"Timing","cRootTiming",stage,out var raw))
                        tree.timing[root,stage] = new Vector4(BitConverter.ToSingle(raw,0),BitConverter.ToSingle(raw,4),
                            BitConverter.ToSingle(raw,8),BitConverter.ToSingle(raw,12));
                }
            model.SetIdle(properties.AnimSequence);
            var controller = Array.Find(classes.Exports, e => e.Name == "WhompWRController" && classes.ClassName(e) == "Class");
            for (int i = 0; i < 3; i++)
            {
                TaggedDefaults.TryFloat(classes, controller, "ColTime1", out tree.upContact[i], i);
                TaggedDefaults.TryFloat(classes, controller, "ColTime2", out tree.downContact[i], i);
            }
            // The crash set and the playable set have duplicate root tags. Resolve each against its own tree.
            var otherTrees = new List<Vector3>();
            foreach (var item in LevelActors.InLevel(map))
                if (item != actor && map.ClassName(item) == "WhompingWillow")
                    otherTrees.Add(ActorProperties.Read(map,item).Position);
            var parent = model.transform.parent.parent;
            foreach (var item in LevelActors.InLevel(map))
            {
                string type = map.ClassName(item);
                if (type != "BlockAll" && type != "BlockPlayer" && type != "GenericColObj") continue;
                var p = ActorProperties.Read(map, item);
                Vector3 offset = p.Position-properties.Position;
                if (otherTrees.Exists(pos => (p.Position-pos).sqrMagnitude < offset.sqrMagnitude)) continue;
                Collider collider;
                if (type == "GenericColObj")
                    collider = MapBlockers.Create(parent, item.Name, p, true);
                else if (!parent.GetComponent<MapSceneContents>().Blockers.TryGet(item.Name, out collider))
                    continue;
                const string prefix = "BlockPlayerRoot";
                if (p.Tag.StartsWith(prefix, StringComparison.Ordinal) && p.Tag.Length == prefix.Length+3)
                    tree.roots[p.Tag[prefix.Length]-'1',p.Tag[prefix.Length+2]-'1'] = collider;
            }
        }

        private void Start()
        {
            sounds = GetComponentInParent<MapSoundEffects>();
            particles = GetComponentInParent<MapParticleEffects>();
            vitality = GetComponentInParent<MapSavePoints>();
            if (player) movement = player.GetComponent<PreviewMovement>();
            for (int i = 0; i < 3; i++)
                if (roots[i,1] && player && timing[i,0].x > 0)
                {
                    rootSounds[i] = roots[i,1].gameObject.AddComponent<AudioSource>();
                    rootSounds[i].spatialBlend = 1;
                    rootSounds[i].playOnAwake = false;
                    StartCoroutine(Thrash(i));
                }
        }

        private void LateUpdate()
        {
            if (!vitality || !movement || !movement.isActiveAndEnabled || !player.enabled || !player.isGrounded) return;
            const float unit = .0254f;
            var center = player.transform.TransformPoint(player.center);
            for (int root = 0; root < 3; root++)
            {
                if (motion[root].phase == Phase.Waiting) continue;
                for (int i = 0; i < 3; i++)
                {
                    if (!(roots[root,i] is BoxCollider box) || !box.enabled) continue;
                    var axes = box.transform;
                    var delta = center - axes.TransformPoint(box.center);
                    if (delta.sqrMagnitude > 200f * 200f * unit * unit) continue;
                    // Unreal X is Unity forward. WhompWRController checks two slabs and a 3-D range.
                    float along = Vector3.Dot(delta, axes.forward);
                    // PhysX separates the controller from a blocking box by its skin at contact.
                    float contactRadius = player.radius + player.skinWidth + box.contactOffset;
                    if (Mathf.Abs(along) > box.size.z * .5f + contactRadius ||
                        Mathf.Abs(Vector3.Dot(delta, axes.right)) > box.size.x * .5f + contactRadius) continue;
                    var velocity = ((along > 0 ? axes.forward : -axes.forward) + Vector3.up) * (200f * unit);
                    if (!movement.TryRootKnockback(velocity)) return;
                    int applied = vitality.Hurt(damage[root]);
                    Debug.Log($"Willow root {root + 1} hit via {box.name}: damage={applied}, velocity={velocity:F3}");
                    return;
                }
            }
        }

        internal bool ReceiveTrigger(string tag)
        {
            bool all = string.Equals(eventTag,tag,StringComparison.OrdinalIgnoreCase);
            bool handled = false;
            for (int i = 0; i < 3; i++)
                if (all || string.Equals("Root"+(i+1)+"Tag",tag,StringComparison.OrdinalIgnoreCase))
                {
                    motion[i].disabled = true;
                    handled = true;
                }
            return handled;
        }

        private IEnumerator Thrash(int root)
        {
            string bone = "Root" + (root+1);
            string up = bone+"Up", down = bone+"Down";
            var middle = roots[root,1].transform;
            var state = motion[root];
            // MapBookSnapshot restores the map before Start runs. Recreate the saved pose during either hold.
            if (state.phase == Phase.Raised || state.phase == Phase.Lowered)
            {
                bool raised = state.phase == Phase.Raised;
                string clip = raised ? bone+"Loop" : down;
                if (model.PlayBoneSequence(bone,clip,false,1,0,null))
                    model.GetComponent<CutsceneBoneAnimation>().Seek(bone, raised ?
                        Mathf.Max(0,timing[root,state.stage].y-state.wait) : model.SequenceDuration(clip));
                for (int i=0; i<3; i++) if (roots[root,i]) roots[root,i].enabled = !raised;
            }
            while (true)
            {
                var step = timing[root,state.stage];
                if (step.x <= 0 || step.z <= 0) yield break;
                if (state.phase == Phase.Waiting)
                {
                    if (state.disabled) yield break;
                    Vector3 delta = player.transform.position-middle.position;
                    if (delta.x*delta.x + delta.z*delta.z >= 12.7f*12.7f)
                    {
                        yield return new WaitForSeconds(.5f);
                        continue;
                    }
                    sounds?.PlayAt(rootSounds[root],"Adv1Willow.Root_up_creak"+Random.Range(1,4),Random.Range(.4f,.5f),Random.Range(.8f,1.2f));
                    state.phase = Phase.Raising;
                    state.progress = 0;
                    state.tween = .1f;
                }
                if (state.phase == Phase.Raising)
                {
                    yield return Stroke(root,bone,up,step.x,true);
                    model.PlayBoneSequence(bone,bone+"Loop",false,1,.1f,null);
                    state.phase = Phase.Raised;
                    state.wait = step.y;
                }
                if (state.phase == Phase.Raised)
                {
                    while (state.wait > 0) { yield return null; state.wait -= Time.deltaTime; }
                    sounds?.PlayAt(rootSounds[root],"Adv1Willow.whomp06",Random.Range(.8f,1f),Random.Range(.7f,.8f));
                    state.phase = Phase.Lowering;
                    state.struck = false;
                    state.progress = 0;
                    state.tween = .1f;
                }
                if (state.phase == Phase.Lowering)
                {
                    yield return Stroke(root,bone,down,step.z,false);
                    state.phase = Phase.Lowered;
                    state.wait = step.w;
                }
                while (state.wait > 0) { yield return null; state.wait -= Time.deltaTime; }
                state.stage++;
                if (state.stage == 10 || timing[root,state.stage].x == 0) state.stage = 0;
                state.phase = Phase.Waiting;
            }
        }

        private void GroundStrike(int root)
        {
            sounds?.PlayAt(rootSounds[root],"Adv1Willow.Big_whomp"+Random.Range(2,5),1,Random.Range(.6f,.8f));
            sounds?.PlayAt(rootSounds[root],"Ch2Skurge.big_block_fall",.6f,Random.Range(.5f,.7f));
            var box = roots[root,0] as BoxCollider;
            if (!box || !particles) return;
            var forward = box.transform.forward;
            if (Vector3.Dot(player.transform.position-box.transform.position,forward)<0) forward = -forward;
            Vector3 offset = forward*box.size.z*.25f-box.transform.up*box.size.y*.5f;
            for (int i=0; i<3; i++)
            {
                int count = i==0 ? 3 : i==1 ? Random.Range(2,4) : 1;
                for (int j=0; j<count; j++)
                {
                    int roll = Random.Range(0,100);
                    string name = roll>60 ? "DustCloud03_med" : roll>45 ? "DustCloud01_tiny" :
                        roll>30 ? "DustCloud02_small" : roll>15 ? "DustCloud05_lrg" : "DustCloud04_med";
                    particles.SpawnAt(name,roots[root,i].transform.position+offset+box.transform.right*box.size.x*Random.Range(-.5f,.5f));
                }
            }
        }

        private IEnumerator Stroke(int root, string bone, string clip, float rate, bool raising)
        {
            var state = motion[root];
            if (!raising && state.struck) rate = 1;
            float duration = model.SequenceDuration(clip);
            if (duration <= 0 || !model.PlayBoneSequence(bone,clip,false,rate,.1f,null)) yield break;
            model.GetComponent<CutsceneBoneAnimation>().Seek(bone,.1f-state.tween+state.progress/rate);
            while (state.progress < duration)
            {
                float phase = state.progress / duration;
                for (int i = 0; i < 3; i++)
                    if (roots[root,i]) roots[root,i].enabled = raising ? phase < upContact[i] : phase > downContact[i];
                if (!raising && phase > 3f/9f && !state.struck)
                {
                    state.struck = true;
                    GroundStrike(root);
                    model.GetComponent<CutsceneBoneAnimation>().SetRate(bone,1);
                    rate = 1;
                }
                yield return null;
                float dt = Time.deltaTime;
                float blend = Mathf.Min(dt,state.tween);
                state.tween -= blend;
                state.progress += (dt-blend)*rate;
            }
            for (int i = 0; i < 3; i++) if (roots[root,i]) roots[root,i].enabled = !raising;
        }
    }
}
