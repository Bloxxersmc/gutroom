using UnityEngine;

namespace Gutroom
{
    public class BloodPool : MonoBehaviour
    {
        public float target = 0.3f;
        public float grow = 0.06f;

        void Update()
        {
            target = Mathf.Min(target, 1.6f);
            float s = transform.localScale.x;
            if (s < target) transform.localScale = Vector3.one * Mathf.Min(target, s + grow * Time.deltaTime);
        }
    }
}
