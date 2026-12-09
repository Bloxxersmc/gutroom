# Export BodyParts3D (CC BY 4.0, (c) The Database Center for Life Science) organ and bone meshes for GUTROOM.
# usage: python -I bp3d_export.py <obj dir> <partof_element_parts.txt> <out.bytes>
# Output: little-endian binary
#   "BP3D" int32 version(1)
#   int32 nLandmarks; per landmark: str name, 3 floats
#   int32 nPieces; per piece: str name, str bone, str matKey, uint8 organ, uint8 vital, float mass,
#                  int32 nv, nv*3 floats, int32 nt, nt int32 indices
# Coordinates: metres, Unity axes (x = character's right, y = up, z = forward). BodyParts3D is mm with
# x = character's left... (right side is -x), y = backward, z = up.
import os, sys, struct
import numpy as np

objdir, partsfile, out = sys.argv[1], sys.argv[2], sys.argv[3]

concept = {}
for line in open(partsfile, encoding='utf-8'):
    c = line.rstrip('\n').split('\t')
    if len(c) < 3 or c[0] == 'concept id': continue
    concept.setdefault(c[1].lower(), []).append(c[2])

def load_obj(fid):
    v = []; f = []
    with open(os.path.join(objdir, fid + '.obj'), encoding='utf-8', errors='replace') as fh:
        for line in fh:
            if line.startswith('v '):
                p = line.split(); v.append((float(p[1]), float(p[2]), float(p[3])))
            elif line.startswith('f '):
                idx = [int(t.split('/')[0]) for t in line.split()[1:]]
                for k in range(1, len(idx) - 1): f.append((idx[0] - 1, idx[k] - 1, idx[k + 1] - 1))
    v = np.array(v, dtype=np.float64)
    # mm -> m, axes -> Unity (x: -x_bp is the character's left... see below)
    # BP3D right kidney is at -x, so the character's right is -x in BP3D. In GUTROOM the character's left is -x,
    # so x_unity = -x_bp. Front is -y_bp -> z_unity = -y_bp. Up z_bp -> y_unity.
    u = np.stack([-v[:, 0], v[:, 2], -v[:, 1]], axis=1) * 0.001
    return u, np.array(f, dtype=np.int64)

def gather(names):
    vs = []; fs = []; off = 0
    seen = set()
    for n in names:
        ids = concept.get(n.lower())
        if not ids: print('  missing concept:', n); continue
        for fid in ids:
            if fid in seen or not os.path.exists(os.path.join(objdir, fid + '.obj')): continue
            seen.add(fid)
            v, f = load_obj(fid)
            vs.append(v); fs.append(f + off); off += len(v)
    if not vs: return None, None
    return np.concatenate(vs), np.concatenate(fs)

def cluster(v, f, cell):
    q = np.floor(v / cell).astype(np.int64)
    keys, inv = np.unique(q, axis=0, return_inverse=True)
    inv = inv.reshape(-1)
    nv = np.zeros((len(keys), 3)); cnt = np.zeros(len(keys))
    np.add.at(nv, inv, v); np.add.at(cnt, inv, 1)
    nv /= cnt[:, None]
    nf = inv[f]
    ok = (nf[:, 0] != nf[:, 1]) & (nf[:, 1] != nf[:, 2]) & (nf[:, 0] != nf[:, 2])
    nf = nf[ok]
    # drop duplicate triangles (same vertex set)
    s = np.sort(nf, axis=1)
    _, first = np.unique(s, axis=0, return_index=True)
    nf = nf[np.sort(first)]
    used = np.unique(nf)
    remap = -np.ones(len(nv), dtype=np.int64); remap[used] = np.arange(len(used))
    return nv[used], remap[nf]

def simplify(v, f, target):
    if len(f) <= target: return v, f
    lo, hi = 0.0005, 0.05
    best = None
    for _ in range(14):
        mid = (lo + hi) / 2
        cv, cf = cluster(v, f, mid)
        if len(cf) > target: lo = mid
        else: hi = mid; best = (cv, cf)
    return best if best else cluster(v, f, hi)

