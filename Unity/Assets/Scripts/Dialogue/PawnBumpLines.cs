using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Dialogue
{
    internal sealed partial class PawnBumpLines : MonoBehaviour
    {
        private sealed class Speaker
        {
            public string Set, Prefix, CutName, AlarmEvent;
            public string[] AlarmLines, AlarmAnimations;
            public float Radius, Height, NextBump = .75f;
            public float ContactRadius, ContactHeight;
            public int Line, LastRandom = 99;
            public int ContactFrame = -2;
            public bool Random, Inside, Collides, CouldWatchForHarry, UseBumpLines;
            public CapsuleCollider Body;
        }

        private readonly Dictionary<CharacterModel, Speaker> speakers = new Dictionary<CharacterModel, Speaker>();
        private readonly Dictionary<Collider, Speaker> bodies = new Dictionary<Collider, Speaker>();
        private readonly Dictionary<string, List<string>> sets = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private CharacterController player;
        private PreviewMovement movement;
        private string system;
        private CutsceneDirector director;
        private MapPreview preview;
        private VendorInteractions vendors;
        private CharacterModel speaking;
        private Quaternion returnRotation;
        private int speechAnimation;
        private float speechEnds;
        private string pendingAlarm;

        internal void Initialize(string directory, CharacterController controller)
        {
            system = directory;
            player = controller;
            if (player)
            {
                movement = player.GetComponent<PreviewMovement>();
                player.gameObject.AddComponent<PawnBumpContact>().Owner = this;
            }
        }

        internal void Register(CharacterModel model, PlacedModelDefaults.Settings settings, ActorProperties props,
            string cutName = null, bool useBlocker = true)
        {
            var speaker = new Speaker {
                Set = props.BumpLineSet ?? settings.BumpLineSet, Prefix = props.BumpLinePrefix ?? settings.BumpLinePrefix,
                Random = props.RandomBumpLines ?? settings.RandomBumpLines,
                CutName = cutName,
                Collides = props.BumpCollides ?? settings.BumpCollides,
                CouldWatchForHarry = props.CouldWatchForHarry ?? settings.CouldWatchForHarry,
                UseBumpLines = props.UseBumpLines ?? settings.UseBumpLines,
                AlarmEvent = props.DespawnEvent ?? settings.AlarmEvent,
                AlarmLines = props.AlarmLines,
                AlarmAnimations = props.AlarmAnimations,
                Radius = props.HasCollisionRadiusOverride ? props.CollisionRadius : settings.CollisionRadius,
                Height = props.HasCollisionHeightOverride ? props.CollisionHeight : settings.CollisionHeight
            };
            speakers.Add(model, speaker);
            if (speaker.CouldWatchForHarry) RegisterWatcher(model, speaker, props, settings);
            if (useBlocker && speaker.Collides && (props.BumpBlocksPlayer ?? settings.BumpBlocksPlayer))
            {
                speaker.Body = InstallBlocker(model.transform.parent, speaker.Radius, speaker.Height);
                if (speaker.Body) bodies.Add(speaker.Body, speaker);
            }
        }

        internal void Unregister(CharacterModel model)
        {
            if (!speakers.TryGetValue(model, out var speaker)) return;
            if (speaker.Body) bodies.Remove(speaker.Body);
            speakers.Remove(model);
            watchers.Remove(model);
        }
        internal bool IsSpeaking(CharacterModel model) => speaking == model;

        internal CapsuleCollider BodyFor(CharacterModel model) =>
            speakers.TryGetValue(model, out var speaker) ? speaker.Body : null;

        internal void Contact(Collider body)
        {
            if (body && bodies.TryGetValue(body, out var speaker)) speaker.ContactFrame = Time.frameCount;
        }

        internal static CapsuleCollider InstallBlocker(Transform actor, float radius, float halfHeight)
        {
            const string name = "Pawn body";
            if (radius <= 0f || halfHeight <= 0f) return null;
            var existing = actor.Find(name);
            if (existing) return existing.GetComponent<CapsuleCollider>();
            Vector3 scale = actor.lossyScale;
            if (Mathf.Abs(scale.y) <= .0001f || Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) <= .0001f)
                return null;
            // Keep this movement blocker out of default raycasts, including spell and camera traces.
            var body = new GameObject(name) { layer = Physics.IgnoreRaycastLayer };
            body.transform.SetParent(actor, false);
            var blocker = body.AddComponent<CapsuleCollider>();
            blocker.radius = radius / Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            blocker.height = 2f * halfHeight / Mathf.Abs(scale.y);
            return blocker;
        }

        internal bool Set(CharacterModel model, string property, string value)
        {
            if (!speakers.TryGetValue(model, out var speaker)) return false;
            if (property.Equals("BumpSet",StringComparison.OrdinalIgnoreCase)) speaker.Set = value;
            else if (property.Equals("BumpPrefix",StringComparison.OrdinalIgnoreCase)) speaker.Prefix = value;
            else return false;
            return true;
        }

        private void LoadSets()
        {
            List<string> lines = null;
            foreach (string raw in File.ReadLines(Path.Combine(system, "BumpSet.int")))
            {
                string line = raw.Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    lines = new List<string>();
                    sets[line.Substring(1,line.Length-2)] = lines;
                    continue;
                }
                int split = line.IndexOf('=');
                if (lines != null && split > 4 && line.StartsWith("Line",StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(line.Substring(4,split-4), out int index) && index >= 0)
                {
                    while (lines.Count <= index) lines.Add(null);
                    lines[index] = line.Substring(split+1).Trim();
                }
            }
        }

        private void Update()
        {
            if (!director) director = GetComponent<CutsceneDirector>();
            if (!vendors) vendors = GetComponent<VendorInteractions>();
            if (!preview) preview = GetComponentInParent<MapPreview>();
            if ((speaking || pendingAlarm != null) && Time.time >= speechEnds) EndSpeech();
            if (!player || !player.enabled || !movement) return;
            bool canSpeak = movement.enabled && !movement.NpcAlarm && !Hp2.Player.CampaignPauseMenu.BlocksGameplayInput;
            Vector3 center = player.transform.TransformPoint(player.center);
            if (watchers.Count > 0 && canSpeak && !speaking && preview && director && director.ActiveScripts == 0)
                WatchHarry(center);
            foreach (var pair in speakers)
            {
                var model = pair.Key;
                var speaker = pair.Value;
                bool visible = model && model.gameObject.activeInHierarchy && model.Renderer &&
                    model.Renderer.enabled && model.Opacity > .001f;
                if (speaker.Body) speaker.Body.enabled = visible && speaker.Collides;
                if (!visible || !speaker.Collides)
                {
                    speaker.Inside = false;
                    speaker.ContactRadius = speaker.ContactHeight = 0f;
                    continue;
                }
                Vector3 offset = model.transform.parent.position - center;
                float radius = speaker.Radius + player.radius + player.skinWidth;
                float height = speaker.Height + player.height * .5f;
                float distance = offset.x * offset.x + offset.z * offset.z;
                float vertical = Mathf.Abs(offset.y);
                bool previous = speaker.Inside;
                bool physicalContact = Time.frameCount - speaker.ContactFrame <= 1;
                if (physicalContact)
                {
                    float skin = Mathf.Max(player.skinWidth, Physics.defaultContactOffset);
                    speaker.ContactRadius = Mathf.Sqrt(distance) + skin;
                    speaker.ContactHeight = vertical + skin;
                }
                if (previous)
                {
                    // A capsule can resolve the controller to its skin. Preserve a real hit while
                    // input is captured, until Harry or the NPC moves beyond that contact boundary.
                    radius = Mathf.Max(radius, speaker.ContactRadius);
                    height = Mathf.Max(height, speaker.ContactHeight);
                }
                speaker.Inside = physicalContact || vertical <= height && distance <= radius * radius;
                if (!speaker.Inside) speaker.ContactRadius = speaker.ContactHeight = 0f;
                if (!canSpeak || previous || !speaker.Inside || speaking ||
                    (director && (director.PlayerCaptured || director.HoldsActor(speaker.CutName))) ||
                    (player.isGrounded && vendors && vendors.HandlesBump(model))) continue;
                if (speaker.CouldWatchForHarry && preview?.State?.IsGoyle != true)
                {
                    if (!director || !director.ScriptOwnsCamera) StartAlarm(model, speaker, center);
                }
                else if (speaker.UseBumpLines && Time.time > speaker.NextBump && !string.IsNullOrEmpty(speaker.Set))
                    StartSpeech(model, speaker, center);
            }
        }

        private void StartSpeech(CharacterModel model, Speaker speaker, Vector3 center)
        {
            if (sets.Count == 0) LoadSets();
            string key = string.IsNullOrEmpty(speaker.Prefix) ? speaker.Set : speaker.Prefix + "_" + speaker.Set;
            if (!sets.TryGetValue(key, out var lines) || lines.Count == 0) return;
            int index;
            if (speaker.Random)
            {
                index = UnityEngine.Random.Range(0, lines.Count);
                if (index == speaker.LastRandom)
                {
                    index = (index + 1) % lines.Count;
                    speaker.LastRandom = index;
                }
            }
            else
            {
                index = speaker.Line++;
                if (index >= lines.Count || string.IsNullOrEmpty(lines[index]))
                    index = speaker.Line = 0;
            }
            string line = lines[index];
            if (string.IsNullOrEmpty(line)) return;
            var playback = DialoguePlayback.GetOrCreate(gameObject, Directory.GetParent(system).FullName);
            if (!playback.TryStartBump(line, out float duration)) return;
            BeginReaction(model, center, duration + .5f, "Idle");
            Debug.Log($"NPC bump {model.transform.parent.name} set={key} line={line}");
        }

        private static string PickAlarmOption(string[] options)
        {
            if (options == null) return null;
            int count = Array.FindIndex(options, item => string.IsNullOrEmpty(item) ||
                item.Equals("None", StringComparison.OrdinalIgnoreCase));
            if (count < 0) count = options.Length;
            return count == 0 ? null : options[UnityEngine.Random.Range(0, count)];
        }

        private void StartAlarm(CharacterModel model, Speaker speaker, Vector3 center)
        {
            if (!preview || string.IsNullOrEmpty(speaker.AlarmEvent) ||
                speaker.AlarmEvent.Equals("None", StringComparison.OrdinalIgnoreCase)) return;
            string line = PickAlarmOption(speaker.AlarmLines);
            float duration = .01f;
            if (line != null)
            {
                var playback = DialoguePlayback.GetOrCreate(gameObject, Directory.GetParent(system).FullName);
                if (playback.TryStart(line, out var alarm)) duration = alarm.clip.length;
            }
            movement.NpcAlarm = true;
            ClearPursuit();
            GetComponent<CutsceneLeadActor>()?.StopPatrol(model);
            pendingAlarm = speaker.AlarmEvent;
            BeginReaction(model, center, duration, PickAlarmOption(speaker.AlarmAnimations) ?? "Idle");
            Debug.Log($"NPC caught Harry {model.transform.parent.name} event={pendingAlarm} line={line}");
        }

        private void BeginReaction(CharacterModel model, Vector3 center, float duration, string animation)
        {
            speaking = model;
            speechEnds = Time.time + duration;
            var actor = model.transform.parent;
            returnRotation = actor.rotation;
            Vector3 direction = center - actor.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > .0001f) actor.rotation = Quaternion.LookRotation(direction);
            model.PlaySequence(animation, animation.Equals("Idle", StringComparison.OrdinalIgnoreCase), tween: .5f);
            speechAnimation = model.PlaybackVersion;
        }

        private void EndSpeech()
        {
            if (speaking && speakers.TryGetValue(speaking, out var speaker))
            {
                speaker.NextBump = Time.time + .75f;
                if (speaking.PlaybackVersion == speechAnimation && (!director || !director.HoldsActor(speaker.CutName)))
                {
                    speaking.transform.parent.rotation = returnRotation;
                    speaking.ResumeIdle();
                }
            }
            speaking = null;
            if (pendingAlarm == null) return;
            string tag = pendingAlarm;
            pendingAlarm = null;
            if (movement) movement.NpcAlarm = false;
            if (preview) preview.SendTrigger(tag);
        }

        private void OnDisable()
        {
            if (pendingAlarm != null && movement) movement.NpcAlarm = false;
            pendingAlarm = null;
        }
    }

    internal sealed class PawnBumpContact : MonoBehaviour
    {
        internal PawnBumpLines Owner;

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (Owner) Owner.Contact(hit.collider);
        }
    }
}
