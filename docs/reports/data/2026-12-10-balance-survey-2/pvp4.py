import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import wear,team
D='bin/Release/net8.0/P1m.SetDuel.dll'
g=lambda w: wear(w,'none','',0,10,0,20); fb=lambda w: wear(w,'barrier','A',4,10,10,20)
T=lambda *x: '|'.join(x)
B={'mixed':T(g('sword'),g('hammer'),g('rifle'),g('grenade')),'melee':T(g('sword'),g('hammer'),g('sword'),g('hammer')),'ranged':T(g('rifle'),g('grenade'),g('rifle'),g('grenade'))}
base=[g('sword'),g('hammer'),g('rifle')]
V=[('off',[]),('lock',['Weapons.laser.FocusLock=true']),('lock+pierce',['Weapons.laser.FocusLock=true','Weapons.laser.FocusLockPiercesDodge=true'])]
jobs=[]
for m in ('arena-4v4','zone-4v4'):
    for vn,sets in V:
        jobs.append((m,vn,'plain 4x laser vs rifle/grenade',team('laser,laser,laser,laser','none','',0,0,0),team('rifle,grenade,rifle,grenade','none','',0,0,0),None,sets))
        jobs.append((m,vn,'plain 4x laser vs melee',team('laser,laser,laser,laser','none','',0,0,0),team('sword,hammer,sword,hammer','none','',0,0,0),None,sets))
        jobs.append((m,vn,'plain 4x laser vs 4x rifle',team('laser,laser,laser,laser','none','',0,0,0),team('rifle,rifle,rifle,rifle','none','',0,0,0),None,sets))
        for bn in B:
            jobs.append((m,vn,'4th=laser ground vs '+bn,T(*base,g('laser')),B[bn],'0-6-6',sets))
            jobs.append((m,vn,'4th=laser hover+barrierA4 vs '+bn,T(*base,fb('laser')),B[bn],'0-6-6',sets))
            jobs.append((m,vn,'4x laser hover+barrierA4 vs '+bn,T(*[fb('laser')]*4),B[bn],'0-6-6',sets))
def run(j):
    m,vn,tag,a,b,rog,sets=j
    cmd=['dotnet',D,'--mode',m,'--matches','20','--a-wear',a,'--b-wear',b]
    if rog: cmd+=['--a-rog',rog,'--b-rog',rog]
    for x in sets: cmd+=['--set',x]
    o=subprocess.run(cmd,capture_output=True,text=True)
    line=o.stdout.strip().split('\n')[-1] if o.stdout.strip() else 'ERR '+o.stderr[-300:]
    f=line.split('\t')
    return (m,tag,vn,f[7] if len(f)>8 else line[:200],f[8] if len(f)>8 else '')
res={}
with cf.ThreadPoolExecutor(2) as ex:
    for m,tag,vn,e,w in ex.map(run,jobs):
        res.setdefault((m,tag),{})[vn]=f"{e} ({w})"; print(m,tag,vn,e,w,sep='\t',flush=True)
print('---')
for (m,tag),d in res.items(): print(f"{m:10s} {tag:38s} off {d.get('off'):>14s}  lock {d.get('lock'):>14s}  lock+pierce {d.get('lock+pierce'):>14s}")
