# Index BodyParts3D element OBJs: file id, english name, vertex/face counts, bounds (mm)
import os, sys, re
d = sys.argv[1]; out = sys.argv[2]
rows = []
for fn in sorted(os.listdir(d)):
    if not fn.endswith('.obj'): continue
    name = ''; nv = nf = 0; b = ''
    with open(os.path.join(d, fn), encoding='utf-8', errors='replace') as f:
        for line in f:
            if line.startswith('# English name'): name = line.split(':', 1)[1].strip()
            elif line.startswith('# Bounds'): b = line.split(':', 1)[1].strip()
            elif line.startswith('v '): nv += 1
            elif line.startswith('f '): nf += 1
    rows.append(f"{fn[:-4]}\t{name}\t{nv}\t{nf}\t{b}")
open(out, 'w', encoding='utf-8').write('\n'.join(rows))
print(len(rows))
