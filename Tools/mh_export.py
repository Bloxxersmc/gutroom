"""Bake CC0 MakeHuman assets into compact binaries for Gutroom.

usage: python -I mh_export.py <base.obj> <assets.zip> <targetsdir> <outdir>

For each gender it writes <outdir>/<gender>.bytes holding the body plus every proxy
(hair, eyebrows, eyelashes, eyes, teeth, tongue, clothes, shoes) fitted to that body,
and copies the textures they use into <outdir>/tex/.

Coordinates are converted to Unity: meters, feet at y=0, facing +z, x mirrored so the
character's left side is -x (MakeHuman is right-handed).

Binary format (little endian), strings are int32 length + utf8:
  'GMH2', int32 nLayers
  per layer: str name, str kind, str diffuse, str normal, int32 alpha,
             int32 nVerts, nVerts*(3f pos, 2f uv), int32 nTris, nTris*3 int32,
             int32 nDel, nDel int32 (body-layer vertex indices hidden by this layer)
  int32 nJoints, per joint: str name, 3f pos
"""
import collections, io, os, struct, sys, zipfile

base_obj, assets_zip, targets_dir, out_dir = sys.argv[1:5]
os.makedirs(os.path.join(out_dir, 'tex'), exist_ok=True)
Z = zipfile.ZipFile(assets_zip)

PROXIES = {
    'male': ['hair/short02', 'hair/short04', 'hair/short01', 'hair/short03', 'hair/afro01',
             'eyebrows/eyebrow001', 'eyebrows/eyebrow009', 'eyelashes/eyelashes01', 'eyes/low-poly', 'teeth/teeth_base', 'tongue/tongue01',
             'clothes/male_casualsuit01', 'clothes/male_casualsuit02', 'clothes/male_casualsuit03', 'clothes/male_casualsuit04',
             'clothes/male_casualsuit05', 'clothes/male_casualsuit06', 'clothes/male_worksuit01',
             'clothes/shoes01', 'clothes/shoes02', 'clothes/shoes03', 'clothes/shoes05', 'clothes/shoes06'],
    'female': ['hair/bob02', 'hair/ponytail01', 'hair/long01', 'hair/braid01', 'hair/bob01', 'hair/afro01',
               'eyebrows/eyebrow001', 'eyebrows/eyebrow005', 'eyelashes/eyelashes02', 'eyes/low-poly', 'teeth/teeth_base', 'tongue/tongue01',
               'clothes/female_casualsuit01', 'clothes/female_casualsuit02', 'clothes/female_sportsuit01',
               'clothes/shoes01', 'clothes/shoes03', 'clothes/shoes04', 'clothes/shoes06'],
}
TARGET = {'male': 'caucasian-male-young.target', 'female': 'caucasian-female-young.target'}
SKINS = ['young_caucasian_male', 'young_caucasian_male2', 'middleage_caucasian_male', 'old_caucasian_male',
         'young_african_male', 'middleage_asian_male', 'young_caucasian_female', 'young_caucasian_female2',
         'middleage_caucasian_female', 'young_african_female', 'young_asian_female']
EYE_TEX = ['brown', 'blue', 'green', 'grey', 'bluegreen', 'brownlight']


def parse_obj(lines):
    V, VT, faces, groups, g = [], [], [], collections.defaultdict(set), None
    for l in lines:
        if l.startswith('v '):
            V.append([float(x) for x in l.split()[1:4]])
        elif l.startswith('vt '):
            VT.append([float(x) for x in l.split()[1:3]])
        elif l.startswith('g '):
            g = l.split()[1]
        elif l.startswith('f '):
            idx = []
            for t in l.split()[1:]:
                p = t.split('/')
                idx.append((int(p[0]) - 1, int(p[1]) - 1 if len(p) > 1 and p[1] else -1))
            for vi, _ in idx:
                groups[g].add(vi)
            faces.append((g, idx))
    return V, VT, faces, groups


def zread(path):
    return Z.read(path).decode('utf-8', 'replace').splitlines()


def mhmat(folder, name):
    d = {}
    for l in zread(f'{folder}/{name}'):
        p = l.split(None, 1)
        if len(p) == 2:
            d[p[0]] = p[1].strip()
    return d


copied = set()


def copy_tex(folder, fname):
    if not fname:
        return ''
    fname = os.path.basename(fname)
    src = f'{folder}/{fname}'
    if src not in Z.namelist():
        return ''
    dst = folder.replace('/', '_') + '_' + fname
    if dst not in copied:
        with open(os.path.join(out_dir, 'tex', dst), 'wb') as fo:
            fo.write(Z.read(src))
        copied.add(dst)
    return os.path.splitext(dst)[0]