# (piece name, [concepts], bone, matKey, organ, vital, mass, target tris)
P = [
    ('brain', ['brain'], 'Head', 'brain', 1, 1, 1.3, 9000),
    ('skull', ['skull'], 'Head', 'bone', 0, 0, 0.7, 9000),
    ('jaw', ['mandible'], 'Head', 'bone', 0, 0, 0.2, 2500),
    ('neck spine', ['cervical vertebral column'], 'Head', 'bone', 0, 0, 0.2, 3500),
    ('heart', ['heart'], 'Chest', 'heart', 1, 1, 0.35, 7000),
    ('right lung', ['right lung'], 'Chest', 'lung', 1, 0, 0.6, 6000),
    ('left lung', ['left lung'], 'Chest', 'lung', 1, 0, 0.55, 6000),
    ('windpipe', ['trachea', 'esophagus'], 'Chest', 'trachea', 1, 0, 0.1, 2500),
    ('aorta', ['aorta'], 'Chest', 'heart', 1, 0, 0.1, 2500),
    ('ribcage', ['rib cage', 'sternum'], 'Chest', 'bone', 0, 0, 0.9, 14000),
    ('upper spine', ['thoracic vertebral column'], 'Chest', 'bone', 0, 0, 0.5, 6000),
    ('right shoulder blade', ['skeleton of right pectoral girdle'], 'Chest', 'bone', 0, 0, 0.3, 3500),
    ('left shoulder blade', ['skeleton of left pectoral girdle'], 'Chest', 'bone', 0, 0, 0.3, 3500),
    ('diaphragm', ['diaphragm'], 'Chest', 'stomach', 1, 0, 0.2, 2500),
    ('liver', ['liver'], 'Abdomen', 'liver', 1, 1, 1.5, 6000),
    ('stomach', ['stomach'], 'Abdomen', 'stomach', 1, 0, 0.4, 4000),
    ('pancreas', ['pancreas'], 'Abdomen', 'pancreas', 1, 0, 0.1, 2500),
    ('right kidney', ['right kidney'], 'Abdomen', 'kidney', 1, 0, 0.15, 2500),
    ('left kidney', ['left kidney'], 'Abdomen', 'kidney', 1, 0, 0.15, 2500),
    ('small intestine', ['small intestine'], 'Abdomen', 'gut', 1, 0, 1.0, 9000),
    ('large intestine', ['large intestine'], 'Abdomen', 'gut', 1, 0, 0.8, 7000),
    ('lower spine', ['lumbar vertebral column'], 'Abdomen', 'bone', 0, 0, 0.4, 4000),
    ('bladder', ['urinary bladder'], 'Pelvis', 'bladder', 1, 0, 0.2, 1500),
    ('pelvis bone', ['bony pelvis'], 'Pelvis', 'bone', 0, 0, 1.0, 9000),
]
for side, s in (('left', 'L'), ('right', 'R')):
    P += [
        (side + ' humerus', [side + ' humerus'], 'UpperArm' + s, 'bone', 0, 0, 0.3, 3000),
        (side + ' forearm bones', [side + ' radius', side + ' ulna'], 'LowerArm' + s, 'bone', 0, 0, 0.2, 3500),
        (side + ' hand bones', ['skeleton of ' + side + ' hand proper'], 'LowerArm' + s, 'bone', 0, 0, 0.1, 6000),
        (side + ' femur', [side + ' femur'], 'Thigh' + s, 'bone', 0, 0, 0.6, 3500),
        (side + ' kneecap', [side + ' patella'], 'Thigh' + s, 'bone', 0, 0, 0.03, 600),
        (side + ' shin bones', [side + ' tibia', side + ' fibula'], 'Shin' + s, 'bone', 0, 0, 0.4, 4000),
    ]

