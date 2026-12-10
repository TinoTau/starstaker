import subprocess,sys,concurrent.futures as cf
sys.path.insert(0,'/tmp/bal2'); from wear import wear
D='bin/Release/net8.0/P1m.SetDuel.dll'
g=lambda w: wear(w,'none','',0,10,0,20)            # 地面：移动速度 10
f=lambda w: wear(w,'none','',0,10,10,20)           # 飞行 10 + 移动速度 10
fb=lambda w: wear(w,'barrier','A',4,10,10,20)      # 再带屏障 A 四件
T=lambda *x: '|'.join(x)
B={'mixed':T(g('sword'),g('hammer'),g('rifle'),g('grenade')),'melee':T(g('sword'),g('hammer'),g('sword'),g('hammer')),'ranged':T(g('rifle'),g('grenade'),g('rifle'),g('grenade'))}
base=[g('sword'),g('hammer'),g('rifle')]
A=[('4th=grenade ground',T(*base,g('grenade'))),('4th=rifle ground',T(*base,g('rifle'))),('4th=laser ground',T(*base,g('laser'))),
   ('4th=laser hover',T(*base,f('laser'))),('4th=laser hover+barrierA4',T(*base,fb('laser'))),('4th=rifle hover',T(*base,f('rifle'))),
   ('4x laser hover+barrierA4',T(*[fb('laser')]*4)),('4x rifle hover+barrierA4',T(*[fb('rifle')]*4))]
jobs=[(m,an,bn,a,B[bn]) for m in ('arena-4v4','zone-4v4') for an,a in A for bn in B]
def run(j):
    m,an,bn,a,b=j
    o=subprocess.run(['dotnet',D,'--mode',m,'--matches','20','--a-wear',a,'--b-wear',b,'--a-rog','0-6-6','--b-rog','0-6-6'],capture_output=True,text=True)
    line=o.stdout.strip().split('\n')[-1] if o.stdout.strip() else 'ERR '+o.stderr[-300:]
    return m+'\t'+an+' vs '+bn+'\t'+'\t'.join(line.split('\t')[3:])
with cf.ThreadPoolExecutor(2) as ex:
    for r in ex.map(run,jobs): print(r,flush=True)
