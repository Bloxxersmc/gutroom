using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>Turns blood particle impacts into splat decals (stuck to whatever they hit).</summary>
    public class BloodHits : MonoBehaviour
    {
        ParticleSystem ps;
        readonly List<ParticleCollisionEvent> ev = new List<ParticleCollisionEvent>();

        void Awake() => ps = GetComponent<ParticleSystem>();

        void OnParticleCollision(GameObject other)
        {
            int n = ps.GetCollisionEvents(other, ev);
            for (int i = 0; i < n; i++)
            {
                if (Random.value > 0.4f) continue;
                var col = ev[i].colliderComponent as Collider;
                Transform attach = col && col.attachedRigidbody ? col.attachedRigidbody.transform : null;
                Blood.Decal(ev[i].intersection, ev[i].normal, Random.Range(0.04f, 0.17f), attach);
            }
        }
    }
}