# BodyParts3D has no lung surface: its "lung" is the bronchial tree with the pulmonary arteries and veins that
# branch through it. The lung tissue fills the space those trees occupy, so the surface is rebuilt as a closed
# envelope round them: voxelize, dilate (alveolar tissue round the terminal branches), fill, erode back, smooth,
# and keep it out of the heart (the cardiac notch / impression).
def wrap(v, f, grow=0.016, shrink=0.008, avoid=None, cell=0.003):
    from scipy import ndimage
    from skimage import measure
    pts = np.concatenate([v, v[f].mean(1)])
    lo = pts.min(0) - grow * 2; hi = pts.max(0) + grow * 2
    dims = np.ceil((hi - lo) / cell).astype(int) + 1
    g = np.zeros(dims, bool)
    q = np.floor((pts - lo) / cell).astype(int); g[q[:, 0], q[:, 1], q[:, 2]] = True
    def ball(r):
        n = int(np.ceil(r / cell)); x, y, z = np.mgrid[-n:n + 1, -n:n + 1, -n:n + 1]
        return x * x + y * y + z * z <= (r / cell) ** 2
    g = ndimage.binary_dilation(g, ball(grow))
    g = ndimage.binary_fill_holes(g)
    g = ndimage.binary_erosion(g, ball(shrink))
    if avoid is not None:
        a = np.zeros(dims, bool)
        qa = np.floor((avoid - lo) / cell).astype(int)
        ok = np.all((qa >= 0) & (qa < dims), axis=1); qa = qa[ok]
        a[qa[:, 0], qa[:, 1], qa[:, 2]] = True
        a = ndimage.binary_fill_holes(ndimage.binary_dilation(a, ball(0.008)))
        g &= ~a
    lab, n = ndimage.label(g)
    if n > 1:
        sizes = ndimage.sum(g, lab, range(1, n + 1)); g = lab == (1 + int(np.argmax(sizes)))
    d = ndimage.gaussian_filter(g.astype(np.float32), 1.6)
    verts, faces, _, _ = measure.marching_cubes(d, 0.5)
    verts = verts * cell + lo
    return verts, faces[:, ::-1].astype(np.int64)

pieces = []; raw = {}
heart_v = None
for name, cs, bone, mat, organ, vital, mass, target in P:
    v, f = gather(cs)
    if v is None: print('skip', name); continue
    if name == 'heart': heart_v = np.concatenate([v, v[f].mean(1)])
    if name.endswith(' lung'):
        n0 = len(f)
        v, f = wrap(v, f, avoid=heart_v)
        print(f'  {name}: wrapped {n0} tree tris into a {len(f)}-tri envelope')
    raw[name] = v
    sv, sf = simplify(v, f, target)
    print(f'{name:22s} {len(f):7d} -> {len(sf):6d} tris')
    pieces.append((name, bone, mat, organ, vital, mass, sv, sf))

# foot bones: everything named after foot bones of each side
for side, s in (('left', 'L'), ('right', 'R')):
    keys = ('calcaneus', 'talus', 'cuboid bone', 'cuneiform bone', 'metatarsal bone', 'toe')
    names = [n for n in concept if n.startswith(side + ' ') and any(k in n for k in keys)]
    names += ['navicular bone of ' + side + ' foot']
    v, f = gather(names)
    if v is None: print('no foot bones for', side); continue
    raw[side + ' foot bones'] = v
    sv, sf = simplify(v, f, 6000)
    print(f'{side} foot bones ({len(names)} concepts) {len(f)} -> {len(sf)} tris')
    pieces.append((side + ' foot bones', 'Shin' + s, 'bone', 0, 0, 0.1, sv, sf))

# ---- landmarks (Unity axes, metres)
L = {}
def top_region(v, frac, axis=1, high=True):
    y = v[:, axis]; lo, hi = y.min(), y.max(); span = hi - lo
    m = (y >= hi - span * frac) if high else (y <= lo + span * frac)
    return v[m]

