"""Software renderer for the GLB files OpenVCO.Dump writes, and the garment-icon matcher.

Used by wearable_appearance.py: an article's icon (a 32x32 picture the original artists rendered from the body model) is
compared with our own render of every 0.70 body model (front view, head left out, each TexColor variant), so the icon
names the model it was made from. No game asset is copied: renders and icons stay in the work folder.
"""

import json, struct, io, sys
import numpy as np
from PIL import Image
CT={5120:np.int8,5121:np.uint8,5122:np.int16,5123:np.uint16,5125:np.uint32,5126:np.float32}
NC={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}
def load(path):
  b=open(path,'rb').read()
  assert b[:4]==b'glTF'
  off=12; js=None; bin_=None
  while off<len(b):
    ln,typ=struct.unpack_from('<II',b,off); data=b[off+8:off+8+ln]; off+=8+ln
    if typ==0x4E4F534A: js=json.loads(data)
    elif typ==0x004E4942: bin_=data
  return js,bin_
def acc(js,bin_,i):
  a=js['accessors'][i]; bv=js['bufferViews'][a['bufferView']]
  dt=CT[a['componentType']]; n=NC[a['type']]
  start=bv.get('byteOffset',0)+a.get('byteOffset',0)
  stride=bv.get('byteStride',0); isz=np.dtype(dt).itemsize*n
  if stride and stride!=isz:
    raw=np.frombuffer(bin_,dtype=np.uint8,count=stride*a['count'],offset=start).reshape(a['count'],stride)[:,:isz]
    arr=np.frombuffer(raw.tobytes(),dtype=dt).reshape(a['count'],n)
  else:
    arr=np.frombuffer(bin_,dtype=dt,count=a['count']*n,offset=start).reshape(a['count'],n)
  return arr
def mat_of(node):
  if 'matrix' in node: return np.array(node['matrix'],dtype=np.float64).reshape(4,4).T
  M=np.eye(4)
  t=node.get('translation',[0,0,0]); r=node.get('rotation',[0,0,0,1]); s=node.get('scale',[1,1,1])
  x,y,z,w=r
  R=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
  M[:3,:3]=R*np.array(s); M[:3,3]=t; return M
