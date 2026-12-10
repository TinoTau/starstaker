import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import wear,team
D='bin/Release/net8.0/P1m.SetDuel.dll'
g=lambda w: wear(w,'none','',0,10,0,20); f=lambda w: wear(w,'none','',0,10,10,20); fb=lambda w: wear(w,'barrier','A',4,10,10,20)
T=lambda *x: '|'.join(x)
V={'old':['--set','Weapons.laser.FocusGraceSec=0','--set','Weapons.laser.MicroTrackMul=1'],'grace':['--set','Weapons.laser.MicroTrackMul=1'],'grace+shake':[]}
P=lambda ws: team(ws,'none','',0,0,0)
base=[g('sword'),g('hammer'),g('rifle')]
MIX=T(g('sword'),g('hammer'),g('rifle'),g('grenade')); RNG=T(g('rifle'),g('grenade'),g('rifle'),g('grenade')); MEL=T(g('sword'),g('hammer'),g('sword'),g('hammer'))
cases=[('A ground plain laser x4 vs rifle x4',P('laser,laser,laser,laser'),P('rifle,rifle,rifle,rifle'),None,[]),
 ('A ground plain laser x4 vs rifle/grenade',P('laser,laser,laser,laser'),P('rifle,grenade,rifle,grenade'),None,[]),
 ('A ground plain laser x4 vs melee',P('laser,laser,laser,laser'),P('sword,hammer,sword,hammer'),None,[]),
 ('A ground plain laser x4 vs mixed5',P('laser,laser,laser,laser'),P('rifle,sword,grenade,hammer'),None,[]),
 ('B hover laser x4 no rog vs rifle x4',T(*[f('laser')]*4),T(*[g('rifle')]*4),None,[]),
 ('B hover laser x4 no rog vs rifle/grenade',T(*[f('laser')]*4),RNG,None,[]),
 ('C hover laser x4 +A4 rog vs mixed',T(*[fb('laser')]*4),MIX,'0-6-6',[]),
 ('C hover laser x4 +A4 rog vs ranged',T(*[fb('laser')]*4),RNG,'0-6-6',[]),
 ('C hover laser x4 +A4 rog vs melee',T(*[fb('laser')]*4),MEL,'0-6-6',[]),
 ('D 4th=laser hover+A4 vs mixed',T(*base,fb('laser')),MIX,'0-6-6',[]),
 ('D 4th=laser hover+A4 vs ranged',T(*base,fb('laser')),RNG,'0-6-6',[]),
 ('D 4th=laser hover+A4 vs melee',T(*base,fb('laser')),MEL,'0-6-6',[]),
 ('D 4th=laser ground vs mixed',T(*base,g('laser')),MIX,'0-6-6',[]),
]
jobs=[(m,c,v) for m in ('arena-4v4','zone-4v4') for c in cases for v in V]
def run(j):
    m,(tag,a,b,rog,extra),v=j
    cmd=['dotnet',D,'--mode',m,'--matches','20','--a-wear',a,'--b-wear',b]+extra
    if rog: cmd+=['--a-rog',rog,'--b-rog',rog]
    cmd+=V[v]
    out=subprocess.run(cmd,capture_output=True,text=True).stdout.strip().split('\n')
    res=[l for l in out if l.startswith(m)][-1].split('\t')
    return (m,tag,v,f"{res[7]} ({res[8]})")
r={}
with cf.ThreadPoolExecutor(2) as ex:
    for m,tag,v,x in ex.map(run,jobs): r.setdefault((m,tag),{})[v]=x
for (m,tag),d in r.items(): print(f"{m:10s} {tag:42s} old {d['old']:>14s}   grace {d['grace']:>14s}   grace+shake {d['grace+shake']:>14s}",flush=True)
