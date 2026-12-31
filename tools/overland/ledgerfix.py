import csv,json,re,glob,io,sys,os
os.chdir(sys.argv[1]); T=re.compile(r"([^.\[{]+)|\[(\d+)\]|\{([^=}]+)=([^}]*)\}")
D={}
def follow(d,key):
    for m in T.finditer(key):
        if m[1]: d=d[m[1]]
        elif m[2]: d=d[int(m[2])]
        else:
            h=[e for e in d if (m[4] in e.get(m[3]) if isinstance(e.get(m[3]),list) else str(e.get(m[3]))==m[4])]
            if len(h)!=1: raise KeyError("%d of %s"%(len(h),m[4]))
            d=h[0]
    return d
def ok(p,k,v):
    try: x=follow(D[p],k)
    except Exception as e: return None
    if isinstance(x,bool): x=str(x).lower()
    try: return float(x)==float(v)
    except Exception: return str(x)==v or json.dumps(x)==v
def variants(k):
    a=re.sub(r"^(Articles\.[^.]+)\.(?!Set)",r"\1.Set.",k); yield a
    b=re.sub(r"\{(?![^}]*=)([^}]*)\}",r"{Name=\1}",k)
    b=re.sub(r"^((?:OVR|IDName|CJ)\w+)\.",r"{Name=\1}.",b); b=re.sub(r"\.Ingredients\.(\w+)\.",r".Ingredients{Name=\1}.",b); yield b
    yield b.replace("Goods{Name=","Goods{Item=")
    yield re.sub(r"\{Name=(\w+)\}(?=\.Chance|\.Amount)",r"{Item=\1}",b)
bad=0
for f in sorted(glob.glob("docs/values/overland*.csv")):
    t=open(f,encoding="utf8",newline="").read(); L=t.split("\n"); n=0
    for i,l in enumerate(L):
        r=next(csv.reader([l.rstrip("\r")]),[])
        if i==0 or len(r)<4 or not r[1].endswith(".json"): continue
        if r[1] not in D:
            try: D[r[1]]=json.load(open(r[1],encoding="utf-8-sig"))
            except Exception as e: print(f,i+1,e); bad+=1; continue
        s=ok(r[1],r[2],r[3])
        if s: continue
        for v in variants(r[2]):
            if ok(r[1],v,r[3]):
                L[i]=l.replace(r[1]+","+r[2]+",",r[1]+","+v+",",1); n+=1; assert L[i]!=l; break
        else: bad+=1; print(f,i+1,r[2],"ledger",r[3],"VALUE DIFFERS" if s is False else "no key")
    if n: open(f,"w",encoding="utf8",newline="").write("\n".join(L)); print(f,n,"put right")
print("left",bad)
