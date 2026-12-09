using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class PickupFlight : MonoBehaviour, IMapCheckpoint
    {
        private const byte CameraDestination = 1;
        private const byte HudDestination = 2;
        internal const float HudDepth = 150f * .0254f;
        internal const float InitialSamplePhase = .25f;
        private static readonly bool TraceMotion = Environment.GetEnvironmentVariable("HP2_MECH_TRACE_PICKUP") == "1";

        [Serializable] private sealed class Snapshot
        {
            public Vector3 origin, scale;
            public Vector3 target;
            public Quaternion rotation;
            public float elapsed;
            public float hudDrawScale;
            public bool hasTarget, behindWall, presented;
        }

        private Transform mapRoot;
        private PickupBanner.Kind icon;
        private byte destination;
        private float duration, started;
        private Action complete;
        private Camera view;
        private Snapshot flight;
        private bool persist;
        private Transform artwork;
        private float minDrawScale, maxDrawScale;
        private PickupHudMotion hudMotion;
        internal bool Busy => flight != null;

        internal static PickupFlight Attach(Transform actor, Transform mapRoot, ActorProperties data,
            PickupBanner.Kind icon, Action complete, bool persist = true)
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
            effect.persist = persist;
            if (effect.destination == HudDestination) effect.hudMotion = new PickupHudMotion(actor, mapRoot, data);
            if (effect.destination == HudDestination && data.PickupMaxDrawScale > 0f)
            {
                var model = actor.GetComponentInChildren<CharacterModel>(true);
                effect.artwork = model && model.transform != actor ? model.transform.parent : actor;
                effect.minDrawScale = data.PickupMinDrawScale;
                effect.maxDrawScale = data.PickupMaxDrawScale;
            }
            return effect;
        }

        internal bool Begin()
        {
            if (Busy) return true;
            view = FindView();
            if (!view) return false;
            flight = new Snapshot { origin = transform.position, rotation = transform.rotation, scale = transform.localScale };
            if (destination == HudDestination) SetHudTarget();
            started = Time.time;
            SuspendPhysics();
            if (artwork) SetHudDrawScale(maxDrawScale);
            return true;
        }

        internal static float ShrinkHudDrawScale(float current, float minimum) => Mathf.Max(minimum, current * .95f);

        private void SetHudDrawScale(float scale)
        {
            flight.hudDrawScale = scale;
            artwork.localScale = Vector3.one * scale;
        }

        private Camera FindView()
        {
            return PickupHudOverlay.FindView(mapRoot);
        }

        private void SuspendPhysics()
        {
            if (!TryGetComponent<Rigidbody>(out var body)) return;
            body.detectCollisions = false;
            body.isKinematic = true;
        }

        private void SetHudTarget()
        {
            var pixel = PickupBanner.IconRect(icon).center;
            float depth = Mathf.Max(artwork ? HudDepth : .25f, view.nearClipPlane + .1f);
            flight.target = view.ScreenToWorldPoint(new Vector3(pixel.x, Screen.height - pixel.y, depth));
            flight.hasTarget = true;
        }

        private void Update()
        {
            if (!Busy) return;
            float phase = Mathf.Clamp01((Time.time - started) / duration);
            if ((phase < 1f || !flight.presented) && (!view || !view.isActiveAndEnabled))
                view = FindView();
            if (phase >= 1f && !flight.presented && view)
            {
                // Leave time to render the first flight sample after a frame longer than the flight.
                if (TraceMotion) Debug.Log($"Pickup flight recovered after a long frame {mapRoot.name}/{name}");
                phase = InitialSamplePhase;
                started = Time.time - duration * phase;
            }
            if (phase >= 1f)
            {
                if (TraceMotion)
                    Debug.Log(FormattableString.Invariant(
                        $"Pickup flight {mapRoot.name}/{name} destination={destination} elapsed={Time.time - started:F3} displacement={Vector3.Distance(flight.origin, transform.position):F3}"));
                hudMotion?.Release();
                flight = null;
                complete();
                return;
            }
            if (!view) return;
            if (phase > 0f) flight.presented = true;
            if (destination == HudDestination)
            {
                if (!flight.hasTarget) SetHudTarget();
                float delta = Mathf.Min(Time.deltaTime, duration * phase);
                hudMotion.Step(flight.target, duration * (1f - phase), delta, view, ref flight.behindWall);
            }
            if (artwork)
            {
                transform.rotation = flight.rotation;
                if (Time.deltaTime > 0f) SetHudDrawScale(ShrinkHudDrawScale(flight.hudDrawScale, minDrawScale));
                return;
            }
            if (destination == CameraDestination)
            {
                float depth = Mathf.Max(.25f, view.nearClipPlane + .1f);
                var target = view.ViewportToWorldPoint(new Vector3(.5f, .5f, depth));
                transform.position = Vector3.Lerp(flight.origin, target, phase);
            }
            transform.rotation = Quaternion.Slerp(flight.rotation, view.transform.rotation, phase);
            transform.localScale = flight.scale * Mathf.Lerp(1f, .25f, phase);
        }

        internal string CaptureMotion()
        {
            if (!Busy) return null;
            flight.elapsed = Mathf.Clamp(Time.time - started, 0f, duration);
            return JsonUtility.ToJson(flight);
        }

        public string CaptureCheckpoint() => !persist || GetComponent<Rigidbody>() ? null : CaptureMotion();

        public void RestoreCheckpoint(string json)
        {
            hudMotion?.Release();
            flight = JsonUtility.FromJson<Snapshot>(json);
            started = Time.time - flight.elapsed;
            view = FindView();
            SuspendPhysics();
            if (artwork)
            {
                transform.rotation = flight.rotation;
                SetHudDrawScale(flight.hudDrawScale > 0f ? flight.hudDrawScale : maxDrawScale);
            }
        }

        private void OnDisable() => hudMotion?.Release();
    }

    internal sealed class PickupHudMotion
    {
        private static readonly RaycastHit[] hits = new RaycastHit[16];
        private readonly Transform actor, root;
        private readonly Collider geometry;
        private readonly Renderer mesh;
        private readonly Vector3 extent;
        private PickupHudOverlay overlay;
        private int originalLayer = -1;

        internal PickupHudMotion(Transform actor, Transform root, ActorProperties data)
        {
            this.actor = actor;
            this.root = root;
            geometry = root.Find("Map geometry")?.GetComponent<Collider>();
            var model = actor.GetComponentInChildren<CharacterModel>(true);
            mesh = model ? model.Renderer : actor.GetComponentInChildren<MeshRenderer>(true);
            extent = new Vector3(data.CollisionRadius, data.CollisionHeight, data.CollisionRadius);
        }

        internal void Step(Vector3 target, float remaining, float delta, Camera view, ref bool behindWall)
        {
            if (remaining <= 0f) return;
            Vector3 start = actor.position;
            Vector3 next = Vector3.Lerp(start, target, delta / remaining);
            if (!behindWall && CrossesWall(start, next - start))
            {
                behindWall = true;
                Debug.Log($"Pickup HUD wall handoff {actor.name}");
            }
            if (behindWall && mesh && view)
            {
                if (originalLayer >= 0 && (!overlay || overlay.View != view)) Release();
                if (!overlay)
                {
                    overlay = PickupHudOverlay.For(view);
                    if (overlay)
                    {
                        originalLayer = mesh.gameObject.layer;
                        mesh.gameObject.layer = overlay.Layer;
                        overlay.Retain();
                    }
                }
            }
            actor.position = next;
        }

        private bool CrossesWall(Vector3 start, Vector3 delta)
        {
            float distance = delta.magnitude;
            if (distance <= .00001f || !mesh) return false;
            Vector3 direction = delta / distance;
            int count = extent.x > 0f && extent.y > 0f
                ? Physics.BoxCastNonAlloc(start, extent, direction, hits, Quaternion.identity,
                    distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(start, direction, hits,
                    distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider collider = hits[i].collider;
                if (collider == geometry ||
                    (collider.TryGetComponent<MoverBrush>(out _) && collider.transform.IsChildOf(root)))
                    return true;
            }
            return false;
        }

        internal void Release()
        {
            if (overlay) overlay.Release();
            overlay = null;
            if (mesh && originalLayer >= 0) mesh.gameObject.layer = originalLayer;
            originalLayer = -1;
        }
    }

    [DefaultExecutionOrder(300)]
    internal sealed class PickupHudOverlay : MonoBehaviour
    {
        private const string LayerName = "PickupHud";
        internal Camera View { get; private set; }
        internal int Layer { get; private set; }
        private Camera overlay;
        private int users;

        internal static bool IsAuxiliary(Camera camera) => camera.gameObject.layer == LayerMask.NameToLayer(LayerName);

        internal static Camera FindView(Transform root)
        {
            Camera view = null;
            foreach (var camera in root.GetComponentsInChildren<Camera>())
                if (camera.isActiveAndEnabled && !IsAuxiliary(camera) && (!view || view.depth < camera.depth))
                    view = camera;
            return view;
        }

        internal static PickupHudOverlay For(Camera view)
        {
            if (view.TryGetComponent<PickupHudOverlay>(out var existing)) return existing;
            int layer = LayerMask.NameToLayer(LayerName);
            if (layer < 0) return null;
            var instance = view.gameObject.AddComponent<PickupHudOverlay>();
            instance.View = view;
            instance.Layer = layer;
            var child = new GameObject("Pickup HUD camera");
            child.layer = layer;
            child.transform.SetParent(view.transform, false);
            instance.overlay = child.AddComponent<Camera>();
            instance.Refresh();
            return instance;
        }

        internal void Retain() { users++; Refresh(); }
        internal void Release() { users--; Refresh(); }
        private void LateUpdate() => Refresh();

        private void Refresh()
        {
            if (!overlay || !View) return;
            View.cullingMask &= ~(1 << Layer);
            bool active = users > 0 && View.isActiveAndEnabled;
            overlay.enabled = active;
            if (!active) return;
            overlay.CopyFrom(View);
            overlay.clearFlags = CameraClearFlags.Depth;
            overlay.cullingMask = 1 << Layer;
            overlay.depth = View.depth + 1;
            overlay.enabled = true;
        }
    }
}
