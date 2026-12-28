using Hp2.Preview;
using Hp2.Geometry;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class DroppedWizardCardMotion : MonoBehaviour
    {
        private const float FloorNormal = .86659998f;

        [System.Serializable]
        private sealed class Snapshot
        {
            public bool waiting;
            public bool canReturnToBounce = true;
        }

        private Rigidbody body;
        private ParticleMotion.World gravityWorld;
        private bool waiting;
        private bool canReturnToBounce = true;
        private static readonly bool probe = System.Environment.GetEnvironmentVariable("HP2_DROP_PROBE") != null;
        private float probeAt;
        private bool probeLogged;

        internal void Initialize(Rigidbody rigidbody, ParticleMotion.World chestWorld)
        {
            body = rigidbody;
            gravityWorld = chestWorld;
            probeAt = Time.time + 8f;
            if (gravityWorld != null) body.useGravity = false;
            body.linearDamping = 0f;
            body.maxLinearVelocity = float.MaxValue;
            body.constraints |= RigidbodyConstraints.FreezeRotation;
        }

        private void FixedUpdate()
        {
            if (gravityWorld == null || body.isKinematic || body.IsSleeping()) return;
            // Legacy bBounce retains the half-gravity velocity from the native falling step.
            body.AddForce(gravityWorld.GravityAt(body.position) * .5f, ForceMode.Acceleration);
        }

        private void Update()
        {
            if (!waiting || !canReturnToBounce) return;
            canReturnToBounce = false;
            waiting = false;
        }

        private void LateUpdate()
        {
            if (!probe || probeLogged || !body || Time.time < probeAt) return;
            var renderer = GetComponentInChildren<Renderer>();
            if (!renderer) return;
            float bottom = renderer.bounds.min.y;
            float floor = float.NaN;
            foreach (var hit in Physics.RaycastAll(new Vector3(body.position.x, bottom + 2f, body.position.z),
                         Vector3.down, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (!WorldGeometry.IsWorldCollision(hit.collider) || hit.normal.y < .7f) continue;
                floor = float.IsNaN(floor) ? hit.point.y : Mathf.Max(floor, hit.point.y);
            }
            probeLogged = true;
            Debug.Log($"DROPCARD {name} pos={body.position:F3} bottom={bottom:F3} floor={floor:F3} speed={body.linearVelocity.magnitude:F3}");
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (waiting || body.isKinematic || collision.contactCount == 0) return;
            var incoming = collision.relativeVelocity;
            var normal = collision.GetContact(0).normal;
            if (Vector3.Dot(incoming, normal) > 0f) incoming = -incoming;
            var reflected = Vector3.Reflect(incoming, normal) * .5f;
            if (Vector3.Dot(normal, Vector3.up) > FloorNormal)
            {
                reflected = Vector3.Project(reflected, Vector3.up);
                waiting = true;
            }
            body.linearVelocity = reflected;
        }

        internal string CaptureMotion() => JsonUtility.ToJson(new Snapshot {
            waiting = waiting, canReturnToBounce = canReturnToBounce
        });

        internal void RestoreMotion(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            if (saved == null) return;
            waiting = saved.waiting;
            canReturnToBounce = saved.canReturnToBounce;
        }
    }
}
