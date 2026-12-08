using Hp2.Actors;
using Hp2.Music;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class SkyThunderstorm : MonoBehaviour
    {
        private Material portal, background;
        private AudioSource source;
        private float[] pauses;
        private float next;
        private int index;
        private bool flashing;

        internal static SkyThunderstorm Create(Transform parent, string name, ActorProperties settings)
        {
            var host = new GameObject(name);
            host.transform.SetParent(parent, false);
            host.transform.localPosition = settings.Position;
            var storm = host.AddComponent<SkyThunderstorm>();
            storm.pauses = settings.FlashTiming ?? new float[5];
            storm.source = host.AddComponent<AudioSource>();
            storm.source.playOnAwake = false;
            storm.source.spatialBlend = 1f;
            return storm;
        }

        internal void SetSky(Texture storm, Material portal, Material background)
        {
            this.portal = portal;
            this.background = background;
            foreach (var material in new[] { portal, background })
            {
                material.SetTexture("_StormSky", storm);
                material.EnableKeyword("HP2_SKY_LIGHTNING");
                material.SetFloat("_Flash", 0);
            }
            next = Time.time + Random.Range(2f, 8f);
        }

        private void Update()
        {
            if (!background) return;
            if (Time.time >= next)
            {
                flashing = !flashing;
                if (flashing)
                {
                    next = Time.time + Random.Range(.8f, 1.3f);
                    GetComponentInParent<MapSoundEffects>()?.PlayAt(source, "Critters_sfx.firecrab_hit");
                }
                else
                {
                    float pause = pauses[index];
                    next = pause > 0 ? Time.time + pause : float.PositiveInfinity;
                    index = (index + 1) % pauses.Length;
                }
            }
            float brightness = flashing ? Mathf.PerlinNoise(Time.time * 16f, 0f) : 0f;
            portal.SetFloat("_Flash", brightness);
            background.SetFloat("_Flash", brightness);
        }
    }
}
