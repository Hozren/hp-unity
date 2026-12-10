using System;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class SleepingGoyle : MonoBehaviour
    {
        private ActorProperties data;
        private PreviewMovement player;
        private CharacterController body;
        private MapMusic music;
        private Action<MapTransition> travel;
        private CharacterModel model;
        private bool picking, waking;
        private int wakeLevel;

        internal static void Install(UnrealPackage map, Transform root, string state, MapMusic music, Action<MapTransition> travel)
        {
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "SleepingGoyle") continue;
                var data = new MapLightSettings(map).Read(actor);
                var placed = root.Find(actor.Name);
                if (!placed || !data.PresentIn(state) || string.IsNullOrEmpty(data.NextLevelName)) continue;
                var goyle = placed.gameObject.AddComponent<SleepingGoyle>();
                goyle.player = root.GetComponentInChildren<PreviewMovement>(true);
                goyle.body = root.GetComponentInChildren<CharacterController>(true);
                goyle.data = data;
                goyle.music = music;
                goyle.travel = travel;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                goyle.model = model;
                model.SetIdle("Goyle_sleeping");
                var hand = Array.Find(model.Bones, bone => bone.name.Equals("RightHand", StringComparison.OrdinalIgnoreCase));
                if (!hand) continue;
                string system = Path.Combine(Path.GetDirectoryName(map.Path), "../System");
                var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
                foreach (string file in new[] {"HProps.u", "HPModels.u"})
                {
                    var source = UnrealPackage.Open(Path.Combine(system, file));
                    if (!new ClassModelCatalog(game, source).TryFind("ChickenLeg", out var mesh)) continue;
                    var leg = CharacterModel.Create(source, mesh, hand);
                    var appearance = new PlacedModelDefaults(game, source).Get("HGame", "ChickenLeg");
                    leg.transform.localScale = Vector3.one * appearance.DrawScale;
                    var settings = new ActorProperties();
                    root.GetComponent<WorldCharacterModels>()?.DressModel(leg, appearance, settings);
                    root.GetComponent<WorldLights>()?.RegisterModel(leg, hand, settings);
                    break;
                }
            }
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            if (picking || waking || !player || !player.enabled || !body || !body.enabled) return;
            if (!TriggerVolume.Overlaps(data, body.transform.TransformPoint(body.center), body.radius + body.skinWidth, body.height * .5f)) return;
            var visual = player.GetComponent<PlayableHarryVisual>();
            if (!visual || !visual.Model) return;
            picking = true;
            player.PickingIngredient = true;
            if (music) music.PlayScriptTrack("sm_Ingredient_Success_Music", 0f);
            if (!visual.Model.PlaySequence("PickBitOfGoyle", false, 1f, .2f, Finish))
            {
                Debug.LogError("Missing Harry animation PickBitOfGoyle", this);
                player.PickingIngredient = false;
                enabled = false;
            }
        }

        internal void PigWakeGoyle()
        {
            if (picking || waking || !model || !body) return;
            var director = GetComponentInParent<CutsceneDirector>();
            if (director && (director.PlayerCaptured || director.HoldsActor(data.CutName) || director.HoldsActor(name)))
                return;
            waking = true;
            AdvanceWake();
        }

        private void AdvanceWake()
        {
            wakeLevel++;
            if (wakeLevel >= 4)
            {
                PlayWakeAnimation("Goyle_WakeUp", () => PlayWakeAnimation("Goyle_SitUp_Idle", BustHarry));
                return;
            }
            PlayWakeAnimation("Goyle_Groggy", () =>
            {
                var distance = body.transform.TransformPoint(body.center) - transform.position;
                float range = data.GoyleWakeDistance * .0254f;
                if (distance.sqrMagnitude <= range * range) AdvanceWake();
                else ReturnToSleep();
            });
        }

        private void PlayWakeAnimation(string animation, Action next)
        {
            if (!model.PlaySequence(animation, onFinished: next)) next();
        }

        private void BustHarry()
        {
            var map = GetComponentInParent<MapPreview>();
            if (!map || !CampaignSaves.Respawn(map))
            {
                wakeLevel = 0;
                ReturnToSleep();
            }
        }

        private void ReturnToSleep()
        {
            waking = false;
            model.ResumeIdle();
        }

        private void Finish()
        {
            Debug.Log($"Harry finished PickBitOfGoyle at {name}, travelling to {data.NextLevelName}");
            travel(new MapTransition {Name=name, Destination=data.NextLevelName});
        }
    }
}
