using UnityEngine;

namespace Hp2.Rendering
{
    /// <summary>
    /// Screenshot-independent finishing pass for the rendered 3D view:
    /// soft bloom around bright pixels, mild contrast/saturation, a vignette and FXAA.
    /// HUD, menus, mirrors and diagnostic cameras do not use this component.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Hp2PostEffect : MonoBehaviour
    {
        private const string ShaderResource = "Hp2Post";
        private static readonly int BloomTex = Shader.PropertyToID("_BloomTex");
        private static readonly int BlurDirection = Shader.PropertyToID("_BlurDirection");
        private static readonly int Threshold = Shader.PropertyToID("_Threshold");
        private static readonly int ThresholdKnee = Shader.PropertyToID("_ThresholdKnee");
        private static readonly int BloomIntensity = Shader.PropertyToID("_BloomIntensity");
        private static readonly int Contrast = Shader.PropertyToID("_Contrast");
        private static readonly int Saturation = Shader.PropertyToID("_Saturation");
        private static readonly int Vignette = Shader.PropertyToID("_Vignette");

        [Header("Bloom")]
        [SerializeField, Range(0f, 1f)] private float threshold = 0.58f;
        [SerializeField, Range(0f, 1f)] private float thresholdKnee = 0.08f;
        [SerializeField, Range(0f, 2f)] private float bloomIntensity = 1f;
        [SerializeField, Range(1, 4)] private int blurIterations = 3;

        [Header("Anti-aliasing")]
        [SerializeField] private bool fxaa = true;

        [Header("Grade")]
        [SerializeField, Range(0f, 2f)] private float contrast = 1.05f;
        [SerializeField, Range(0f, 2f)] private float saturation = 1.1f;
        [SerializeField, Range(0f, 1f)] private float vignette = 0.12f;

        private Material material;
        private Shader shader;
        private bool fxaaActive;

        internal static Hp2PostEffect Ensure(Camera camera)
        {
            if (!camera) return null;
            var effect = camera.GetComponent<Hp2PostEffect>();
            if (!effect) effect = camera.gameObject.AddComponent<Hp2PostEffect>();
            return effect;
        }

        private void OnEnable()
        {
            if (IsDisabledByEnvironment("HP2_POSTFX"))
            {
                enabled = false;
                return;
            }
            if (!shader) shader = Resources.Load<Shader>(ShaderResource);
            if (!shader)
            {
                Debug.LogError("HP2 post effect shader is missing: Resources/" + ShaderResource);
                enabled = false;
                return;
            }
            if (!material) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            fxaaActive = fxaa && !IsDisabledByEnvironment("HP2_FXAA");
            ApplyParameters();
        }

        private void OnDisable() => ReleaseMaterial();

        private void OnDestroy() => ReleaseMaterial();

        private void ReleaseMaterial()
        {
            if (!material) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
            material = null;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!material || !enabled)
            {
                Graphics.Blit(source, destination);
                return;
            }
            ApplyParameters();
            int width = Mathf.Max(1, source.width / 2);
            int height = Mathf.Max(1, source.height / 2);
            var bright = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.Default);
            var blur = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.Default);
            bright.filterMode = FilterMode.Bilinear;
            blur.filterMode = FilterMode.Bilinear;
            bright.wrapMode = TextureWrapMode.Clamp;
            blur.wrapMode = TextureWrapMode.Clamp;
            RenderTexture composite = null;
            if (fxaaActive)
            {
                composite = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.Default);
                composite.filterMode = FilterMode.Bilinear;
                composite.wrapMode = TextureWrapMode.Clamp;
            }
            try
            {
                Graphics.Blit(source, bright, material, 0);
                for (int i = 0; i < blurIterations; i++)
                {
                    material.SetVector(BlurDirection, new Vector4(1f, 0f, 0f, 0f));
                    Graphics.Blit(bright, blur, material, 1);
                    material.SetVector(BlurDirection, new Vector4(0f, 1f, 0f, 0f));
                    Graphics.Blit(blur, bright, material, 1);
                }
                material.SetTexture(BloomTex, bright);
                if (composite)
                {
                    Graphics.Blit(source, composite, material, 2);
                    material.SetTexture(BloomTex, null);
                    Graphics.Blit(composite, destination, material, 3);
                }
                else Graphics.Blit(source, destination, material, 2);
            }
            finally
            {
                material.SetTexture(BloomTex, null);
                RenderTexture.ReleaseTemporary(bright);
                RenderTexture.ReleaseTemporary(blur);
                if (composite) RenderTexture.ReleaseTemporary(composite);
            }
        }

        private void ApplyParameters()
        {
            if (!material) return;
            material.SetFloat(Threshold, threshold);
            material.SetFloat(ThresholdKnee, thresholdKnee);
            material.SetFloat(BloomIntensity, bloomIntensity);
            material.SetFloat(Contrast, contrast);
            material.SetFloat(Saturation, saturation);
            material.SetFloat(Vignette, vignette);
        }

        private static bool IsDisabledByEnvironment(string variable)
        {
            string value = System.Environment.GetEnvironmentVariable(variable);
            return value != null && (value == "0" || value.Equals("false", System.StringComparison.OrdinalIgnoreCase));
        }
    }
}
