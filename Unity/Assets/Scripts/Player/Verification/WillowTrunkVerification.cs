using System.Collections;
using System.Collections.Generic;
using System.IO;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Player.Verification
{
    // This probe drives Harry's normal capsule and receives contacts on that same controller.
    internal sealed class WillowTrunkVerification : MonoBehaviour
    {
        public static void Install(MapPreview preview)
        {
            string folder = CampaignPlayer.Option("--verify-willow-trunk");
            if (folder == null || !string.Equals(Path.GetFileNameWithoutExtension(preview.MapPath),
                "Adv1Willow", System.StringComparison.OrdinalIgnoreCase)) return;
            var player = preview.GetComponentInChildren<PreviewMovement>();
            if (!player || player.GetComponent<WillowTrunkVerification>()) return;
            Directory.CreateDirectory(folder);
            Application.runInBackground = true;
            var run = player.gameObject.AddComponent<WillowTrunkVerification>();
            run.folder = folder;
            run.movement = player;
            run.controller = player.GetComponent<CharacterController>();
            run.trunk = player.GetComponentInParent<MapSceneContents>().transform.Find("BlockAll7");
            player.ReplayInput = true;
        }

        private PreviewMovement movement;
        private CharacterController controller;
        private Transform trunk;
        private string folder;
        private float time, lastMotion, distance, minDistance;
        private Vector3 start, previous, firstContact;
        private Collider obstacle, floor;
        private bool walking, done;
        private readonly HashSet<Collider> contacts = new HashSet<Collider>();

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y > .7f) floor = hit.collider;
            if (!walking || Mathf.Abs(hit.normal.y) > .45f) return;
            if (contacts.Add(hit.collider))
                Debug.Log($"TRUNK_CONTACT {hit.collider.name} point={hit.point:F3} normal={hit.normal:F3} bounds={hit.collider.bounds}");
            if (!obstacle) firstContact = transform.position;
            obstacle = hit.collider;
        }

        private void Update()
        {
            if (done || !movement || !trunk || !movement.enabled || !controller.enabled) return;
            time += Time.deltaTime;
            var pos = transform.position;
            var direction = Vector3.ProjectOnPlane(trunk.position - pos, Vector3.up);
            if (!walking)
            {
                float turn = Vector3.SignedAngle(transform.forward, direction, Vector3.up);
                movement.ApplyInput(Vector2.zero, false, Mathf.Clamp(turn * .1f,-2f,2f), 0, Time.deltaTime);
                if (time < 1.5f || !controller.isGrounded || Mathf.Abs(turn) > 2) return;
                start = previous = pos;
                walking = true;
                time = lastMotion = 0;
                minDistance = direction.magnitude;
                ScreenCapture.CaptureScreenshot(Path.Combine(folder,"Approach.png"));
                Debug.Log($"TRUNK_START player={pos:F3} floor={floor?.name} controllerRadius={controller.radius:F3} center={trunk.position:F3} distance={direction.magnitude:F3}");
            }
            var local = transform.InverseTransformDirection(direction.normalized);
            movement.ApplyInput(new Vector2(local.x,local.z),false,0,0,Time.deltaTime);
            pos = transform.position;
            float travel = Vector3.ProjectOnPlane(pos-previous,Vector3.up).magnitude;
            if (travel > .002f) lastMotion = time;
            distance += travel;
            previous = pos;
            minDistance = Mathf.Min(minDistance, Vector3.ProjectOnPlane(pos-trunk.position,Vector3.up).magnitude);
            if (time < 6) return;
            done = true;
            float stable = time-lastMotion;
            bool passed = obstacle && stable >= 1.5f && controller.isGrounded && distance > .25f && minDistance > 1f;
            Debug.Log($"TRUNK_RESULT passed={passed} start={start:F3} stop={pos:F3} travelled={distance:F3} firstContact={firstContact:F3} obstacle={obstacle?.name} floor={floor?.name} distanceToCenter={minDistance:F3} pushingWithoutMotion={stable:F2} grounded={controller.isGrounded}");
            StartCoroutine(Finish(passed));
        }

        private IEnumerator Finish(bool passed)
        {
            yield return new WaitForEndOfFrame();
            var pixels = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder,"Contact.png"),pixels.EncodeToPNG()); }
            finally { Destroy(pixels); }
            Application.Quit(passed ? 0 : 2);
        }
    }
}
