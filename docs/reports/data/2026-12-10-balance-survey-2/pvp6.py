import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import wear,team
D='bin/Release/net8.0/P1m.SetDuel.dll'
g=lambda w: wear(w,'none','',0,10,0,20); f=lambda w: wear(w,'none','',0,10,10,20)
T=lambda *x: '|'.join(x)
FULL=['--aim-error','0','--set','Weapons.laser.FocusLock=true','--set','Weapons.laser.FocusLockPiercesDodge=true']
cases=[('ground plain laser x4 vs rifle x4',team('laser,laser,laser,laser','none','',0,0,0),team('rifle,rifle,rifle,rifle','none','',0,0,0),None),
       ('ground plain laser x4 vs rifle/grenade',team('laser,laser,laser,laser','none','',0,0,0),team('rifle,grenade,rifle,grenade','none','',0,0,0),None),
       ('ground plain laser x4 vs melee',team('laser,laser,laser,laser','none','',0,0,0),team('sword,hammer,sword,hammer','none','',0,0,0),None),
       ('hover laser x4 vs rifle x4 (ground)',T(*[f('laser')]*4),T(*[g('rifle')]*4),'0-6-6'),
       ('hover laser x4 vs rifle x4 (hover)',T(*[f('laser')]*4),T(*[f('rifle')]*4),'0-6-6'),
       ('hover laser x4 vs mixed',T(*[f('laser')]*4),T(g('sword'),g('hammer'),g('rifle'),g('grenade')),'0-6-6'),
       ('hover laser x4 vs melee',T(*[f('laser')]*4),T(g('sword'),g('hammer'),g('sword'),g('hammer')),'0-6-6')]
jobs=[(m,c,v) for m in ('arena-4v4','zone-4v4') for c in cases for v in ('now','all-hit')]
def run(j):
    m,(tag,a,b,rog),v=j
    cmd=['dotnet',D,'--mode',m,'--matches','20','--a-wear',a,'--b-wear',b]
    if rog: cmd+=['--a-rog',rog,'--b-rog',rog]
    if v=='all-hit': cmd+=FULL
    out=subprocess.run(cmd,capture_output=True,text=True).stdout.strip().split('\n')
    res=[l for l in out if l.startswith(m)][-1].split('\t'); las=[l for l in out if l.startswith('laser-A')]
    return (m,tag,v,f"{res[7]} ({res[8]})",las[-1].split('\t',1)[1].replace('\t',' ') if las else '')
with cf.ThreadPoolExecutor(2) as ex:
    for r in ex.map(run,jobs): print(f"{r[0]:10s} {r[1]:38s} {r[2]:8s} {r[3]:>14s}  {r[4]}",flush=True)
