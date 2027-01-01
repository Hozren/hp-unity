using System;
using System.IO;
using System.Linq;
using Hp2.Models;
using UnityEngine;

// Only used by MechanicsQA. Sample clips at the end of an isolated test run.
internal static class EnemyVerification
{
    // Set only by a MechanicsQA route, never during normal play.
    internal static int? Pattern;
    internal static Transform Actor(Transform root, string id)
    {
        var actor = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t =>
            t.name.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (!actor) throw new InvalidOperationException("Missing actor " + id);
        return actor;
    }

    internal static void Inspect(Transform root, string[] args, string directory)
    {
        var actor = Actor(root, args[1]);
        var model = actor.GetComponentInChildren<CharacterModel>(true);
        if (!model || !model.Renderer) throw new InvalidOperationException("Missing skin " + actor.name);
        var skin = model.Renderer;
        var materials = skin.sharedMaterials;
        int textured = materials.Count(mat => mat && mat.shader.isSupported &&
            mat.HasProperty("_MainTex") && mat.mainTexture && mat.mainTexture.width > 2);
        Debug.Log(FormattableString.Invariant($"ENEMY {actor.name} mesh={model.name} bones={model.Bones.Length} verts={skin.sharedMesh.vertexCount} materials={materials.Length} textured={textured} active={skin.isVisible || (skin.enabled && skin.gameObject.activeInHierarchy)} scale={actor.lossyScale:F4} pos={actor.position:F4} clip={model.PlayingSequence}"));
        if (args.Length < 3) return;

        var camera = new GameObject("Enemy QA camera").AddComponent<Camera>();
        camera.enabled = false;
        camera.cullingMask = 1 << 31;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.magenta;
        camera.orthographic = true;
        camera.nearClipPlane = .001f;
        var target = RenderTexture.GetTemporary(192, 192, 24);
        camera.targetTexture = target;
        var image = new Texture2D(192,192,TextureFormat.RGB24,false);
        var mesh = new Mesh();
        // Unity can reuse the first skinned draw for multiple cameras in one frame.
        // Bake each sampled pose explicitly and render with its original materials.
        var sample = new GameObject("QA pose",typeof(MeshFilter),typeof(MeshRenderer));
        sample.layer = 31;
        sample.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
        sample.GetComponent<MeshFilter>().sharedMesh = mesh;
        sample.GetComponent<MeshRenderer>().sharedMaterials = materials;
        var previous = RenderTexture.active;
        var saved = model.CaptureVisualState();
        try
        {
            foreach (var clip in args.Skip(2))
            {
                if (!model.PlaySequence(clip)) throw new InvalidOperationException("Missing clip " + clip);
                var bounds = new Bounds();
                for (int i=0; i<3; i++)
                {
                    model.SeekNormalizedPhase(.12f + .34f*i);
                    skin.BakeMesh(mesh);
                    mesh.RecalculateBounds();
                    if (i==0) bounds = mesh.bounds;
                    else bounds.Encapsulate(mesh.bounds);
                }
                var center = sample.transform.TransformPoint(bounds.center);
                float radius = bounds.extents.magnitude;
                camera.orthographicSize = Mathf.Max(.001f, radius * 1.02f);
                camera.farClipPlane = radius * 6 + 1;
                camera.transform.position = center + (actor.forward + actor.right*.6f + Vector3.up*.3f).normalized * radius * 3;
                camera.transform.LookAt(center);
                for (int i=0; i<3; i++)
                {
                    model.SeekNormalizedPhase(.12f + .34f*i);
                    skin.BakeMesh(mesh);
                    mesh.RecalculateBounds();
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0,0,192,192),0,0);
                    image.Apply();
                    File.WriteAllBytes(Path.Combine(directory, $"{args[1]}-{clip}-{i}.png"), image.EncodeToPNG());
                }
                Debug.Log($"ENEMY CLIP {actor.name} {clip} size={radius:F5}");
            }
        }
        finally
        {
            sample.SetActive(false);
            UnityEngine.Object.Destroy(sample);
            camera.targetTexture = null;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(camera.gameObject);
            UnityEngine.Object.Destroy(image);
            UnityEngine.Object.Destroy(mesh);
            model.RestoreCheckpoint(saved);
        }
    }
}
