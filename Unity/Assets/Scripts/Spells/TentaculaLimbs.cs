using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed partial class TentaculaMotion
    {
        private static readonly int[][] LimbBones =
        {
            Array.Empty<int>(), new[] { 0 }, new[] { 0, 4 }, new[] { 0, 3, 5 }, new[] { 0, 2, 4, 6 }
        };

        private enum LimbPose { Idle, Attack, Stun, Stunned, Wake, Severed, Twitch, BackToIdle }

        [Serializable] private sealed class LimbSnapshot
        {
            public LimbPose pose;
            public float wait, headWait, contactWait;
            public bool headTouch;
            public string visual;
        }

        private sealed class Limb
        {
            public Transform Root, Anchor, HitBone, Head;
            public CharacterModel Model;
            public LimbPose Pose;
            public float Due, Scale, HeadUntil, ContactAt;
            public bool HeadTouch;
            public bool Detached => Pose == LimbPose.Severed || Pose == LimbPose.Twitch;
            public bool Attached => !Detached && Root.gameObject.activeSelf;
            public bool CanStun => Pose == LimbPose.Idle || Pose == LimbPose.Attack || Pose == LimbPose.BackToIdle;
            public bool CanSever => Attached && CanStun;
        }

        private sealed class LimbAssets
        {
            public readonly UnrealPackage Models;
            public readonly PackageExport Mesh;
            public readonly ActorProperties Target;
            public readonly float DrawScale;

            public LimbAssets(UnrealPackage map, MapLightSettings settings)
            {
                string system = Path.Combine(Path.GetDirectoryName(map.Path), "..", "System");
                var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
                Models = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
                new ClassModelCatalog(game, Models).TryFind("TentaculaLimb", out Mesh);
                int target = Array.FindIndex(game.Exports, export => export.ClassIndex == 0 &&
                    string.Equals(export.Name, "TentaculaSpell", StringComparison.OrdinalIgnoreCase));
                if (target >= 0) Target = settings.Resolve(game, target + 1);
                var engine = UnrealPackage.Open(Path.Combine(system, "Engine.u"));
                DrawScale = new PlacedModelDefaults(game, Models, engine).Get("HGame", "TentaculaLimb").DrawScale;
            }
        }

        private Limb[] limbs = Array.Empty<Limb>();
        private Transform limbWorldRoot;
        private Vector2 limbIdle, limbStun;
        private int limbDamage;
        private float headRadius, headHalfHeight;

        private void InstallLimbs(LimbAssets assets, Transform root, SpellInteraction spells, ActorProperties data, float scale)
        {
            if (assets.Mesh == null) return;
            limbWorldRoot = root;
            limbIdle = data.TentaculaLimbIdle;
            limbStun = data.TentaculaLimbStun;
            limbDamage = data.TentaculaLimbDamage;
            headRadius = 18f * .0254f * scale;
            headHalfHeight = 8f * .0254f * scale;
            int[] boneIndices = LimbBones[Mathf.Clamp(data.TentaculaLimbs, 1, LimbBones.Length - 1)];
            var installed = new List<Limb>(boneIndices.Length);
            foreach (int index in boneIndices)
            {
                if (index >= model.Bones.Length) continue;
                var anchor = model.Bones[index];
                var limbRoot = new GameObject(name + " limb " + index).transform;
                var limbModel = CharacterModel.Create(assets.Models, assets.Mesh, limbRoot);
                var limb = new Limb
                {
                    Root = limbRoot, Anchor = anchor, Model = limbModel, Scale = assets.DrawScale * scale,
                    HitBone = Array.Find(limbModel.Bones, bone => bone.name.Equals("Bone_Tent04", StringComparison.OrdinalIgnoreCase)) ?? limbRoot,
                    Head = Array.Find(limbModel.Bones, bone => bone.name.Equals("Head", StringComparison.OrdinalIgnoreCase)) ?? limbRoot,
                    ContactAt = Time.time + .2f
                };
                PlaceLimb(limb, anchor);
                EnterLimb(limb, LimbPose.Idle, "Idle", true, LimbWait(limbIdle));
                limbRoot.gameObject.SetActive(false);
                installed.Add(limb);
                if (assets.Target == null || assets.Target.VulnerableToSpell == 0) continue;
                var target = assets.Target.CloneLighting();
                target.ProjTarget = target.CollideActors = true;
                // An attached limb can be aimed at during stun and wake, but Diffindo passes through it.
                spells.RegisterSpawned(limbRoot.name, target, _ => SeverLimb(limb),
                    () => limb.HitBone.position, () => limb.Attached, () => limb.CanSever);
            }
            limbs = installed.ToArray();
        }

        private static void PlaceLimb(Limb limb, Transform parent)
        {
            limb.Root.SetParent(parent, true);
            Vector3 inheritedScale = parent.lossyScale;
            limb.Root.localScale = new Vector3(
                limb.Scale / Mathf.Max(.001f, Mathf.Abs(inheritedScale.x)),
                limb.Scale / Mathf.Max(.001f, Mathf.Abs(inheritedScale.y)),
                limb.Scale / Mathf.Max(.001f, Mathf.Abs(inheritedScale.z)));
            if (parent == limb.Anchor)
                limb.Root.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        private void StunLimbs()
        {
            foreach (var limb in limbs)
                if (limb.CanStun)
                {
                    PlayOuch(limb.Root.position);
                    EnterLimb(limb, LimbPose.Stun, "stun");
                }
        }

        private bool SeverLimb(Limb limb)
        {
            if (!limb.CanSever) return false;
            float yaw = limb.Root.eulerAngles.y;
            PlaceLimb(limb, limbWorldRoot);
            limb.Root.rotation = Quaternion.Euler(0f, yaw, 0f);
            limb.HeadUntil = Time.time + 1f;
            PlayOuch(limb.Root.position);
            EnterLimb(limb, LimbPose.Severed, "Die");
            return true;
        }

        private void UpdateLimbs()
        {
            if (limbs.Length == 0) return;
            float range = player ? Vector3.Distance(player.position, transform.position) : float.PositiveInfinity;
            bool near = range <= attachDistance;
            bool mayAttack = near && pose != Pose.Stunned && range <= stopDistance;
            Limb candidate = null;
            float closest = float.PositiveInfinity;
            foreach (var limb in limbs)
            {
                if (!limb.Detached)
                {
                    if (limb.Root.gameObject.activeSelf != near) limb.Root.gameObject.SetActive(near);
                    if (!near)
                    {
                        limb.HeadTouch = false;
                        continue;
                    }
                }

                UpdateHeadContact(limb);
                if (Time.time >= limb.Due) AdvanceLimb(limb);
                if (limb.Pose == LimbPose.Attack) mayAttack = false;
                if (!mayAttack || limb.Pose != LimbPose.Idle || Time.time < limb.Due) continue;
                float distance = (limb.HitBone.position - player.position).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                candidate = limb;
            }
            if (mayAttack && candidate != null) EnterLimb(candidate, LimbPose.Attack, "attack");
        }

        private void UpdateHeadContact(Limb limb)
        {
            bool touching = (!limb.Detached || Time.time <= limb.HeadUntil) &&
                TouchesHarry(limb.Head.position, headRadius, headHalfHeight);
            bool entered = touching && !limb.HeadTouch;
            limb.HeadTouch = touching;
            if (!entered) return;
            if (limbDamage > 0 && Time.time > limb.ContactAt)
            {
                limb.ContactAt = Time.time + .2f;
                MapSavePoints.Current?.Hurt(limbDamage);
            }
            if (limb.Pose == LimbPose.Attack || limb.Pose == LimbPose.Wake || limb.Pose == LimbPose.Idle)
                EnterLimb(limb, LimbPose.BackToIdle, "Idle", tween: .5f);
        }

        private void AdvanceLimb(Limb limb)
        {
            switch (limb.Pose)
            {
                case LimbPose.Attack:
                case LimbPose.Wake:
                case LimbPose.BackToIdle:
                    EnterLimb(limb, LimbPose.Idle, "Idle", true, LimbWait(limbIdle));
                    break;
                case LimbPose.Stun:
                    if (UnityEngine.Random.Range(0, 8) == 0)
                        sounds?.PlaySpatial(limb.Root.position, "Critters_sfx.VT_big_wilt", 1600f * .0254f, 2f);
                    float delay = TimeToLoopEnd(limb.Model, "Stunned", LimbWait(limbStun));
                    EnterLimb(limb, LimbPose.Stunned, "Stunned", true, delay);
                    break;
                case LimbPose.Stunned:
                    EnterLimb(limb, LimbPose.Wake, "wake");
                    break;
                case LimbPose.Severed:
                    EnterLimb(limb, LimbPose.Twitch, "twitch", true);
                    break;
            }
        }

        private static float LimbWait(Vector2 range) =>
            Mathf.Max(.01f, UnityEngine.Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y)));

        private static void EnterLimb(Limb limb, LimbPose pose, string clip, bool loop = false,
            float rest = 0f, float tween = 0f)
        {
            limb.Pose = pose;
            limb.Model.PlaySequence(clip, loop, tween: tween, holdAtEnd: !loop);
            limb.Due = Time.time + (loop ? rest : limb.Model.SequenceDuration(clip) + tween);
        }

        private LimbSnapshot[] CaptureLimbs()
        {
            return Array.ConvertAll(limbs, limb => new LimbSnapshot
            {
                pose = limb.Pose, wait = Mathf.Max(0f, limb.Due - Time.time),
                visual = limb.Model.CaptureVisualState(),
                headWait = Mathf.Max(0f, limb.HeadUntil - Time.time), headTouch = limb.HeadTouch,
                contactWait = Mathf.Max(0f, limb.ContactAt - Time.time)
            });
        }

        private void RestoreLimbs(LimbSnapshot[] saved)
        {
            if (saved == null) return;
            for (int i = 0; i < Mathf.Min(saved.Length, limbs.Length); i++)
            {
                var row = saved[i];
                if (row == null || string.IsNullOrEmpty(row.visual)) continue;
                var limb = limbs[i];
                limb.Pose = row.pose;
                limb.Due = Time.time + row.wait;
                limb.HeadUntil = Time.time + row.headWait;
                limb.HeadTouch = row.headTouch;
                limb.ContactAt = Time.time + row.contactWait;
                PlaceLimb(limb, limb.Detached ? limbWorldRoot : limb.Anchor);
                limb.Model.RestoreCheckpoint(row.visual);
            }
        }
    }
}