L['head top'] = raw['skull'][raw['skull'][:, 1].argmax()]
for side in ('left', 'right'):
    hum = raw[side + ' humerus']; fa = raw[side + ' forearm bones']; hand = raw[side + ' hand bones']
    fem = raw[side + ' femur']; shin = raw[side + ' shin bones']; foot = raw.get(side + ' foot bones')
    L[side + ' shoulder'] = top_region(hum, 0.07).mean(0)
    L[side + ' elbow'] = top_region(hum, 0.05, high=False).mean(0)
    L[side + ' wrist'] = top_region(fa, 0.04, high=False).mean(0)
    L[side + ' fingertip'] = top_region(hand, 0.03, high=False).mean(0)
    head = top_region(fem, 0.08)
    medial = head[np.abs(head[:, 0]) <= np.median(np.abs(head[:, 0]))]   # femoral head is the medial knob
    L[side + ' hip'] = medial.mean(0)
    L[side + ' knee'] = top_region(fem, 0.05, high=False).mean(0)
    L[side + ' ankle'] = top_region(shin, 0.04, high=False).mean(0)
    if foot is not None:
        L[side + ' toe'] = foot[foot[:, 2].argmax()]
        L[side + ' heel'] = foot[foot[:, 2].argmin()]
# spine centre line at a few heights: vertebral bodies are the front half of each vertebra
spine = np.concatenate([raw['neck spine'], raw['upper spine'], raw['lower spine']])
for k, y in enumerate(np.linspace(spine[:, 1].min() + 0.01, spine[:, 1].max() - 0.01, 8)):
    sl = spine[np.abs(spine[:, 1] - y) < 0.012]
    L[f'spine{k}'] = np.array([0.0, y, sl[:, 2].max() - 0.02])
for k, v in L.items(): print(f'  {k:16s} {v[0]:+.3f} {v[1]:+.3f} {v[2]:+.3f}')

# skin cross-sections of the trunk/neck: at each height the torso's back, front and half-width
skin, _ = gather(['skin'])
def section(v, y, band=0.008):
    sl = v[np.abs(v[:, 1] - y) < band]
    mid = sl[np.abs(sl[:, 0]) < 0.03]
    if len(mid) < 2: return None
    back, front = mid[:, 2].min(), mid[:, 2].max()
    zc = (back + front) / 2
    side = sl[np.abs(sl[:, 2] - zc) < 0.025]
    r = side[side[:, 0] > 0.02][:, 0]; l = side[side[:, 0] < -0.02][:, 0]
    if len(r) == 0 or len(l) == 0: return None
    return back, front, (r.min() - l.max()) / 2
hipY = (L['left hip'][1] + L['right hip'][1]) / 2
levels = []
for y in np.arange(hipY - 0.05, L['head top'][1] - 0.2, 0.02):
    s = section(skin, y)
    if s: levels.append((y,) + s)
print('skin levels', len(levels))
for lv in levels[::5]: print('   y %.3f back %.3f front %.3f halfw %.3f' % lv)


def wstr(fh, s):
    b = s.encode('utf-8'); fh.write(struct.pack('<i', len(b))); fh.write(b)
with open(out, 'wb') as fh:
    fh.write(b'BP3D'); fh.write(struct.pack('<i', 2))
    fh.write(struct.pack('<i', len(L)))
    for k, v in L.items(): wstr(fh, k); fh.write(struct.pack('<3f', *v))
    fh.write(struct.pack('<i', len(levels)))
    for lv in levels: fh.write(struct.pack('<4f', *lv))
    fh.write(struct.pack('<i', len(pieces)))
    for name, bone, mat, organ, vital, mass, v, f in pieces:
        wstr(fh, name); wstr(fh, bone); wstr(fh, mat)
        fh.write(struct.pack('<BBf', organ, vital, mass))
        fh.write(struct.pack('<i', len(v))); fh.write(v.astype('<f4').tobytes())
        fh.write(struct.pack('<i', f.size)); fh.write(f.astype('<i4').tobytes())
print('wrote', out, os.path.getsize(out) // 1024, 'KB')
