import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import team
D='bin/Release/net8.0/P1m.SetDuel.dll'
MEL='sword,hammer,sword,hammer'; RNG='rifle,grenade,laser,rifle'; LAS='laser,laser,laser,laser'; RG='rifle,grenade,rifle,grenade'; RIF='rifle,rifle,rifle,rifle'
jobs=[]
def add(tag,mode,a,b,ra=None,rb=None): jobs.append((tag,mode,a,b,ra,rb))
for mode in ('arena-4v4','zone-4v4','arena-4v4v4v4'):
    for name,args in (('none',('none','',0)),('smoke',('smoke','',0)),('smokeA4',('smoke','A',4)),('smokeB2',('smoke','B',2)),('smokeB4',('smoke','B',4))):
        add('S melee+'+name+' vs ranged',mode,team(MEL,*args,0,0),team(RNG,'none','',0,0,0))
    add('S melee+smokeB4 vs ranged+smokeB4',mode,team(MEL,'smoke','B',4,0,0),team(RNG,'smoke','B',4,0,0))
    add('S melee+smokeB4 vs melee',mode,team(MEL,'smoke','B',4,0,0),team(MEL,'none','',0,0,0))
    add('S ranged+smokeB4 vs ranged',mode,team(RNG,'smoke','B',4,0,0),team(RNG,'none','',0,0,0))
    for name,args in (('none',('none','',0)),('smokeB4',('smoke','B',4))):
        add('S laser+'+name+' vs rifle/grenade',mode,team(LAS,*args,0,0),team(RG,'none','',0,0,0))
        add('S laser+'+name+' vs melee',mode,team(LAS,*args,0,0),team(MEL,'none','',0,0,0))
for mode in ('arena-4v4','zone-4v4'):
    plain=lambda w: team(w,'none','',0,0,0,20)
    equal=lambda w: team(w,'none','',0,10,0,20)
    builds=[('L0 plain',team(LAS,'none','',0,0,0,20),None),
            ('L1 rog',team(LAS,'none','',0,0,0,20),'0-6-6'),
            ('L2 rog+fly+speed',team(LAS,'none','',0,10,10,20),'0-6-6'),
            ('L3 L2+barrier',team(LAS,'barrier','',0,10,10,20),'0-6-6'),
            ('L4 L2+barrierA4',team(LAS,'barrier','A',4,10,10,20),'0-6-6'),
            ('L5 L2+barrierB4',team(LAS,'barrier','B',4,10,10,20),'0-6-6')]
    for name,w,rog in builds:
        for on,ow in (('rifle/grenade',RG),('melee',MEL)):
            add(f'{name} vs {on} plain',mode,w,plain(ow),rog,None)
            if name[1] in '2345': add(f'{name} vs {on} rog+speed10',mode,w,equal(ow),rog,'0-6-6')
    add('R2 rifle rog+fly+speed vs melee plain',mode,team(RIF,'none','',0,10,10,20),plain(MEL),'0-6-6',None)
    add('R2 rifle rog+fly+speed vs rifle/grenade rog+speed10',mode,team(RIF,'none','',0,10,10,20),equal(RG),'0-6-6','0-6-6')
def run(j):
    tag,mode,a,b,ra,rb=j
    cmd=['dotnet',D,'--mode',mode,'--matches','20','--a-wear',a,'--b-wear',b]
    if ra: cmd+=['--a-rog',ra]
    if rb: cmd+=['--b-rog',rb]
    o=subprocess.run(cmd,capture_output=True,text=True)
    line=o.stdout.strip().split('\n')[-1] if o.stdout.strip() else 'ERR '+o.stderr[-300:]
    return mode+'\t'+tag+'\t'+'\t'.join(line.split('\t')[3:])
with cf.ThreadPoolExecutor(2) as ex:
    for r in ex.map(run,jobs): print(r,flush=True)
