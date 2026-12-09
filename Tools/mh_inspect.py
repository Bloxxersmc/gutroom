import sys, collections
obj, tgt = sys.argv[1], sys.argv[2:]
V=[]; groups=collections.defaultdict(set); g=None
for l in open(obj):
    if l.startswith('v '): V.append([float(x) for x in l.split()[1:4]])
    elif l.startswith('g '): g=l.split()[1]
    elif l.startswith('f '):
        for t in l.split()[1:]: groups[g].add(int(t.split('/')[0])-1)
for t in tgt:
    for l in open(t):
        if l[0]=='#' or not l.strip(): continue
        i,dx,dy,dz=l.split(); i=int(i); V[i][0]+=float(dx); V[i][1]+=float(dy); V[i][2]+=float(dz)
def c(n):
    s=groups[n]; return [sum(V[i][k] for i in s)/len(s) for k in range(3)]
ys=[V[i][1] for i in groups['body']]; zs=[V[i][2] for i in groups['body']]; xs=[V[i][0] for i in groups['body']]
print('body y',min(ys),max(ys),'x',min(xs),max(xs),'z',min(zs),max(zs), 'nverts', len(groups['body']))
ground=c('joint-ground')
print('ground',ground)
for n in sorted(k for k in groups if k.startswith('joint-') and ('-l-' not in k or any(w in k for w in ['shoulder','elbow','hand','upper-leg','knee','ankle','clavicle','foot'])) and 'finger' not in k and 'toe' not in k and '-r-' not in k):
    p=c(n); print('%-28s %7.3f %7.3f %7.3f'%(n,p[0],p[1]-ground[1],p[2]))