def build(gender):
    BV, BVT, BF, BG = parse_obj(open(base_obj).read().splitlines())
    V = [list(v) for v in BV]
    for l in open(os.path.join(targets_dir, TARGET[gender])):
        if l.startswith('#') or not l.strip():
            continue
        i, dx, dy, dz = l.split()
        V[int(i)][0] += float(dx); V[int(i)][1] += float(dy); V[int(i)][2] += float(dz)
    ground = min(V[i][1] for i in BG['body'])

    def M(p):
        return (-p[0] * 0.1, (p[1] - ground) * 0.1, p[2] * 0.1)

    layers = []

    def mesh(V2, VT2, faces, M2):
        remap, verts, tris, owner = {}, [], [], []
        for f in faces:
            ids = []
            for vi, ti in f:
                key = (vi, ti)
                if key not in remap:
                    remap[key] = len(verts)
                    uv = VT2[ti] if ti >= 0 else (0.0, 0.0)
                    verts.append((M2(V2[vi]), uv))
                    owner.append(vi)
                ids.append(remap[key])
            for k in range(1, len(ids) - 1):
                tris.extend((ids[0], ids[k], ids[k + 1]))   # mirrored x flips handedness, so keep obj order
        return verts, tris, owner

    bverts, btris, bowner = mesh(V, BVT, [f for g, f in BF if g == 'body'], M)
    base_to_body = collections.defaultdict(list)
    for i, o in enumerate(bowner):
        base_to_body[o].append(i)
    layers.append(('body', 'body', '', '', 0, bverts, btris, []))

    for item in PROXIES[gender]:
        kind, name = item.split('/')
        folder = item
        clo = zread(f'{folder}/{name}.mhclo')
        scale = {}
        refs, dels, in_verts, in_del = [], [], False, False
        obj_file = name + '.obj'
        material = None
        for l in clo:
            s = l.strip()
            if not s or s.startswith('#'):
                continue
            p = s.split()
            if in_verts and len(p) in (1, 9) and not in_del:
                try:
                    [float(x) for x in p]
                    refs.append(p)
                    continue
                except ValueError:
                    pass
            if in_del:
                if all(x == '-' or x.isdigit() for x in p):
                    k = 0
                    while k < len(p):
                        if k + 2 < len(p) and p[k + 1] == '-':
                            dels.extend(range(int(p[k]), int(p[k + 2]) + 1)); k += 3
                        else:
                            dels.append(int(p[k])); k += 1
                    continue
                in_del = False
            if p[0] in ('x_scale', 'y_scale', 'z_scale'):
                a, b, dist = int(p[1]), int(p[2]), float(p[3])
                ax = 'xyz'.index(p[0][0])
                scale[ax] = abs(V[a][ax] - V[b][ax]) / dist
            elif p[0] == 'obj_file':
                obj_file = p[1]
            elif p[0] == 'material':
                material = p[1]
            elif p[0] == 'verts':
                in_verts = True
            elif p[0] == 'delete_verts':
                in_del = True
                in_verts = False
        PV = []
        for r in refs:
            if len(r) == 1:
                PV.append(list(V[int(r[0])]))
                continue
            i0, i1, i2 = int(r[0]), int(r[1]), int(r[2])
            w = [float(x) for x in r[3:6]]
            d = [float(x) for x in r[6:9]]
            PV.append([w[0] * V[i0][k] + w[1] * V[i1][k] + w[2] * V[i2][k] + d[k] * scale.get(k, 1.0) for k in range(3)])
        pV, pVT, pF, _ = parse_obj(zread(f'{folder}/{obj_file}'))
        if len(pV) != len(PV):
            print('  vertex count mismatch', item, len(pV), len(PV))
            continue
        verts, tris, _ = mesh(PV, pVT, [f for g, f in pF], M)
        mat = mhmat(folder, material) if material and f'{folder}/{material}' in Z.namelist() else {}
        diff = copy_tex(folder, mat.get('diffuseTexture', ''))
        nrm = copy_tex(folder, mat.get('normalmapTexture', ''))
        alpha = 1 if kind in ('hair', 'eyebrows', 'eyelashes') or mat.get('transparent', 'False') == 'True' else 0
        hidden = sorted({bi for d in dels for bi in base_to_body.get(d, [])})
        layers.append((name, kind, diff, nrm, alpha, verts, tris, hidden))
        print(f'  {gender} {item}: {len(verts)} verts, {len(tris)//3} tris, hides {len(hidden)}, tex {diff} {nrm}')

    joints = []
    for n in sorted(BG):
        if n.startswith('joint-') or n in ('helper-l-eye', 'helper-r-eye'):
            s = BG[n]
            c = [sum(V[i][k] for i in s) / len(s) for k in range(3)]
            joints.append((n, M(c)))

    def S(b, s):
        e = s.encode('utf8'); b.write(struct.pack('<i', len(e))); b.write(e)

    b = io.BytesIO()
    b.write(b'GMH2'); b.write(struct.pack('<i', len(layers)))
    for (name, kind, diff, nrm, alpha, verts, tris, hidden) in layers:
        S(b, name); S(b, kind); S(b, diff); S(b, nrm); b.write(struct.pack('<i', alpha))
        b.write(struct.pack('<i', len(verts)))
        for (p, uv) in verts:
            b.write(struct.pack('<5f', p[0], p[1], p[2], uv[0], uv[1]))
        b.write(struct.pack('<i', len(tris) // 3)); b.write(struct.pack('<%di' % len(tris), *tris))
        b.write(struct.pack('<i', len(hidden)))
        if hidden:
            b.write(struct.pack('<%di' % len(hidden), *hidden))
    b.write(struct.pack('<i', len(joints)))
    for n, p in joints:
        S(b, n); b.write(struct.pack('<3f', *p))
    with open(os.path.join(out_dir, gender + '.bytes'), 'wb') as fo:
        fo.write(b.getvalue())
    print(gender, 'layers', len(layers), 'bytes', len(b.getvalue()))


for g in ('male', 'female'):
    build(g)
for s in SKINS:
    folder = 'skins/' + s
    mats = [n for n in Z.namelist() if n.startswith(folder + '/') and n.endswith('.mhmat')]
    if mats:
        m = mhmat(folder, os.path.basename(mats[0]))
        print('skin', s, copy_tex(folder, m.get('diffuseTexture', '')))
for e in EYE_TEX:
    print('eye', copy_tex('eyes/materials', e + '_eye.png'))
