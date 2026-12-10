import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import wear
D='bin/Release/net8.0/P1m.SetDuel.dll'
T=lambda *x: '|'.join(x)
MODES=('arena-4v4','zone-4v4','public-arena')
SETS=[('none','none','',0),('barrier A4','barrier','A',4),('barrier B4','barrier','B',4),('smoke A4','smoke','A',4),('smoke B4','smoke','B',4),('mine A4','mine','A',4),('mine B4','mine','B',4),('eye A4','eye','A',4),('eye B4','eye','B',4),('station A4','station','A',4),('station B4','station','B',4)]
jobs=[]
# 一、白板属性 + 同一套副武器套装（双方相同）
for name,sec,side,n in SETS:
    w=lambda u: wear(u,sec,side,n,0,0,18)
    jobs.append(('1 swap  '+name,T(w('sword'),w('hammer'),w('grenade'),w('laser')),T(w('sword'),w('hammer'),w('grenade'),w('rifle')),None,[]))
    jobs.append(('2 x4    '+name,T(*[w('laser')]*4),T(*[w('rifle')]*4),None,[]))
# 二、满配（追踪 6、速度 6、移动速度 10），地面，双方相同
for name,sec,side,n in SETS[:5]+SETS[5:6]:
    w=lambda u: wear(u,sec,side,n,10,0,20)
    for r14 in (False,True):
        ex=['--set','Weapons.laser.Range=14'] if r14 else []
        tag=' r14' if r14 else ''
        jobs.append(('3 full swap '+name+tag,T(w('sword'),w('hammer'),w('grenade'),w('laser')),T(w('sword'),w('hammer'),w('grenade'),w('rifle')),'0-6-6',ex))
        jobs.append(('4 full x4   '+name+tag,T(*[w('laser')]*4),T(*[w('rifle')]*4),'0-6-6',ex))
# 三、悬停满配激光（飞行 10），对地面同样投入的对手
g=lambda u,sec='none',side='',n=0: wear(u,sec,side,n,10,0,20)
for name,sec,side,n in (SETS[0],SETS[1],SETS[2]):
    f=wear('laser',sec,side,n,10,10,20)
    for on,ob in (('mixed',T(g('sword',sec,side,n),g('hammer',sec,side,n),g('rifle',sec,side,n),g('grenade',sec,side,n))),('rifle x4',T(*[g('rifle',sec,side,n)]*4)),('melee',T(g('sword',sec,side,n),g('hammer',sec,side,n),g('sword',sec,side,n),g('hammer',sec,side,n)))):
        jobs.append(('5 hover x4 '+name+' vs '+on,T(*[f]*4),ob,'0-6-6',[]))
    jobs.append(('6 hover swap '+name,T(g('sword',sec,side,n),g('hammer',sec,side,n),g('grenade',sec,side,n),f),T(g('sword',sec,side,n),g('hammer',sec,side,n),g('grenade',sec,side,n),g('rifle',sec,side,n)),'0-6-6',[]))
alljobs=[(m,)+j for j in jobs for m in MODES]
def run(j):
    m,tag,a,b,rog,ex=j
    cmd=['dotnet',D,'--mode',m,'--matches','20','--a-wear',a,'--b-wear',b]+ex
    if rog: cmd+=['--a-rog',rog,'--b-rog',rog]
    out=subprocess.run(cmd,capture_output=True,text=True).stdout.strip().split('\n')
    res=[l for l in out if l.startswith(m)]
    if not res: return (m,tag,'ERR')
    res=res[-1].split('\t'); return (m,tag,f"{res[7]}({res[8].split('/')[0]})")
r={}
with cf.ThreadPoolExecutor(2) as ex:
    for m,tag,x in ex.map(run,alljobs): r.setdefault(tag,{})[m]=x
print(f"{'':44s}"+''.join(f"{m:>15s}" for m in MODES))
for tag,d in r.items(): print(f"{tag:44s}"+''.join(f"{d.get(m,''):>15s}" for m in MODES),flush=True)
