using System;
using Hp2.Actors;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class PickupFlight : MonoBehaviour, IMapCheckpoint
    {
        private const byte CameraDestination = 1;
        private const byte HudDestination = 2;

        [Serializable] private sealed class Snapshot
        {
            public Vector3 origin, scale;
            public Quaternion rotation;
            public float elapsed;
        }

        private Transform mapRoot;
        private PickupBanner.Kind icon;
        private byte destination;
        private float duration, started;
        private Action complete;
        private Camera view;
        private Snapshot flight;
        internal bool Busy => flight != null;

        internal static PickupFlight Attach(Transform actor, Transform mapRoot, ActorProperties data,
            PickupBanner.Kind icon, Action complete)
        {
            float duration = data.PickupFlyTo == CameraDestination ? .4f : data.PickupFlyTime;
            if ((data.PickupFlyTo != CameraDestination && data.PickupFlyTo != HudDestination) ||
                !(duration > 0f) || float.IsInfinity(duration)) return null;
            var effect = actor.gameObject.AddComponent<PickupFlight>();
            effect.mapRoot = mapRoot;
            effect.destination = data.PickupFlyTo;
            effect.duration = duration;
            effect.icon = icon;
            effect.complete = complete;
            return effect;
        }

        internal bool Begin()
        {
            if (Busy) return true;
            view = FindView();
            if (!view) return false;
            flight = new Snapshot { origin = transform.position, rotation = transform.rotation, scale = transform.localScale };
            started = Time.time;
            SuspendPhysics();
            return true;
        }

        private Camera FindView()
        {
            foreach (var camera in mapRoot.GetComponentsInChildren<Camera>(true))
                if (camera.isActiveAndEnabled) return camera;
            return null;
        }

        private void SuspendPhysics()
        {
            if (!TryGetComponent<Rigidbody>(out var body)) return;
            body.detectCollisions = false;
            body.isKinematic = true;
        }

        private void Update()
        {
            if (!Busy) return;
            float phase = Mathf.Clamp01((Time.time - started) / duration);
            if (phase >= 1f)
            {
                flight = null;
                complete();
                return;
            }
            if (!view || !view.isActiveAndEnabled) view = FindView();
            if (!view) return;
            float depth = Mathf.Max(.25f, view.nearClipPlane + .1f);
            Vector3 target = view.ViewportToWorldPoint(new Vector3(.5f, .5f, depth));
            if (destination == HudDestination)
            {
                var pixel = PickupBanner.IconRect(icon).center;
                target = view.ScreenToWorldPoint(new Vector3(pixel.x, Screen.height - pixel.y, depth));
            }
            transform.SetPositionAndRotation(Vector3.Lerp(flight.origin, target, phase),
                Quaternion.Slerp(flight.rotation, view.transform.rotation, phase));
            transform.localScale = flight.scale * Mathf.Lerp(1f, .25f, phase);
        }

        internal string CaptureMotion()
        {
            if (!Busy) return null;
            flight.elapsed = Mathf.Clamp(Time.time - started, 0f, duration);
            return JsonUtility.ToJson(flight);
        }

        public string CaptureCheckpoint() => GetComponent<Rigidbody>() ? null : CaptureMotion();

        public void RestoreCheckpoint(string json)
        {
            flight = JsonUtility.FromJson<Snapshot>(json);
            started = Time.time - flight.elapsed;
            view = FindView();
            SuspendPhysics();
        }
    }
}