def triangles(path, skip=()):
  js,bin_=load(path)
  imgs={}
  def tex(mi):
    if mi is None: return None
    m=js['materials'][mi]; t=m.get('pbrMetallicRoughness',{}).get('baseColorTexture')
    if not t: return None
    src=js['textures'][t['index']]['source']
    if src not in imgs:
      im=js['images'][src]; bv=js['bufferViews'][im['bufferView']]
      o=bv.get('byteOffset',0)
      imgs[src]=np.asarray(Image.open(io.BytesIO(bin_[o:o+bv['byteLength']])).convert('RGBA'))
    return imgs[src]
  out=[]
  world={}
  def wm(ni,P):
    n=js['nodes'][ni]; M=P@mat_of(n); world[ni]=M
    for c in n.get('children',[]): wm(c,M)
  for r in js['scenes'][js.get('scene',0)]['nodes']: wm(r,np.eye(4))
  def walk(ni,P):
    n=js['nodes'][ni]; M=P@mat_of(n)
    if 'mesh' in n and not any(str(n.get('name','')).startswith(s) for s in skip):
      for pr in js['meshes'][n['mesh']]['primitives']:
        if pr.get('mode',4)!=4: continue
        pos=acc(js,bin_,pr['attributes']['POSITION']).astype(np.float64)
        if 'skin' not in n:
          pos=(np.c_[pos,np.ones(len(pos))]@M.T)[:,:3]
        elif 'JOINTS_0' in pr['attributes']:
          sk=js['skins'][n['skin']]
          ibm=acc(js,bin_,sk['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1) if 'inverseBindMatrices' in sk else np.tile(np.eye(4),(len(sk['joints']),1,1))
          JM=np.stack([world[j]@ibm[k] for k,j in enumerate(sk['joints'])])
          J=acc(js,bin_,pr['attributes']['JOINTS_0']).astype(int); Wt=acc(js,bin_,pr['attributes']['WEIGHTS_0']).astype(np.float64)
          if Wt.dtype!=np.float64 or Wt.max()>1.5: Wt=Wt/ (Wt.sum(1,keepdims=True)+1e-9)
          h=np.c_[pos,np.ones(len(pos))]
          acc_=np.zeros((len(pos),4))
          for c in range(J.shape[1]):
            acc_+= Wt[:,c:c+1]*np.einsum('nij,nj->ni',JM[J[:,c]],h)
          pos=acc_[:,:3]
        uv=acc(js,bin_,pr['attributes']['TEXCOORD_0']).astype(np.float64) if 'TEXCOORD_0' in pr['attributes'] else np.zeros((len(pos),2))
        idx=acc(js,bin_,pr['indices']).reshape(-1,3) if 'indices' in pr else np.arange(len(pos)).reshape(-1,3)
        out.append((pos,uv,idx,tex(pr.get('material'))))
    for c in n.get('children',[]): walk(c,M)
  sc=js['scenes'][js.get('scene',0)]
  for r in sc['nodes']: walk(r,np.eye(4))
  return out
def render(path, size=96, view='front', yaw=0.0, pitch=0.0, roll=0.0, pad=0.06, skip=(), Rm=None, tris=None):
  tris=tris if tris is not None else triangles(path, skip)
  # rotation
  def rot(a,ax):
    c,s=np.cos(a),np.sin(a)
    return {'x':np.array([[1,0,0],[0,c,-s],[0,s,c]]),'y':np.array([[c,0,s],[0,1,0],[-s,0,c]]),'z':np.array([[c,-s,0],[s,c,0],[0,0,1]])}[ax]
  base=np.eye(3) if view not in ('front','side','top','back') else {'front':np.eye(3),'side':rot(np.pi/2,'y'),'top':rot(np.pi/2,'x'),'back':rot(np.pi,'y')}[view]
  R=rot(roll,'z')@rot(pitch,'x')@rot(yaw,'y')@base
  if Rm is not None: R=Rm
  allp=np.concatenate([t[0] for t in tris])@R.T
  lo=allp[:,:2].min(0); hi=allp[:,:2].max(0); span=(hi-lo).max()*(1+2*pad)
  ctr=(lo+hi)/2
  img=np.zeros((size,size,3)); depth=np.full((size,size),-1e9); mask=np.zeros((size,size),bool)
  for pos,uv,idx,tex in tris:
    p=pos@R.T
    sx=(p[:,0]-ctr[0])/span*size+size/2; sy=size/2-(p[:,1]-ctr[1])/span*size; sz=p[:,2]
    for a,b,c in idx:
      x0,x1,x2=sx[a],sx[b],sx[c]; y0,y1,y2=sy[a],sy[b],sy[c]
      minx=max(int(np.floor(min(x0,x1,x2))),0); maxx=min(int(np.ceil(max(x0,x1,x2))),size-1)
      miny=max(int(np.floor(min(y0,y1,y2))),0); maxy=min(int(np.ceil(max(y0,y1,y2))),size-1)
      if minx>maxx or miny>maxy: continue
      den=(y1-y2)*(x0-x2)+(x2-x1)*(y0-y2)
      if abs(den)<1e-12: continue
      X,Y=np.meshgrid(np.arange(minx,maxx+1)+0.5,np.arange(miny,maxy+1)+0.5)
      w0=((y1-y2)*(X-x2)+(x2-x1)*(Y-y2))/den; w1=((y2-y0)*(X-x2)+(x0-x2)*(Y-y2))/den; w2=1-w0-w1
      ins=(w0>=-1e-6)&(w1>=-1e-6)&(w2>=-1e-6)
      if not ins.any(): continue
      z=w0*sz[a]+w1*sz[b]+w2*sz[c]
      sub=depth[miny:maxy+1,minx:maxx+1]
      upd=ins&(z>sub)
      if not upd.any(): continue
      if tex is not None:
        u=w0*uv[a,0]+w1*uv[b,0]+w2*uv[c,0]; v=w0*uv[a,1]+w1*uv[b,1]+w2*uv[c,1]
        th,tw=tex.shape[:2]
        tx=(np.mod(u,1)*tw).astype(int).clip(0,tw-1); ty=(np.mod(v,1)*th).astype(int).clip(0,th-1)
        col=tex[ty,tx,:3].astype(float); al=tex[ty,tx,3]
      else:
        col=np.full(X.shape+(3,),180.0)
      # flat shade by normal
      n=np.cross(p[b]-p[a],p[c]-p[a]); nn=np.linalg.norm(n)
      shade=0.55+0.45*abs(n[2]/nn) if nn>0 else 1
      sub[upd]=z[upd]
      im=img[miny:maxy+1,minx:maxx+1]; im[upd]=col[upd]*shade
      mask[miny:maxy+1,minx:maxx+1]|=upd
  return img.clip(0,255).astype(np.uint8), mask


# ---- garment icon <-> body render matching ----

import sys, os, json
import numpy as np
from PIL import Image
def icon_fg(a):
  a=a.astype(np.float64)
  # background per row from 2 edge columns each side
  edge=np.concatenate([a[:,:2],a[:,-2:]],1)
  bg=np.median(edge,1)            # (32,3)
  d=np.sqrt(((a-bg[:,None,:])**2).sum(2))
  blue=(a[...,2]>a[...,0]+18)&(a[...,2]>a[...,1]+8)&(a.sum(2)<330)
  m=(d>38)&~(blue&(d<70))
  return m
def bbox(m):
  ys,xs=np.where(m)
  if len(ys)==0: return None
  return ys.min(),ys.max()+1,xs.min(),xs.max()+1
def norm_patch(img,mask,H=40,W=24):
  b=bbox(mask)
  if b is None: return None,None
  y0,y1,x0,x1=b
  im=Image.fromarray(img[y0:y1,x0:x1].astype(np.uint8)).resize((W,H),Image.BILINEAR)
  mk=Image.fromarray((mask[y0:y1,x0:x1]*255).astype(np.uint8)).resize((W,H),Image.BILINEAR)
  return np.asarray(im,dtype=np.float64), np.asarray(mk,dtype=np.float64)/255>0.5
def score(A,Am,B,Bm):
  inter=Am&Bm; uni=Am|Bm
  iou=inter.sum()/max(uni.sum(),1)
  if inter.sum()<20: return iou*0.5, iou, 0
  a=A[inter]; b=B[inter]
  a=a/ (a.mean()+1e-6); b=b/(b.mean()+1e-6)
  # chroma
  ca=a/ (a.sum(1,keepdims=True)+1e-6); cb=b/(b.sum(1,keepdims=True)+1e-6)
  cd=np.abs(ca-cb).sum(1).mean()          # 0..~1
  la=a.sum(1); lb=b.sum(1); la=(la-la.mean())/(la.std()+1e-6); lb=(lb-lb.mean())/(lb.std()+1e-6)
  lc=(la*lb).mean()                         # -1..1
  col=max(0,1-cd*3)*0.6+0.4*max(0,lc)
  return 0.35*iou+0.65*col, iou, col
FR=(0.45,0.55,0.65,0.75,0.85,1.0)
def cut(img,mask,f):
  b=bbox(mask)
  y0,y1,x0,x1=b; y1=y0+max(4,int(round((y1-y0)*f)))
  m=mask.copy(); m[y1:]=False
  return norm_patch(img,m)
class Bodies:
  def __init__(s, d):
    s.ids=[]; s.P=[]
    for f in sorted(os.listdir(d)):
      if not f.endswith('.png'): continue
      a=np.asarray(Image.open(os.path.join(d,f)).convert('RGBA'))
      if bbox(a[...,3]>0) is None: continue
      s.ids.append(f[:-4]); s.P.append([cut(a[...,:3],a[...,3]>0,fr) for fr in FR])
  def rank(s, iconpath, parity=None, k=5):
    a=np.asarray(Image.open(iconpath).convert('RGB'))
    m=icon_fg(a); p,pm=norm_patch(a,m)
    if p is None: return []
    out=[]
    cutb = bbox(m)[1]>=31
    for i,cuts in zip(s.ids,s.P):
      if parity is not None and int(i[:7])%2!=parity: continue
      best=max((score(p,pm,q,qm)+(fr,)) for fr,(q,qm) in zip(FR,cuts) if (cutb or fr==1.0))
      out.append((best[0],i,round(best[1],3),round(best[2],3),best[3]))
    out.sort(reverse=True); return out[:k]
