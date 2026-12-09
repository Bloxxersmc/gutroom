#ifndef GUTROOM_WOUND_INCLUDED
#define GUTROOM_WOUND_INCLUDED
// Wounds the Left 4 Dead 2 way (Vlachos, GDC 2010): skin is clipped per pixel by capsule volumes given in the body's
// bind space, and the tissue underneath is drawn by its own layers.
//
// Layering (each a separate shell of the body mesh, all using this shader except the muscle):
//   skin   (_WoundLayer 0) - hole of full radius. The cut edge shows the dermis as a thin pale band, then wet blood
//                            soaked into the surrounding skin / cloth.
//   fat    (_WoundLayer 1) - 3 mm under the skin, hole _WoundScale (~0.8) of the skin's: elastic skin retracts
//                            further than the fat, so a ring of yellow subcutaneous fat shows inside every wound.
//   muscle                 - 9 mm under the skin, only removed by deep wounds.
//
// Edges: skin tears run along its collagen (Langer's) lines, which go roughly round the trunk and limbs, so the
// edge noise is stretched horizontally: long ragged flaps sideways, short notches up and down.

#define GUTROOM_MAX_WOUNDS 32
float4 _WoundA[GUTROOM_MAX_WOUNDS];   // xyz: segment start (bind space), w: radius
float4 _WoundB[GUTROOM_MAX_WOUNDS];   // xyz: segment end, w: raggedness 0..1
float _WoundCount;
float _WoundScale;                    // hole radius multiplier for this layer
float _WoundLayer;                    // 0 skin, 1 subcutaneous fat, 2 cloth

float GW_Hash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float GW_Noise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(GW_Hash(i + float3(0, 0, 0)), GW_Hash(i + float3(1, 0, 0)), f.x),
                     lerp(GW_Hash(i + float3(0, 1, 0)), GW_Hash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(GW_Hash(i + float3(0, 0, 1)), GW_Hash(i + float3(1, 0, 1)), f.x),
                     lerp(GW_Hash(i + float3(0, 1, 1)), GW_Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Signed distance to the nearest wound edge, in units of that wound's radius (< 0 inside the hole) and in metres.
void GW_Distance(float3 p, out float dn, out float dm)
{
    dn = 1e5; dm = 1e5;
    int n = (int)_WoundCount;
    float sc = _WoundScale > 0.01 ? _WoundScale : 1.0;
    [loop] for (int i = 0; i < GUTROOM_MAX_WOUNDS; i++)
    {
        if (i >= n) break;
        float3 a = _WoundA[i].xyz, b = _WoundB[i].xyz;
        float r = max(_WoundA[i].w * sc, 1e-4), rag = _WoundB[i].w;
        float3 ab = b - a;
        float t = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-8));
        float d = length(p - (a + ab * t)) - r;
        // flaps along Langer's lines (stretched horizontally), fine collagen fraying on top
        float3 q = p * (2.5 / r) * float3(0.55, 1.6, 0.55);
        float n1 = GW_Noise(q + i * 7.1) - 0.5;
        float n2 = GW_Noise(p * 380.0 * float3(0.6, 1.5, 0.6) + i * 3.3) - 0.5;
        d += n1 * 0.9 * (0.25 + rag) * r + n2 * 0.12 * min(r, 0.02);
        dn = min(dn, d / r);
        dm = min(dm, d);
    }
}

void GutroomWoundClip(float3 bindPos)
{
    if (_WoundCount < 0.5) return;
    float dn, dm;
    GW_Distance(bindPos, dn, dm);
    clip(dn);
}

void GutroomWound(float3 bindPos, inout half3 albedo, inout half smoothness)
{
    if (_WoundCount < 0.5) return;
    float dn, dm;
    GW_Distance(bindPos, dn, dm);
    clip(dn);
    float blot = GW_Noise(bindPos * 90.0) - 0.5;
    if (_WoundLayer < 0.5 || _WoundLayer > 1.5)
    {
        // cut dermis: a thin pale, slightly translucent band right at the edge
        float dermis = 1.0 - smoothstep(0.0008, 0.0022, dm);
        // blood wicks into skin / fabric around the wound, more below it (gravity in bind pose is -y)
        float soak = 1.0 - smoothstep(0.003, 0.04, dm + blot * 0.018);
        half3 blood = half3(0.30, 0.012, 0.008);
        albedo = lerp(albedo, albedo * blood * 2.0, saturate(soak * 0.85));
        if (_WoundLayer < 0.5) albedo = lerp(albedo, half3(0.78, 0.50, 0.45), dermis * 0.85);   // skin only: cut dermis
        else albedo *= 1.0 - dermis * 0.5;                                                        // cloth: dark wet frayed edge
        smoothness = lerp(smoothness, 0.82, saturate(soak * 0.8));
    }
    else
    {
        // fat: bloodier right at its torn edge, wet everywhere it is exposed
        float edge = 1.0 - smoothstep(0.0, 0.006, dm + blot * 0.004);
        albedo = lerp(albedo, albedo * half3(0.75, 0.22, 0.15), edge * 0.8);
        smoothness = max(smoothness, 0.7);
    }
}
#endif
