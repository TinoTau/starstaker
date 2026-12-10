import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import team
D='bin/Release/net8.0/P1m.SetDuel.dll'
V=[('off',[]),('lock',['Weapons.laser.FocusLock=true']),('lock+pierce',['Weapons.laser.FocusLock=true','Weapons.laser.FocusLockPiercesDodge=true'])]
L=team('laser,laser,laser,laser','none','',0,0,0)
O={'4x rifle':'rifle,rifle,rifle,rifle','rifle/grenade':'rifle,grenade,rifle,grenade','melee':'sword,hammer,sword,hammer'}
jobs=[(e,on,vn,sets) for e in ('0.05','0.15','0.3') for on in O for vn,sets in V]
def run(j):
    e,on,vn,sets=j
    cmd=['dotnet',D,'--mode','arena-4v4','--matches','20','--a-wear',L,'--b-wear',team(O[on],'none','',0,0,0),'--aim-error',e]
    for x in sets: cmd+=['--set',x]
    f=subprocess.run(cmd,capture_output=True,text=True).stdout.strip().split('\n')[-1].split('\t')
    return (e,on,vn,f"{f[7]} ({f[8]})")
res={}
with cf.ThreadPoolExecutor(2) as ex:
    for e,on,vn,r in ex.map(run,jobs): res.setdefault((e,on),{})[vn]=r
for (e,on),d in res.items(): print(f"aim-error {e:5s} laser vs {on:14s} off {d['off']:>13s}  lock {d['lock']:>13s}  lock+pierce {d['lock+pierce']:>13s}")
