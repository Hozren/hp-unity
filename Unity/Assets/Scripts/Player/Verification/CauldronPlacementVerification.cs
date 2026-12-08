using System;
using System.Collections;
using System.IO;
using System.Linq;
using Hp2.Models;
using Hp2.Preview;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Player
{
    internal sealed class CauldronPlacementVerification : MonoBehaviour
    {
        [Serializable] private sealed class Plan
        {
            public string map;
            public Row[] rows;
            public bool goldRoom;
            public string brewAt;
        }

        [Serializable] private sealed class Row
        {
            public string actor, kind, mesh;
            public Vector3 position, rotation;
            public float floor;
        }

        [Serializable] private sealed class ContainerState
        {
            public bool opened, openingContainer, dispensing;
            public int nextDrop;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            string plan = Environment.GetEnvironmentVariable("HP2_CAULDRON_QA_PLAN");
            if (string.IsNullOrEmpty(plan)) return;
            var probe = new GameObject("Cauldron placement verification").AddComponent<CauldronPlacementVerification>();
            probe.StartCoroutine(probe.Verify(plan));
        }

        private IEnumerator Verify(string path)
        {
            var checks = Run(path);
            while (true)
            {
                try
                {
                    if (!checks.MoveNext()) break;
                }
                catch (Exception error)
                {
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
                yield return checks.Current;
            }
            Application.Quit(0);
        }

        private static IEnumerator Run(string path)
        {
            var plan = JsonUtility.FromJson<Plan>(File.ReadAllText(path));
            var preview = FindFirstObjectByType<MapPreview>();
            var scene = preview ? preview.GetComponentInChildren<MapSceneContents>() : null;
            float timeout = Time.realtimeSinceStartup + 45f;
            while (!scene && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
                preview = FindFirstObjectByType<MapPreview>();
                scene = preview ? preview.GetComponentInChildren<MapSceneContents>() : null;
            }
            Require(scene && scene.name == plan.map, "Expected map " + plan.map);
            yield return new WaitForEndOfFrame();

            var baked = new Mesh();
            try
            {
                foreach (var row in plan.rows) CheckPlacement(scene.transform, row, baked);
            }
            finally { Destroy(baked); }

            if (plan.goldRoom)
            {
                var player = scene.Player;
                var movement = player.GetComponent<PreviewMovement>();
                if (movement) movement.ReplayInput = true;
                var camera = player.GetComponentInChildren<Camera>();
                var follow = camera.GetComponent<StandardFollowCamera>();
                if (follow) follow.enabled = false;
                var pots = new[] { scene.transform.Find("bronzecauldron0"), scene.transform.Find("bronzecauldron1") };
                var center = (pots[0].position + pots[1].position) * .5f;
                player.enabled = false;
                player.transform.SetPositionAndRotation(center + new Vector3(0f, player.height * .5f, -3.2f), Quaternion.identity);
                camera.transform.SetPositionAndRotation(center + new Vector3(0f, 2.8f, -6.5f),
                    Quaternion.LookRotation(new Vector3(0f, -2.2f, 6.5f)));
                yield return new WaitForEndOfFrame();
                var output = Path.GetDirectoryName(path);
                Require(CampaignPlayer.WriteCameraFrame(camera, Path.Combine(output, "gold-room-before.png")) == 0, "Gold room capture failed");
                var spells = scene.GetComponent<SpellInteraction>();
                spells.ReplayInput = true;
                foreach (var pot in pots)
                {
                    var model = pot.GetComponentInChildren<CharacterModel>();
                    var aim = model.Renderer.bounds.center;
                    var towardCarpet = Vector3.ProjectOnPlane(center - pot.position, Vector3.up).normalized;
                    var origin = aim + towardCarpet * 2f + Vector3.up * .6f;
                    Require(spells.Cast(new Ray(origin, aim - origin), Time.timeAsDouble, out var hit) && hit == pot.name,
                        "Flipendo did not select " + pot.name);
                    var target = pot.GetComponent<PlacedSpellTargets>();
                    timeout = Time.realtimeSinceStartup + 8f;
                    ContainerState state;
                    do
                    {
                        yield return null;
                        spells.Advance(Time.timeAsDouble);
                        state = JsonUtility.FromJson<ContainerState>(target.CaptureCheckpoint());
                    } while ((!state.opened || state.openingContainer || state.dispensing) && Time.realtimeSinceStartup < timeout);
                    Require(state.opened && !state.openingContainer && !state.dispensing, "Flipendo did not finish opening " + pot.name);
                    Require(state.nextDrop == (pot == pots[0] ? 1 : 3), "Incorrect number of beans from " + pot.name);
                }
                yield return new WaitForEndOfFrame();
                Require(CampaignPlayer.WriteCameraFrame(camera, Path.Combine(output, "gold-room-after.png")) == 0, "Open cauldrons capture failed");
            }
            if (!string.IsNullOrEmpty(plan.brewAt))
            {
                var row = Array.Find(plan.rows, entry => entry.actor == plan.brewAt);
                var player = scene.Player;
                var movement = player.GetComponent<PreviewMovement>();
                movement.ReplayInput = true;
                preview.State.RestorePotions(Array.Empty<string>(), 1, 1, 0);
                player.enabled = false;
                var near = row.position + Vector3.right * .7f;
                near.y = row.floor + player.height * .5f + .03f;
                player.transform.position = near - player.center;
                player.enabled = true;
                Physics.SyncTransforms();
                timeout = Time.realtimeSinceStartup + 10f;
                while ((preview.State.WiggenwellPotions == 0 || movement.MixingPotion) && Time.realtimeSinceStartup < timeout)
                    yield return null;
                Require(preview.State.WiggenwellPotions == 1 && !movement.MixingPotion, "Wiggenweld brewing did not finish");
                float feet = player.transform.TransformPoint(player.center).y - player.height * .5f;
                Require(feet >= row.floor - .05f, "Harry ended brewing below the floor");
                Debug.Log($"CAULDRON QA WIGGENWELD {row.actor} feet={feet:F3}, floor={row.floor:F3}");
            }
            Debug.Log($"CAULDRON QA PASS {plan.map} {plan.rows.Length}");
        }

        private static void CheckPlacement(Transform root, Row row, Mesh baked)
        {
            var actor = root.Find(row.actor);
            Require(actor && actor.gameObject.activeInHierarchy, "Missing actor " + row.actor);
            var model = actor.GetComponentInChildren<CharacterModel>();
            Require(model && model.Renderer.enabled && model.Renderer.sharedMesh.name == row.mesh, "Missing model " + row.actor);
            Require(Vector3.Distance(actor.position, row.position) < .02f, "Incorrect position " + row.actor);
            Require(Quaternion.Angle(actor.rotation, Quaternion.Euler(row.rotation)) < .2f, "Incorrect rotation " + row.actor);
            model.Renderer.BakeMesh(baked, false);
            var matrix = model.Renderer.transform.localToWorldMatrix;
            var heights = baked.vertices.Select(vertex => matrix.MultiplyPoint3x4(vertex).y).ToArray();
            Require(heights.Max() > row.floor + .15f, "Buried model " + row.actor);
            if (row.kind == "flipendo")
            {
                Require(Mathf.Abs(heights.Min() - actor.position.y) < .04f, "Incorrect visual pivot " + row.actor);
                Require(actor.GetComponent<PlacedSpellTargets>(), "Missing Flipendo target " + row.actor);
            }
            if (row.kind == "mixing") Require(actor.GetComponent<MixingCauldrons>(), "Missing mixing cauldron " + row.actor);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
