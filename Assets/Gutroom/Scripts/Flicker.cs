using UnityEngine;

namespace Gutroom
{
    /// <summary>Dying-bulb / CRT flicker for a light and its emissive fixture.</summary>
    public class Flicker : MonoBehaviour
    {
        public Light l;
        public Renderer bulb;
        public Color emission;
        public float baseIntensity;
        public float chaos = 0.3f;
        public bool tv;
        float t;
        Material m;

        void Start()
        {
            if (bulb) m = bulb.material;
        }

        void Update()
        {
            t -= Time.deltaTime;
            if (t > 0) return;
            float k;
            if (tv)
            {
                t = Random.Range(0.04f, 0.12f);
                k = Random.Range(0.5f, 1.2f);
                if (l) l.color = Color.Lerp(new Color(0.5f, 0.6f, 1f), new Color(0.8f, 0.9f, 1f), Random.value);
            }
            else
            {
                t = Random.Range(0.03f, 0.3f);
                bool off = Random.value < chaos * 0.35f;
                k = off ? Random.Range(0f, 0.15f) : Random.Range(0.85f, 1.05f);
                if (off) t *= 0.4f;
            }
            if (l) l.intensity = baseIntensity * k;
            if (m) m.SetColor("_EmissionColor", emission * k);
        }
    }
}
