using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Gutroom
{
    /// <summary>Builds the run-down apartment: rooms, walls with doorways, boarded windows, furniture, props and lights.</summary>
    public static class LevelBuilder
    {
        const float H = 2.8f, T = 0.15f, DoorH = 2.1f;
        struct Hole { public float c, w, y0, y1; public Hole(float c, float w, float y0, float y1) { this.c = c; this.w = w; this.y0 = y0; this.y1 = y1; } }
        static Hole Door(float c, float w = 1.0f) => new Hole(c, w, 0, DoorH);
        static Hole Window(float c, float w = 1.3f) => new Hole(c, w, 0.9f, 2.05f);

        static Material wallM, woodFloor, tileFloor, ceilM, trimM, darkWood, lightWood, fabricGreen, fabricRed, mattressM, metalM, whiteGloss, cardboard, glassGreen, glassBrown, porcelain;
        public static readonly List<ReflectionProbe> Probes = new List<ReflectionProbe>();

        public static List<Room> Build(Transform root, out Vector3 spawn, out float spawnYaw)
        {
            Materials();
            var rooms = new List<Room>
            {
                new Room("living room", 0, 0, 8, 6),
                new Room("kitchen", 8, 0, 13, 6),
                new Room("hallway", 0, 6, 13, 8),
                new Room("bedroom", 0, 8, 6, 14),
                new Room("bathroom", 6, 8, 9, 14),
                new Room("office", 9, 8, 13, 14),
            };

            // floors + ceiling
            foreach (var r in rooms)
            {
                var m = r.name == "kitchen" || r.name == "bathroom" ? tileFloor : woodFloor;
                MeshUtil.Static("floor " + r.name, new Vector3(r.r.center.x, -0.05f, r.r.center.y), new Vector3(r.r.width, 0.1f, r.r.height), m, m == tileFloor ? 1.2f : 2.4f, root);
            }
            MeshUtil.Static("ceiling", new Vector3(6.5f, H + 0.05f, 7f), new Vector3(13.6f, 0.1f, 14.6f), ceilM, 3f, root);
            MeshUtil.Static("outer floor", new Vector3(6.5f, -0.15f, 7f), new Vector3(14f, 0.1f, 15f), ceilM, 3f, root);

            // exterior walls (thicker)
            Wall(root, true, 0f, -0.15f, 13.15f, 0.3f, Window(2.5f), Window(5.5f), Window(10.5f));
            Wall(root, true, 14f, -0.15f, 13.15f, 0.3f, Window(3f));
            Wall(root, false, 0f, 0f, 14f, 0.3f);
            Wall(root, false, 13f, 0f, 14f, 0.3f, Window(11.5f, 1.1f));
            // interior
            Wall(root, false, 8f, 0f, 6f, T, Door(3f, 1.6f));
            Wall(root, true, 6f, 0f, 13f, T, Door(4f), Door(10.5f));
            Wall(root, true, 8f, 0f, 13f, T, Door(3f), Door(7.5f, 0.9f), Door(11f));
            Wall(root, false, 6f, 8f, 14f, T);
            Wall(root, false, 9f, 8f, 14f, T);

            DoorTrim(root, true, 6f, 4f, 1.0f); DoorTrim(root, true, 6f, 10.5f, 1.0f);
            DoorTrim(root, true, 8f, 3f, 1.0f); DoorTrim(root, true, 8f, 7.5f, 0.9f); DoorTrim(root, true, 8f, 11f, 1.0f);
            DoorTrim(root, false, 8f, 3f, 1.6f);

            Boards(root, 2.5f, 0f); Boards(root, 5.5f, 0f); Boards(root, 10.5f, 0f); Boards(root, 3f, 14f);

            Living(root); Kitchen(root); Hallway(root); Bedroom(root); Bathroom(root); Office(root);
            Lights(root, rooms);

            spawn = new Vector3(1.2f, 0.05f, 7f);
            spawnYaw = 90f;
            return rooms;
        }

        static void Materials()
        {
            Tex.Wallpaper(out var wa, out var wn); wallM = Mats.Textured(wa, wn, Color.white, 0.12f, 0.6f);
            Tex.Planks(out var pa, out var pn); woodFloor = Mats.Textured(pa, pn, Color.white, 0.42f, 1f);
            Tex.Tiles(out var ta, out var tn); tileFloor = Mats.Textured(ta, tn, Color.white, 0.6f, 1f);
            Tex.Plaster(out var ca, out var cn); ceilM = Mats.Textured(ca, cn, Color.white, 0.08f, 0.5f);
            Tex.Grunge(out var ga, out var gn);
            trimM = Mats.Textured(ga, gn, new Color(0.32f, 0.2f, 0.12f), 0.3f, 0.4f);
            darkWood = Mats.Textured(ga, gn, new Color(0.28f, 0.17f, 0.1f), 0.35f, 0.4f);
            lightWood = Mats.Textured(ga, gn, new Color(0.6f, 0.45f, 0.3f), 0.3f, 0.4f);
            metalM = Mats.Textured(ga, gn, new Color(0.6f, 0.6f, 0.6f), 0.55f, 0.5f, 0.8f);
            whiteGloss = Mats.Textured(ga, gn, new Color(0.85f, 0.84f, 0.78f), 0.7f, 0.3f);
            porcelain = Mats.Lit(new Color(0.92f, 0.92f, 0.9f), 0.85f);
            cardboard = Mats.Textured(ga, gn, new Color(0.62f, 0.47f, 0.3f), 0.1f, 0.3f);
            Tex.Fabric(out var fa, out var fn);
            fabricGreen = Mats.Textured(fa, fn, new Color(0.22f, 0.28f, 0.2f), 0.1f, 0.6f, 0, 2f);
            fabricRed = Mats.Textured(fa, fn, new Color(0.38f, 0.08f, 0.08f), 0.1f, 0.6f, 0, 2f);
            mattressM = Mats.Textured(fa, fn, new Color(0.78f, 0.74f, 0.62f), 0.1f, 0.6f, 0, 2f);
            glassGreen = Mats.Lit(new Color(0.08f, 0.25f, 0.1f), 0.95f);
            glassBrown = Mats.Lit(new Color(0.25f, 0.12f, 0.04f), 0.95f);
        }

        // ------------------------------------------------------------------ walls
        static void Wall(Transform p, bool alongX, float fixedCoord, float a0, float a1, float thick, params Hole[] holes)
        {
            System.Array.Sort(holes, (x, y) => x.c.CompareTo(y.c));
            float cur = a0;
            void Seg(float s, float e, float y0, float y1)
            {
                if (e - s < 0.01f || y1 - y0 < 0.01f) return;
                float mid = (s + e) / 2, len = e - s;
                Vector3 c = alongX ? new Vector3(mid, (y0 + y1) / 2, fixedCoord) : new Vector3(fixedCoord, (y0 + y1) / 2, mid);
                Vector3 size = alongX ? new Vector3(len, y1 - y0, thick) : new Vector3(thick, y1 - y0, len);
                MeshUtil.Static("wall", c, size, wallM, H, p);
            }
            foreach (var h in holes)
            {
                float s = h.c - h.w / 2, e = h.c + h.w / 2;
                Seg(cur, s, 0, H);
                if (h.y0 > 0) Seg(s, e, 0, h.y0);
                if (h.y1 < H) Seg(s, e, h.y1, H);
                cur = e;
            }
            Seg(cur, a1, 0, H);
        }

        static void DoorTrim(Transform p, bool alongX, float fixedCoord, float c, float w)
        {
            float d = T + 0.05f;
            Vector3 P(float a, float y) => alongX ? new Vector3(a, y, fixedCoord) : new Vector3(fixedCoord, y, a);
            Vector3 S(float a, float y) => alongX ? new Vector3(a, y, d) : new Vector3(d, y, a);
            MeshUtil.Static("trim", P(c - w / 2 - 0.04f, DoorH / 2), S(0.08f, DoorH), trimM, 1f, p, false);
            MeshUtil.Static("trim", P(c + w / 2 + 0.04f, DoorH / 2), S(0.08f, DoorH), trimM, 1f, p, false);
            MeshUtil.Static("trim", P(c, DoorH + 0.04f), S(w + 0.16f, 0.08f), trimM, 1f, p, false);
        }

        static void Boards(Transform p, float x, float z)
        {
            float inward = z < 1 ? 0.2f : -0.2f;
            MeshUtil.Static("sill", new Vector3(x, 0.88f, z + inward * 0.5f), new Vector3(1.45f, 0.04f, 0.2f), trimM, 1f, p);
            float[] ys = { 1.0f, 1.28f, 1.55f, 1.84f };
            for (int i = 0; i < ys.Length; i++)
            {
                var go = new GameObject("board");
                go.transform.SetParent(p, false);
                go.transform.SetPositionAndRotation(new Vector3(x, ys[i], z + inward), Quaternion.Euler(0, 0, (i % 2 == 0 ? 1 : -1) * (2f + i * 1.3f)));
                go.AddComponent<MeshFilter>().sharedMesh = MeshUtil.Box(Vector3.zero, new Vector3(1.55f, 0.17f, 0.025f), 1f, new Vector3(x, ys[i], 0));
                go.AddComponent<MeshRenderer>().sharedMaterial = darkWood;
                go.AddComponent<BoxCollider>().size = new Vector3(1.55f, 0.17f, 0.025f);
            }
        }

        // ------------------------------------------------------------------ furniture helpers
        static GameObject S(Transform p, Vector3 c, Vector3 size, Material m) => MeshUtil.Static("furniture", c, size, m, 1f, p);

        static GameObject Table(Transform p, Vector3 pos, float yaw, Vector3 size, Material m, float mass)
        {
            var t = MeshUtil.NewProp("Table", pos, yaw, mass, p);
            MeshUtil.PropPart(t, new Vector3(0, size.y - 0.025f, 0), new Vector3(size.x, 0.05f, size.z), m);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i % 2 == 0 ? -1 : 1) * (size.x / 2 - 0.06f), sz = (i < 2 ? -1 : 1) * (size.z / 2 - 0.06f);
                MeshUtil.PropPart(t, new Vector3(sx, (size.y - 0.05f) / 2, sz), new Vector3(0.05f, size.y - 0.05f, 0.05f), m);
            }
            return t;
        }

        static void Chair(Transform p, Vector3 pos, float yaw)
        {
            var c = MeshUtil.NewProp("Chair", pos, yaw, 6f, p);
            MeshUtil.PropPart(c, new Vector3(0, 0.45f, 0), new Vector3(0.44f, 0.05f, 0.44f), darkWood);
            for (int i = 0; i < 4; i++)
                MeshUtil.PropPart(c, new Vector3((i % 2 == 0 ? -1 : 1) * 0.19f, 0.215f, (i < 2 ? -1 : 1) * 0.19f), new Vector3(0.04f, 0.43f, 0.04f), darkWood);
            MeshUtil.PropPart(c, new Vector3(0, 0.76f, -0.2f), new Vector3(0.44f, 0.55f, 0.04f), darkWood);
        }

        static void Crate(Transform p, Vector3 pos, float yaw, float s)
        {
            var c = MeshUtil.NewProp("Box", pos, yaw, 3f * s, p);
            MeshUtil.PropPart(c, new Vector3(0, 0.2f * s, 0), new Vector3(0.5f, 0.4f, 0.4f) * s, cardboard);
        }

        static void Bottle(Transform p, Vector3 pos)
        {
            var b = MeshUtil.NewProp("Bottle", pos, Random.Range(0, 360f), 0.4f, p);
            var g = Util.Prim(PrimitiveType.Cylinder, b.transform, new Vector3(0, 0.12f, 0), new Vector3(0.07f, 0.12f, 0.07f), Random.value < 0.5f ? glassGreen : glassBrown, true);
            Util.Prim(PrimitiveType.Cylinder, b.transform, new Vector3(0, 0.28f, 0), new Vector3(0.025f, 0.05f, 0.025f), g.GetComponent<Renderer>().sharedMaterial, false);
        }

        static void Books(Transform p, Vector3 start, int n)
        {
            for (int i = 0; i < n; i++)
            {
                float h = Random.Range(0.18f, 0.26f), w = Random.Range(0.03f, 0.06f);
                var b = MeshUtil.NewProp("Book", start + new Vector3(0, 0, i * 0.065f), 0, 0.4f, p);
                MeshUtil.PropPart(b, new Vector3(0, h / 2, 0), new Vector3(0.16f, h, w), Mats.Lit(Color.HSVToRGB(Random.value, 0.5f, Random.Range(0.2f, 0.5f)), 0.25f));
            }
        }

        // ------------------------------------------------------------------ rooms
        static void Living(Transform p)
        {
            // rug
            S(p, new Vector3(2.4f, 0.006f, 3.5f), new Vector3(2.8f, 0.012f, 1.9f), fabricRed).GetComponent<Collider>().enabled = false;
            // couch (heavy prop)
            var couch = MeshUtil.NewProp("Couch", new Vector3(2.4f, 0, 5.3f), 180, 70f, p);
            MeshUtil.PropPart(couch, new Vector3(0, 0.25f, 0), new Vector3(2.2f, 0.4f, 0.85f), fabricGreen);
            MeshUtil.PropPart(couch, new Vector3(0, 0.62f, 0.33f), new Vector3(2.2f, 0.5f, 0.2f), fabricGreen);
            MeshUtil.PropPart(couch, new Vector3(-1.02f, 0.55f, 0), new Vector3(0.18f, 0.25f, 0.85f), fabricGreen);
            MeshUtil.PropPart(couch, new Vector3(1.02f, 0.55f, 0), new Vector3(0.18f, 0.25f, 0.85f), fabricGreen);
            MeshUtil.PropPart(couch, new Vector3(-0.5f, 0.5f, -0.05f), new Vector3(0.95f, 0.12f, 0.7f), fabricGreen);
            MeshUtil.PropPart(couch, new Vector3(0.5f, 0.5f, -0.05f), new Vector3(0.95f, 0.12f, 0.7f), fabricGreen);
            Table(p, new Vector3(2.4f, 0, 3.6f), 0, new Vector3(1.1f, 0.42f, 0.6f), darkWood, 12f);
            Bottle(p, new Vector3(2.2f, 0.45f, 3.6f)); Bottle(p, new Vector3(2.6f, 0.45f, 3.5f));
            // TV stand + CRT
            S(p, new Vector3(2.4f, 0.25f, 0.55f), new Vector3(1.5f, 0.5f, 0.45f), darkWood);
            var tv = MeshUtil.NewProp("TV", new Vector3(2.4f, 0.5f, 0.55f), 0, 18f, p);
            MeshUtil.PropPart(tv, new Vector3(0, 0.27f, 0), new Vector3(0.7f, 0.54f, 0.5f), Mats.Lit(new Color(0.08f, 0.08f, 0.08f), 0.4f));
            var scr = MeshUtil.PropPart(tv, new Vector3(0, 0.29f, 0.251f), new Vector3(0.55f, 0.4f, 0.005f), Mats.Emissive(new Color(0.1f, 0.12f, 0.15f), new Color(0.6f, 0.7f, 1f) * 1.6f), 1f, false);
            var tvl = MakeLight(tv.transform, tv.transform.position + new Vector3(0, 0.3f, 0.5f), new Color(0.6f, 0.7f, 1f), 1.2f, 4.5f, false);
            var f = tvl.gameObject.AddComponent<Flicker>(); f.l = tvl; f.baseIntensity = 1.2f; f.tv = true; f.bulb = scr.GetComponent<Renderer>(); f.emission = new Color(0.6f, 0.7f, 1f) * 1.6f;
            // bookshelf
            S(p, new Vector3(7.7f, 1f, 2.2f), new Vector3(0.35f, 2f, 1.3f), darkWood);
            for (int i = 0; i < 4; i++) Books(p, new Vector3(7.45f, 0.3f + i * 0.45f, 1.7f), 6 + i % 3);
            // floor lamp (knockable, with its own light)
            var lamp = MeshUtil.NewProp("Lamp", new Vector3(0.6f, 0, 5.4f), 0, 5f, p);
            MeshUtil.PropPart(lamp, new Vector3(0, 0.02f, 0), new Vector3(0.3f, 0.04f, 0.3f), metalM);
            MeshUtil.PropPart(lamp, new Vector3(0, 0.75f, 0), new Vector3(0.03f, 1.5f, 0.03f), metalM);
            var shade = MeshUtil.PropPart(lamp, new Vector3(0, 1.55f, 0), new Vector3(0.38f, 0.3f, 0.38f), Mats.Emissive(new Color(0.8f, 0.7f, 0.5f), new Color(1f, 0.7f, 0.4f) * 1.2f));
            shade.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            MakeLight(lamp.transform, lamp.transform.position + Vector3.up * 1.45f, new Color(1f, 0.72f, 0.45f), 1.3f, 5f, true);
            Crate(p, new Vector3(6.6f, 0, 5.4f), 15, 1f); Crate(p, new Vector3(6.7f, 0.42f, 5.35f), -10, 0.8f); Crate(p, new Vector3(7.3f, 0, 4.7f), 40, 1f);
        }

        static void Kitchen(Transform p)
        {
            S(p, new Vector3(12.65f, 0.44f, 2.2f), new Vector3(0.6f, 0.88f, 3.8f), lightWood);
            S(p, new Vector3(12.62f, 0.9f, 2.2f), new Vector3(0.68f, 0.04f, 3.84f), Mats.Lit(new Color(0.55f, 0.5f, 0.45f), 0.55f));
            S(p, new Vector3(12.8f, 1.95f, 2.2f), new Vector3(0.35f, 0.7f, 3.8f), lightWood);
            S(p, new Vector3(12.6f, 0.905f, 1.4f), new Vector3(0.42f, 0.02f, 0.55f), metalM);
            S(p, new Vector3(12.6f, 0.9f, 4.85f), new Vector3(0.72f, 1.8f, 0.72f), whiteGloss);
            Table(p, new Vector3(10.2f, 0, 3f), 0, new Vector3(1.2f, 0.76f, 0.8f), lightWood, 20f);
            Chair(p, new Vector3(10.2f, 0, 2.3f), 0); Chair(p, new Vector3(10.2f, 0, 3.7f), 180); Chair(p, new Vector3(9.3f, 0, 3.1f), 80);
            Bottle(p, new Vector3(10.0f, 0.8f, 3.1f)); Bottle(p, new Vector3(12.6f, 0.93f, 2.7f)); Bottle(p, new Vector3(12.6f, 0.93f, 3.0f));
            Crate(p, new Vector3(8.7f, 0, 5.3f), 5, 0.9f);
        }

        static void Hallway(Transform p)
        {
            Crate(p, new Vector3(12.4f, 0, 7.2f), 20, 1f);
            Crate(p, new Vector3(12.5f, 0.4f, 7.2f), -5, 0.7f);
            var rack = MeshUtil.NewProp("CoatRack", new Vector3(0.4f, 0, 7.6f), 0, 4f, p);
            MeshUtil.PropPart(rack, new Vector3(0, 0.9f, 0), new Vector3(0.05f, 1.8f, 0.05f), darkWood);
            MeshUtil.PropPart(rack, new Vector3(0, 0.03f, 0), new Vector3(0.4f, 0.05f, 0.4f), darkWood);
            MeshUtil.PropPart(rack, new Vector3(0, 1.35f, 0.08f), new Vector3(0.35f, 0.6f, 0.12f), fabricRed);
        }

        static void Bedroom(Transform p)
        {
            S(p, new Vector3(1.15f, 0.2f, 11.6f), new Vector3(2.1f, 0.4f, 1.55f), darkWood);
            S(p, new Vector3(1.15f, 0.5f, 11.6f), new Vector3(2.0f, 0.2f, 1.45f), mattressM);
            S(p, new Vector3(0.1f, 0.6f, 11.6f), new Vector3(0.08f, 1.2f, 1.6f), darkWood);
            var pillow = MeshUtil.NewProp("Pillow", new Vector3(0.45f, 0.62f, 11.6f), 0, 0.6f, p);
            MeshUtil.PropPart(pillow, new Vector3(0, 0.06f, 0), new Vector3(0.4f, 0.12f, 0.6f), mattressM);
            S(p, new Vector3(5.6f, 1f, 12.9f), new Vector3(0.6f, 2f, 1.5f), darkWood);
            Table(p, new Vector3(0.4f, 0, 10.4f), 0, new Vector3(0.45f, 0.55f, 0.4f), darkWood, 6f);
            Bottle(p, new Vector3(0.4f, 0.58f, 10.4f));
            Crate(p, new Vector3(4.8f, 0, 8.6f), 30, 0.9f);
        }

        static void Bathroom(Transform p)
        {
            // bathtub
            S(p, new Vector3(7.0f, 0.05f, 13.3f), new Vector3(1.7f, 0.1f, 0.8f), porcelain);
            S(p, new Vector3(7.0f, 0.3f, 12.93f), new Vector3(1.7f, 0.6f, 0.06f), porcelain);
            S(p, new Vector3(7.0f, 0.3f, 13.67f), new Vector3(1.7f, 0.6f, 0.06f), porcelain);
            S(p, new Vector3(6.18f, 0.3f, 13.3f), new Vector3(0.06f, 0.6f, 0.8f), porcelain);
            S(p, new Vector3(7.82f, 0.3f, 13.3f), new Vector3(0.06f, 0.6f, 0.8f), porcelain);
            // toilet
            S(p, new Vector3(8.6f, 0.2f, 9.0f), new Vector3(0.4f, 0.4f, 0.55f), porcelain);
            S(p, new Vector3(8.8f, 0.6f, 9.0f), new Vector3(0.18f, 0.45f, 0.5f), porcelain);
            // sink + mirror
            S(p, new Vector3(6.25f, 0.85f, 10.2f), new Vector3(0.45f, 0.12f, 0.55f), porcelain);
            S(p, new Vector3(6.1f, 0.42f, 10.2f), new Vector3(0.12f, 0.8f, 0.12f), porcelain);
            S(p, new Vector3(6.09f, 1.55f, 10.2f), new Vector3(0.02f, 0.7f, 0.5f), Mats.Lit(new Color(0.8f, 0.82f, 0.85f), 0.98f, 1f));
            Bottle(p, new Vector3(6.3f, 0.92f, 10.0f));
        }

        static void Office(Transform p)
        {
            S(p, new Vector3(11.2f, 0.74f, 13.5f), new Vector3(1.5f, 0.04f, 0.75f), darkWood);
            S(p, new Vector3(10.55f, 0.36f, 13.5f), new Vector3(0.05f, 0.72f, 0.7f), darkWood);
            S(p, new Vector3(11.85f, 0.36f, 13.5f), new Vector3(0.05f, 0.72f, 0.7f), darkWood);
            var mon = MeshUtil.NewProp("Monitor", new Vector3(11.2f, 0.76f, 13.65f), 180, 9f, p);
            MeshUtil.PropPart(mon, new Vector3(0, 0.2f, 0), new Vector3(0.45f, 0.38f, 0.4f), Mats.Lit(new Color(0.55f, 0.53f, 0.47f), 0.3f));
            MeshUtil.PropPart(mon, new Vector3(0, 0.21f, 0.201f), new Vector3(0.34f, 0.26f, 0.005f), Mats.Emissive(new Color(0.02f, 0.1f, 0.02f), new Color(0.2f, 1f, 0.3f) * 0.9f), 1f, false);
            MakeLight(mon.transform, mon.transform.position + new Vector3(0, 0.25f, -0.45f), new Color(0.3f, 1f, 0.4f), 0.6f, 3f, false);
            Chair(p, new Vector3(11.2f, 0, 12.8f), 0);
            S(p, new Vector3(12.7f, 0.65f, 9.0f), new Vector3(0.5f, 1.3f, 0.5f), metalM);
            S(p, new Vector3(12.7f, 0.65f, 9.55f), new Vector3(0.5f, 1.3f, 0.5f), metalM);
            Crate(p, new Vector3(9.6f, 0, 8.6f), 10, 1f); Crate(p, new Vector3(9.7f, 0, 9.2f), -20, 1f); Crate(p, new Vector3(9.65f, 0.41f, 8.9f), 5, 0.8f);
        }

        // ------------------------------------------------------------------ lights
        static Light MakeLight(Transform parent, Vector3 pos, Color c, float intensity, float range, bool shadows)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.95f;
            l.shadowNearPlane = 0.1f;
            return l;
        }

        static void Lights(Transform p, List<Room> rooms)
        {
            var warm = new Color(1f, 0.74f, 0.5f);
            foreach (var r in rooms)
            {
                Color c = warm; float i = 4.5f, range = 9.5f, chaos = 0f;
                switch (r.name)
                {
                    case "kitchen": c = new Color(0.9f, 0.95f, 1f); i = 4.5f; break;
                    case "bathroom": c = new Color(0.8f, 1f, 0.85f); i = 3.6f; range = 7f; chaos = 0.4f; break;
                    case "hallway": i = 3f; range = 9f; chaos = 0.6f; break;
                    case "office": i = 3.2f; break;
                    case "living room": i = 4f; break;
                }
                Vector3 pos = new Vector3(r.r.center.x, H - 0.22f, r.r.center.y);
                var fix = Util.Prim(PrimitiveType.Sphere, p, pos + Vector3.up * 0.05f, new Vector3(0.28f, 0.16f, 0.28f), Mats.Emissive(c, c * 3f), false);
                fix.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var l = MakeLight(p, pos - Vector3.up * 0.15f, c, i, range, true);
                if (chaos > 0)
                {
                    var f = l.gameObject.AddComponent<Flicker>();
                    f.l = l; f.baseIntensity = i; f.chaos = chaos; f.bulb = fix.GetComponent<Renderer>(); f.emission = c * 3f;
                }
                var pg = new GameObject("Probe " + r.name);
                pg.transform.SetParent(p, false);
                pg.transform.position = new Vector3(r.r.center.x, 1.4f, r.r.center.y);
                var rp = pg.AddComponent<ReflectionProbe>();
                rp.mode = ReflectionProbeMode.Realtime;
                rp.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                rp.size = new Vector3(r.r.width, H, r.r.height);
                rp.boxProjection = true;
                rp.resolution = 128;
                Probes.Add(rp);
            }
            // moonlight through the boarded windows
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.65f, 1f);
            moon.intensity = 1.2f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 1f;
            moon.transform.rotation = Quaternion.Euler(22f, 20f, 0);
        }
    }
}
