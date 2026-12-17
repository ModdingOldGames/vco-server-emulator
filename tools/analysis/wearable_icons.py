"""Icon identification: which 0.70 icon (TEXTURES/prop/<id>) a screenshot crop or a wiki picture shows.

Normalised cross-correlation on a tint-robust luminance channel (shop slots the character cannot use are drawn red) plus a
colour term when the crop is untinted, over +-2 pixel shifts. Pixel-identical twins in the icon library are reported
together so a tie between copies of the same picture is not mistaken for an ambiguous match.
"""

import os, re, json, sys, hashlib
import numpy as np
from PIL import Image
def g(p):
  im=Image.open(p).convert('RGBA')
  bg=Image.new('RGBA',im.size,(0,0,0,255)); bg.alpha_composite(im)
  return np.asarray(bg.convert('RGB').resize((32,32),Image.BILINEAR),dtype=np.float32)
def feat(a, crop=2):
  l=a[...,1]*0.6+a[...,2]*0.4
  l=l[crop:32-crop,crop:32-crop]; l=l-l.mean()
  return (l/(np.linalg.norm(l)+1e-6)).reshape(-1)
def cfeat(a, crop=2):
  c=a[crop:32-crop,crop:32-crop].reshape(-1,3); c=c-c.mean(0)
  return (c/(np.linalg.norm(c)+1e-6)).reshape(-1)
class Lib:
  def __init__(s, icon_root):
    lib={}
    for ed in ['VCO070','BBO']:
      for f in os.listdir(f'{icon_root}/{ed}'):
        m=re.fullmatch(r'(\d+)\.png',f)
        if m: lib.setdefault(m.group(1),{})[ed]=f'{icon_root}/{ed}/{f}'
    s.ids=sorted(lib); s.lib=lib
    imgs=[g(lib[i].get('VCO070') or lib[i]['BBO']) for i in s.ids]
    s.L=np.stack([feat(a) for a in imgs]); s.C=np.stack([cfeat(a) for a in imgs])
    s.hash=[hashlib.md5(a.astype(np.uint8).tobytes()).hexdigest() for a in imgs]
  def match(s,p,tinted=None,k=3):
    a=g(p)
    if tinted is None: tinted = a[...,0].mean() > 1.6*a[...,1].mean()+5
    pad=np.pad(a,((2,2),(2,2),(0,0)),mode='edge')
    sc=np.full(len(s.ids),-9.0)
    for dx in range(-2,3):
      for dy in range(-2,3):
        w=pad[2+dy:34+dy,2+dx:34+dx]
        v=s.L@feat(w)
        if not tinted: v=0.5*v+0.5*(s.C@cfeat(w))
        sc=np.maximum(sc,v)
    o=np.argsort(-sc)
    res=[]; seen=set()
    for j in o:
      h=s.hash[j]
      if h in seen: 
        res[-1]['twins'].append(s.ids[j]) if res and res[-1]['hash']==h else None; continue
      seen.add(h); res.append(dict(id=s.ids[j],score=float(sc[j]),hash=h,twins=[]))
      if len(res)>=k: break
    return res, tinted
