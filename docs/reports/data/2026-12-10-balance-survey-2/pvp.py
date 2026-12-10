import subprocess,sys,itertools,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import team
D='bin/Release/net8.0/P1m.SetDuel.dll'
MEL='sword,hammer,sword,hammer'; RNG='rifle,grenade,laser,rifle'; LAS='laser,laser,laser,laser'; RG='rifle,grenade,rifle,grenade'
jobs=[]
def add(tag,mode,a,b): jobs.append((tag,mode,a,b))
for mode in ('arena-4v4','zone-4v4','arena-4v4v4v4'):
    # 一、近战带各种副武器 对 远程不带
    for name,args in (('none',('none','',0)),('smoke',('smoke','',0)),('smokeA4',('smoke','A',4)),('smokeB2',('smoke','B',2)),('smokeB4',('smoke','B',4)),('mine',('mine','',0)),('barrier',('barrier','',0)),('station',('station','',0))):
        add('melee+'+name+' vs ranged',mode,team(MEL,*args,0,0),team(RNG,'none','',0,0,0))
    # 对手也带迷彩烟
    add('melee+smokeB4 vs ranged+smokeB4',mode,team(MEL,'smoke','B',4,0,0),team(RNG,'smoke','B',4,0,0))
    add('melee+smokeB4 vs melee',mode,team(MEL,'smoke','B',4,0,0),team(MEL,'none','',0,0,0))
    # 四、激光
    for name,args in (('none',('none','',0)),('smokeB4',('smoke','B',4))):
        add('laser+'+name+' vs rifle/grenade',mode,team(LAS,*args,0,0),team(RG,'none','',0,0,0))
        add('laser+'+name+' vs melee',mode,team(LAS,*args,0,0),team(MEL,'none','',0,0,0))
    # 三、近战的速度、飞行
    for name,sp,fl in (('speed4',4,0),('speed8',8,0),('flight10',0,10),('flight10+speed8',8,10)):
        add('melee '+name+' vs ranged',mode,team(MEL,'none','',0,sp,fl),team(RNG,'none','',0,0,0))
        add('melee '+name+' vs melee',mode,team(MEL,'none','',0,sp,fl),team(MEL,'none','',0,0,0))
    add('ranged speed8 vs ranged',mode,team(RNG,'none','',0,8,0),team(RNG,'none','',0,0,0))
    add('melee vs melee',mode,team(MEL,'none','',0,0,0),team(MEL,'none','',0,0,0))
def run(j):
    tag,mode,a,b=j
    o=subprocess.run(['dotnet',D,'--mode',mode,'--matches','20','--a-wear',a,'--b-wear',b],capture_output=True,text=True)
    line=o.stdout.strip().split('\n')[-1] if o.stdout.strip() else 'ERR '+o.stderr[-300:]
    return mode+'\t'+tag+'\t'+'\t'.join(line.split('\t')[3:])
with cf.ThreadPoolExecutor(2) as ex:
    for r in ex.map(run,jobs): print(r,flush=True)
