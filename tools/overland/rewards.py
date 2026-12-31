# takes the approved reward tables (docs/design/expedition-*-proposal.csv) into the game's data. Run again after a change of a table.
import csv,json,glob,os,re,sys,collections
os.chdir(sys.argv[1]); D="docs/design/"; rd=lambda n: list(csv.DictReader(open(D+n,encoding="utf-8-sig")))
B=dict(dmg="AddDamagePercent",crit="AddCritical",red="AddReduction",parry="AddParry",hpreg="AddHpRecovery",spreg="AddSpRecovery",hp="AddMaxHP",sp="AddMaxSP",dodge="AddDodgeRatio",hit="AddHitRatio")
bon=lambda t: {B[x.split("+")[0]]:int(x.split("+")[1]) for x in t.split()}
minus=lambda a,b: {k:a[k]-b.get(k,0) for k in a if a[k]-b.get(k,0)>0}
own,unused=[],[]; G=rd("expedition-gear-proposal.csv")+rd("expedition-gear-proposal-2.csv")+rd("expedition-gear-proposal-3.csv")+rd("expedition-gear-proposal-4.csv")+rd("expedition-gear-proposal-5.csv")+rd("expedition-gear-proposal-6.csv")+rd("expedition-gear-proposal-7.csv")+rd("expedition-gear-proposal-8.csv")+rd("expedition-gear-proposal-9.csv")+rd("expedition-gear-proposal-10.csv")+(rd("expedition-gear-proposal-11.csv") if os.path.exists("data/game/overland/articles/san-diego.json") else []); J=rd("expedition-jewellery-proposal.csv"); PG=rd("expedition-pet-gear-proposal.csv")
import subprocess; props=json.loads(subprocess.run(["git","show","d91e986f:data/game/generated/items.json"],capture_output=True,check=True).stdout.decode("utf-8-sig")); hand=json.load(open("data/game/itemprops.json",encoding="utf-8-sig"))
def was(k):
    p=dict(hand.get(k) or props["ItemProps"].get(k) or {}); p.update(props["ItemPropsResearch"].get(k) or {}); return p
points,values,found,led={}, {}, collections.defaultdict(list), []
RAISE={(r["Article"],r["Value"]):int(r["More at 5/10/15 stops"]) for r in rd("expedition-gear-raises.csv") if r["Status"].strip()=="approved"} # a later decision on top of the tables: never write it into the data alone, the next run would take it back
NOTED={(r["Article"],r["Value"]):(r["Ledger note"],r["Ledger date"]) for r in rd("expedition-ceiling-corrections.csv") if r["Ledger note"].strip()}
def row(key,name,old,new,why,file):
    note,date=NOTED.get((key,name.rsplit(".",1)[-1]),("","2026-12-28")); led.append(["overland",file,name,str(new),str(old) if old is not None else "-","-","-","reborn-change" if old is not None else "reborn-addition","docs/design/expedition-gear-proposal.csv",why+("; "+note if note else ""),date])
def copies(k,main,five,ten,fifteen,b5,b10,b15):
    out={}
    for n,v,b in ((10,ten,b10),(15,fifteen,b15)):
        d=minus(b,b5); d={**({main:v-five} if v>five else {}),**d}
        if d: out[str(n)]=d
    points[k]=out
sets={}
RIV=collections.defaultdict(dict) # the file covers tables 1 to 7 only. Do not write it anew: later tables carry their own hit points under the ceiling, and a rival would raise them over it
if os.path.exists(D+"expedition-gear-rivals.csv"):
    for r in rd("expedition-gear-rivals.csv"): RIV[r["Article"]][r["Stat"]]=(int(r["Best made or sold"]),int(r.get("Own worn skill") or 0))
