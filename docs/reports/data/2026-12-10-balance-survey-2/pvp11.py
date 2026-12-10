import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import wear,team
D='bin/Release/net8.0/P1m.SetDuel.dll'
f=lambda w: wear(w,'none','',0,10,10,20); g=lambda w: wear(w,'none','',0,10,0,20)
T=lambda *x: '|'.join(x)
P=lambda ws: team(ws,'none','',0,0,0)
V={'now':['--set','Weapons.laser.SweepPrimeSec=0'],'sweep':[],'sweep+r16':['--set','Weapons.laser.Range=16'],'sweep+r17':['--set','Weapons.laser.Range=17'],'sweep+r18':['--set','Weapons.laser.Range=18'],'r18 only':['--set','Weapons.laser.SweepPrimeSec=0','--set','Weapons.laser.Range=18']}
L=P('laser,laser,laser,laser')
cases=[('ground laser x4 vs rifle x4',L,P('rifle,rifle,rifle,rifle')),('ground laser x4 vs rifle/grenade',L,P('rifle,grenade,rifle,grenade')),('ground laser x4 vs grenade x4',L,P('grenade,grenade,grenade,grenade')),
       ('ground laser x4 vs melee',L,P('sword,hammer,sword,hammer')),('ground laser x4 vs mixed5',L,P('rifle,sword,grenade,hammer')),
       ('mixed+laser vs mixed+rifle',P('sword,hammer,grenade,laser'),P('sword,hammer,grenade,rifle')),
       ('hover laser x4 vs rifle x4',T(*[f('laser')]*4),T(*[g('rifle')]*4))]
jobs=[(m,c,v) for m in ('arena-4v4','zone-4v4','public-arena') for c in cases for v in V]
def run(j):
    m,(tag,a,b),v=j
    out=subprocess.run(['dotnet',D,'--mode',m,'--matches','20','--a-wear',a,'--b-wear',b]+V[v],capture_output=True,text=True).stdout.strip().split('\n')
    res=[l for l in out if l.startswith(m)][-1].split('\t')
    return (m,tag,v,f"{res[7]}({res[8].split('/')[0]})")
r={}
with cf.ThreadPoolExecutor(2) as ex:
    for m,tag,v,x in ex.map(run,jobs): r.setdefault((m,tag),{})[v]=x
print(f"{'':45s}"+''.join(f"{v:>15s}" for v in V))
for (m,tag),d in r.items(): print(f"{m:12s} {tag:32s}"+''.join(f"{d[v]:>15s}" for v in V),flush=True)
