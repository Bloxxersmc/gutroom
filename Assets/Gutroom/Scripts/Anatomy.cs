using System.Collections.Generic;
using UnityEngine;

namespace Gutroom
{
    /// <summary>
    /// The reference human the organs and skeleton were sculpted around (feet at y=0, facing +z, character's left at -x),
    /// plus access to the per-gender <see cref="Rig"/>s built from the MakeHuman bodies.
    /// The reference body SDF is only used to measure the reference torso, so organs can be warped into each real body.
    /// </summary>
    public static class Anatomy
    {
        public const int BoneCount = 12;

        // ---------------------------------------------------------------- reference skeleton
        public static Vector3 Shoulder(float s) => new Vector3(0.185f * s, 1.47f, -0.01f);
        public static Vector3 Hip(float s) => new Vector3(0.092f * s, 0.9f, 0f);

        public static readonly float[] RefLevels = { 0.95f, 1.05f, 1.17f, 1.28f, 1.38f, 1.47f, 1.55f, 1.70f, 1.816f };

        public static PartId? Parent(PartId id)
        {
            switch (id)
            {
                case PartId.Pelvis: return null;
                case PartId.Abdomen: return PartId.Pelvis;
                case PartId.Chest: return PartId.Abdomen;
                case PartId.Head: case PartId.UpperArmL: case PartId.UpperArmR: return PartId.Chest;
                case PartId.LowerArmL: return PartId.UpperArmL;
                case PartId.LowerArmR: return PartId.UpperArmR;
                case PartId.ThighL: case PartId.ThighR: return PartId.Pelvis;
                case PartId.ShinL: return PartId.ThighL;
                default: return PartId.ThighR;
            }
        }

        public static bool Adjacent(int a, int b) => Parent((PartId)a) == (PartId)b || Parent((PartId)b) == (PartId)a;

        /// <summary>Reference torso + head SDF (arms and legs left out: only used to measure the trunk).</summary>
        public static float RefTrunk(Vector3 p)
        {
            float t = Sdf.Ellipsoid(p, new Vector3(0, 0.97f, -0.005f), new Vector3(0.162f, 0.12f, 0.105f));
            t = Sdf.SMin(t, Sdf.Sphere(p, new Vector3(-0.072f, 0.9f, -0.052f), 0.083f), 0.05f);
            t = Sdf.SMin(t, Sdf.Sphere(p, new Vector3(0.072f, 0.9f, -0.052f), 0.083f), 0.05f);
            t = Sdf.SMin(t, Sdf.Ellipsoid(p, new Vector3(0, 1.15f, 0.01f), new Vector3(0.138f, 0.14f, 0.1f)), 0.07f);
            t = Sdf.SMin(t, Sdf.Ellipsoid(p, new Vector3(0, 1.355f, 0f), new Vector3(0.162f, 0.165f, 0.104f)), 0.07f);
            t = Sdf.SMin(t, Sdf.Capsule(p, new Vector3(-0.17f, 1.462f, -0.012f), new Vector3(0.17f, 1.462f, -0.012f), 0.05f), 0.06f);
            t = Sdf.SMin(t, Sdf.Capsule(p, new Vector3(0, 1.47f, -0.012f), new Vector3(0, 1.62f, 0f), 0.05f), 0.05f);
            t = Sdf.SMin(t, Sdf.Ellipsoid(p, new Vector3(0, 1.716f, -0.008f), new Vector3(0.078f, 0.1f, 0.095f)), 0.03f);
            return t;
        }

        // ---------------------------------------------------------------- rigs
        static Rig male, female;
        public static Rig Get(bool isMale)
        {
            if (isMale) { if (male == null) male = Rig.Load("male"); return male; }
            if (female == null) female = Rig.Load("female");
            return female;
        }

        public static void Init()
        {
            Get(true); Get(false);
        }
    }
}
