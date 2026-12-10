using Hp2.Preview;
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

        internal void Initialize(Rigidbody rigidbody, ParticleMotion.World chestWorld)
        {
            body = rigidbody;
            gravityWorld = chestWorld;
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
