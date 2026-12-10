import sys
# 每身 18 点（三件 B 档各 4 点、两件 C 档各 3 点）；飞行、速度之外的点数填血瓶的充能速度、充能次数（对打斗影响最小的两项）
SLOTS={18:[("helmet","B",4),("armor","B",4),("gloves","B",4),("legs","C",3),("shoes","C",3)],20:[("helmet","A",5),("armor","A",5),("gloves","B",4),("legs","C",3),("shoes","C",3)]}
def wear(weapon, sec="none", side="", pieces=0, speed=0, flight=0, total=18):
    slots=SLOTS[total]
    left=total-speed-flight; cs=min(10,left); cc=left-cs
    assert 0<=cc<=10
    pts={s:[] for s,_,_ in slots}; room={s:n for s,_,n in slots}
    for name,total in (("flight",flight),("speed",speed),("chargespeed",cs),("chargecount",cc)):
        for s,_,_ in slots:
            if total<=0: break
            n=min(4,room[s],total)
            if n>0: pts[s].append(f"{name}{n}"); room[s]-=n; total-=n
        assert total==0,(name,total)
    out=[]
    for i,(s,g,_) in enumerate(slots):
        tag=f"{sec}-{side}" if i<pieces else "-"
        out.append(f"{s}:{g}:{'+'.join(pts[s])}:{tag}")
    out.append(f"weapon:{weapon}:1-0-0"); out.append(f"sec:{sec}")
    return ";".join(out)
def team(weapons, *a): return "|".join(wear(w,*a) for w in weapons.split(","))
if __name__=="__main__":
    a=sys.argv[1:]
    print(team(a[0],a[1],a[2],int(a[3]),int(a[4]),int(a[5])))
