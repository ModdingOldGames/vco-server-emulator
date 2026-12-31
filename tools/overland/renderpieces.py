import json,glob,os,subprocess,sys
from PIL import Image,ImageDraw
R=os.environ.get("OPENVCO_CLIENT","../voyage-century-reborn-client"); CX=R+"/Assets/StreamingAssets/ItemModels"; sys.path.insert(0,R+"/tools/item-icons")
from item_icons import VIEW,view_of
P=json.load(open(R+"/tools/item-colours/pieces.json",encoding="utf8")); O="out/overland-tools/pieces"; os.makedirs(O,exist_ok=True)
only=sys.argv[1].split(',') if len(sys.argv)>1 else list(P); jobs=[]
def job(m,c,out):
    d=[x for x in glob.glob(f"{CX}/{m}_*") if os.path.isdir(x)][0]; j=json.load(open(glob.glob(d+"/*.json")[0],encoding="utf8")); v=view_of(j); w=dict(VIEW[v]); w['zoom']=1; w.pop('middle',None)
    jobs.append(dict(glb=glob.glob(d+"/*.glb")[0],tex=f"{d}/textures/{m}"+(f"_c{c}" if c else "")+".png",view=v,out=out,id=m,**w))
for k in only: job(P[k]['Model'],P[k]['Color'],f"{O}/{k}.png")
for k in only:
    b=f"{O}/base{P[k]['Model']}.png"
    if not os.path.exists(b) and not any(x['out']==b for x in jobs): job(P[k]['Model'],0,b)
for j in jobs:
    if os.path.exists(j['out']): os.remove(j['out'])
for i in range(0,len(jobs),16):
    json.dump(jobs[i:i+16],open(O+"/jobs.json","w")); subprocess.run([r"C:\Program Files\Blender Foundation\Blender 5.2\blender.exe","-b","-P",R+"/tools/item-icons/render.py","--",O+"/jobs.json"],capture_output=True,creationflags=0x4000)
s=200; K=[k for k in P]; n=8
for part in range(0,len(K),32):
    ks=K[part:part+32]; im=Image.new('RGB',(n*s,((len(ks)+n-1)//n)*(s+14)),(70,80,95)); d=ImageDraw.Draw(im)
    for i,k in enumerate(ks):
        x,y=i%n*s,i//n*(s+14)
        for f,q in ((f"{O}/{k}.png",s),(f"{O}/base{P[k]['Model']}.png",70)):
            if os.path.exists(f):
                a=Image.open(f).convert('RGBA').resize((q,q)); im.paste(a,(x+(0 if q==s else s-q),y+14+(0 if q==s else s-q)),a)
        d.text((x+2,y+1),k,fill='white')
    im.save(f"out/overland-tools/pieces{part//32}.png")
