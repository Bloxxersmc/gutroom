using UnityEngine;

namespace Gutroom
{
    public class Room
    {
        public string name;
        public Rect r;   // x = world x, y = world z

        public Room(string n, float x0, float z0, float x1, float z1) { name = n; r = Rect.MinMaxRect(x0, z0, x1, z1); }

        public Vector3 Center => new Vector3(r.center.x, 0, r.center.y);
        public bool Contains(Vector3 p) => r.Contains(new Vector2(p.x, p.z));

        public Vector3 RandomPoint(float inset) =>
            new Vector3(Random.Range(r.xMin + inset, r.xMax - inset), 0, Random.Range(r.yMin + inset, r.yMax - inset));

        public Vector3 Clamp(Vector3 p, float inset) =>
            new Vector3(Mathf.Clamp(p.x, r.xMin + inset, r.xMax - inset), p.y, Mathf.Clamp(p.z, r.yMin + inset, r.yMax - inset));
    }
}