FIX={r["Article"]:r for r in rd("expedition-clothes-correction.csv") if r["Apply"]=="now"} if os.environ.get("CLOTHES_CORRECTION") else {} # held: the owner is asked first
for r in G:
    k=r["Article"]; main="AddDF" if r["Kind"] in ("Clothes","Hat") else "AddAT"; v=[int(r["Ours %d stops"%n])+RAISE.get((k,main),0) for n in (5,10,15)]; b=[bon(r["Bonuses %d stops"%n]) for n in (5,10,15)]
    least=dict(zip(("AddHitRatio","AddMaxHP","AddDodgeRatio"),map(int,r["Hit HP Dodge at least"].split()))); now=was(k); new={main:v[0]}
    if r["Kind"] in ("Clothes","Hat"):
        for p,(x,own_) in RIV.get(k,{}).items(): least[p]=max(least.get(p,0), ((-(-x*21//20)+4)//5*5 if p=="AddMaxHP" else x+1)-own_)
    if k in FIX:
        f=FIX[k]; v=[int(x) for x in f["Defence corrected 5/10/15"].split("/")]; new[main]=v[0]; num=lambda c:int(f[c] or 0)
        least=dict(AddHitRatio=least.get("AddHitRatio",0),AddMaxHP=num("HP"),AddDodgeRatio=num("Dodge")); at=num("Attack (worn skill included)")
        if at: least["AddAT"]=max(0,at-RIV.get(k,{}).get("AddAT",(0,0))[1])
    for p in set(least)|set(b[0]): 
        base=max(int(now.get(p,0)) if not k.startswith("OVR") or True else 0,least.get(p,0)); x=base+b[0].get(p,0)
        if x>0 and x!=int(now.get(p,0)): new[p]=x
    if r["Weight"].strip() and k.startswith("IDName") and int(now.get("Weight",0))>int(r["Weight"]): new["Weight"]=int(r["Weight"])
    if k in ("IDName00000749","IDName00000750","IDName00000751","IDName00000752"): new.update(AddMaxHP=470,AddAT=11,AddDodgeRatio=51) # table 8's note: these had only defence
    if k in ("IDName00000564","IDName00000569"): new.update(AddMaxHP=525)
    for p,x in {"OVR13701":dict(AddMaxHP=470,AddAT=11,AddDodgeRatio=51),"OVR13703":dict(AddMaxHP=500),"OVR13204":dict(AddMaxHP=420)}.get(k,{}).items(): new[p]=max(x,new.get(p,0)) # table 9's note: table 7 had left them out
    copies(k,main,*v,*b)
    if k.startswith("OVR"): (new.update(NeedSkillLevel=int(r["Level"])) if k in ("OVR12005","OVR12105","OVR11905") else 0); (new.update(AddAT=11) if k in ("OVR14103","OVR14403","OVR13303","OVR13801","OVR13901","OVR14303","OVR13403","OVR14203","OVR14803","OVR14003","OVR14503","OVR14603","OVR14903","OVR14705") else 0); sets[k]=(new,now)
    else:
        if now.get("Binding")!=1: new["Binding"]=1
        values[k]=new
        for p,x in new.items(): row(k,"Values.%s.%s"%(k,p),now.get(p,0),x,("%s: "%r["Name"])+("bound like every find of a road, so that none is sold for silver" if p=="Binding" else "beats the best that is made or sold at level %s; no version up to 0.3.2 ever gave it (shops, quests, loot, treasures, bounties, recipes, rules in the code searched 2026-12-28; administrator commands do not count)"%r["Level"]),"data/game/overland/gear.json")
        for c in r["Cities"].split(): found[c].append(dict(Item=k,Weight=2,Why="had no source left; fits the level"))
CUT=[r for r in rd("expedition-ceiling-corrections.csv") if r["Status"].strip()=="approved"] # the ceiling: no piece above the best made one ten levels on
def cut(k,new,now):
    for r in CUT:
        if r["Article"]!=k: continue
        p=r["Value"]; stops=[int(x) for x in r["Stops"].split("/")]; to=[int(x) for x in r["After"].split("/")]; base=int(new.get(p,now.get(p,0)) or 0); old={n:base+points[k].get(str(n),{}).get(p,0) for n in (10,15)}
        want=dict(zip(stops,to))
        if 5 in want: base=want[5]; new[p]=base
        for n in (10,15):
            d=points[k].setdefault(str(n),{}); x=want.get(n,old[n])-base
            if x>0: d[p]=x
            else: d.pop(p,None)
for k in sets: cut(k,*sets[k])
for k in values: cut(k,values[k],was(k))
missing=set(sets); lost=[x for x in RAISE if x[0] not in sets and x[0] not in values]; assert not lost,("raised but in no table",lost)
for f in ["data/game/overland-articles.json"]+[x.replace("\\","/") for x in sorted(glob.glob("data/game/overland/articles/*.json"))]:
    raw=open(f,encoding="utf-8-sig",newline="").read(); j=json.loads(raw); A=j["Articles"]; nl="\r\n" if "\r\n" in raw else "\n"; hit=False
    for k in A:
        if k in sets:
            missing.discard(k); hit=True; new,now=sets[k]; s=A[k].setdefault("Set",{})
            for p,x in new.items():
                s[p]=x; row(k,"Articles.%s.Set.%s"%(k,p),None,x,"%s: beats the best a crafter makes for that level (5 stops); 10 and 15 stops add to the copy"%A[k]["Name"],f)
    if hit: open(f,"w",encoding="utf-8",newline="").write(json.dumps(j,indent=2,ensure_ascii=False).replace("\n",nl)+nl)
N={"tripoli":"A drop of brass runs round it, in a groove, and never gets to the end. They say that it's how one learns to wait at a well.",
"genoa":"Grey slate, thin as a leaf. Knock on it, and it rings, if it's any good. This one rings.",
"barcelona":"On one side there's the mountain. On the other there's nothing, and that, he said, was the side to pray to.",
"seville":"Horn and iron. The mark on it belongs to a herd that was sold long ago. The cattle still come to it.",
"madeira":"Dark red glass, with one drop of the real thing inside. Nobody's found out how one gets it open.",
"bordeaux":"A vine shoot, cut in the winter and cast in the spring. One can still count the buds.",
"suez":"Seven small stones in a ring, and one of them's turned green. The seller had said that wouldn't happen.",
"cape-town":"A leaf from the mountain, dipped in silver. In the wind it shows its other side.",
"stockholm":"Forged from what was left in the fire. It's never quite got cold since.",
"luanda":"Cast by people who'd been told what it meant, and had thought something of their own.",
"sri-lanka":"It came up in a basket of mud, with the ninth bucket. The man at the rope had wanted to stop after the eighth.",
"ulleung":"Black stone, polished by the sea. Hold it to your ear. It's still blowing.",
"magellan":"Red enamel, and a line of smoke. One lights a fire on the shore, and far off somebody lights his.",
"san-diego":"An acorn in its cup, in dark wood and gold. It's taken a blow or two. The tree wouldn't have minded.",
"san-francisco":"As long as a finger, and that was the small one. Whoever wears it doesn't say how he came by it. People ask, though.",
"seward":"Clear as water, and it doesn't melt. The old woman who gave it away wanted something warm for it."}
like={"Ring":"EspRes001002","Necklace":"EspRes001029","Badge":"EspRes001080"}; JA={}
for r in J:
    k=r["Article"]; a,df,h,dd,hp,sp=map(int,r["Rival attack defence hit dodge HP SP (ours are the same but for the main value)"].split()); v=[int(r["Ours %d stops"%n]) for n in (5,10,15)]; b=[bon(r["Bonus %d stops"%n]) for n in (5,10,15)]
    s=dict(AddAT=a,AddDF=df,AddHitRatio=h,AddDodgeRatio=dd,AddMaxHP=hp,AddMaxSP=sp); s[r["Main value"]]=v[0]
    for p,x in b[0].items(): s[p]=s.get(p,0)+x
    lv=int(r["Level"]); s.update(Level=max(1,lv//10+1) if lv<100 else 10,NeedSkill="SKILL_HAND",NeedSkillLevel=lv,AddMaxLoad=0,Binding=1)
    JA[k]=dict(Name=r["Name"],Like=like[r["Kind"]],Note=N[r["City"]],Photo=int(r["Icon"]),Price=int(r["Base price (a shop pays 5 %)"]),Set=s); copies(k,r["Main value"],*v,*b)
    found[r["City"]].append(dict(Item=k,Weight=2,Why="the city's jewel"))
    for p,x in s.items(): 
        if p not in("NeedSkill",): row(k,"Articles.%s.Set.%s"%(k,p),None,x,"%s: the values of the best jewel that is made or sold up to its level, the main value ours"%r["Name"],"data/game/overland/articles/jewels.json")
    row(k,"Articles.%s.Price"%k,None,JA[k]["Price"],"%s: level x 1,000; bound, a shop pays 5 %%"%r["Name"],"data/game/overland/articles/jewels.json")
json.dump(dict(Note="One jewel for each of sixteen cities, all our own (docs/design/expedition-jewellery-proposal.csv). The pictures are icons of retired 0.70 jewels.",Articles=JA),open("data/game/overland/articles/jewels.json","w",encoding="utf-8",newline="\n"),indent=2,ensure_ascii=False)
for r in PG:
    for c in r["Cities"].split(): found[c].append(dict(Item=r["Article"],Weight=1,Why="pet gear without another source"))
# 15 stops beat the quest prizes marked (Superior) as a whole: hit points and hit for the approved weapons
import os as _os
for r in (rd("expedition-weapons-prizes.csv") if _os.path.exists(D+"expedition-weapons-prizes.csv") else []):
    if r["Status"].strip()!="approved": continue
    d=points[r["Article"]].setdefault("15",{})
    for p,c in (("AddMaxHP","Added hit points at 15 stops"),("AddHitRatio","Added hit at 15 stops")):
        if int(r[c] or 0): d[p]=d.get(p,0)+int(r[c])
for k,o in points.items():
    for n,d in o.items():
        for p,x in d.items(): row(k,"Points.%s.%s.%s"%(k,n,p),None,x,"what a copy from %s stops has over the article"%n,"data/game/overland/gear.json")
for c in found:
    for g in found[c]: led.append(["overland","data/game/overland/gear.json","Found.%s{Item=%s}.Weight"%(c,g["Item"]),str(g["Weight"]),"-","-","-","reborn-addition","docs/design/expeditions.md",g["Why"]+"; pet gear comes half as often as gear","2026-12-28"])
json.dump(dict(ChestPercent={"5":10,"10":20,"15":30},HardChestPercent={"15":45},SalePercent=5,Values=values,Points={k:v for k,v in points.items() if v},Found={c:found[c] for c in sorted(found)}),open("data/game/overland/gear.json","w",encoding="utf-8",newline="\n"),indent=1,ensure_ascii=False)
row("-","HardChestPercent.15",None,45,"chance of an unused old article in the last chest after the harder last fight; 30 after the usual one (the coordinator)","data/game/overland/gear.json")
row("-","SalePercent",None,5,"what a shop pays of the price for a piece out of the last chest: as for found pieces (a tenth of the usual half)","data/game/overland/gear.json")
for f in glob.glob("docs/values/*.csv"):
    if f.endswith("overland-gear.csv"): continue
    raw=open(f,encoding="utf-8-sig",newline="").read()
    if "Articles.OVR" not in raw: continue
    nl="\r\n" if "\r\n" in raw else "\n"; lines=raw.split(nl); rows=[next(csv.reader([l]),[]) for l in lines]; new={(x[1],x[2]):x for x in led}; hit=0
    for i,x in enumerate(rows):
        n=new.get((x[1],x[2])) if len(x)>10 else None
        if n:
            led.remove(n); hit+=1
            if x[3]!=n[3]: x[9]="was %s; %s"%(x[3],n[9]); x[3]=n[3]; x[10]="2026-12-28"; import io; b=io.StringIO(); csv.writer(b,lineterminator="").writerow(x); lines[i]=b.getvalue()
    if hit:
        open(f,"w",encoding="utf-8",newline="").write(nl.join(lines)); print(f,hit,"rows already there")
w=csv.writer(open("docs/values/overland-gear.csv","w",encoding="utf-8",newline="")); w.writerow("area,location,key,value,client070,period,bbo,class,source,reason,decided".split(",")); w.writerows(led)
print(len(sets),"own,",sorted(missing),"without a file;",len(values),"unused;",len(JA),"jewels;",len(PG),"pet;",len(led),"rows"); print(json.dumps(values["IDName00000489"]),json.dumps(points["OVR1001"]),json.dumps(sets["OVR12501"][0]),json.dumps(sets["OVR1002"][0]))
