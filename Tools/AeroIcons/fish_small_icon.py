import sys, numpy as np
from PIL import Image, ImageDraw, ImageFilter
out = sys.argv[1]
S = 1254; K = 1; W = S*K
def bez(p0,p1,p2,p3,n=60):
    t=np.linspace(0,1,n)[:,None]; u=1-t
    return (u**3*p0+3*u*u*t*p1+3*u*t*t*p2+t**3*p3)
def P(*a): return np.array(a,float)*W
# body: lens swimming right
top = bez(P(.30,.50),P(.40,.80),P(.70,.80),P(.88,.52))
bot = bez(P(.88,.52),P(.72,.22),P(.42,.20),P(.30,.50))
body = np.vstack([top,bot])
tail = np.vstack([bez(P(.34,.50),P(.24,.60),P(.16,.74),P(.10,.80),30), bez(P(.10,.80),P(.15,.62),P(.15,.38),P(.10,.20),30), bez(P(.10,.20),P(.16,.26),P(.24,.40),P(.34,.50),30)])
fin = np.vstack([bez(P(.44,.64),P(.48,.84),P(.60,.88),P(.70,.86),30), bez(P(.70,.86),P(.68,.78),P(.66,.70),P(.64,.64),20)])
belly_fin = np.vstack([bez(P(.50,.36),P(.52,.20),P(.58,.16),P(.66,.18),20), bez(P(.66,.18),P(.65,.24),P(.64,.30),P(.62,.36),20)])
def mask(poly):
    m=Image.new('L',(W,W),0); ImageDraw.Draw(m).polygon([tuple(p) for p in poly],fill=255); return m
def grad(m, top, bottom, box):
    y0,y1=box; arr=np.zeros((W,W,4),np.uint8)
    ys=np.clip((np.arange(W)[:,None]-y0)/(y1-y0),0,1)
    c=(np.array(top)[None,None,:]*(1-ys[...,None])+np.array(bottom)[None,None,:]*ys[...,None])
    arr[...,:3]=np.broadcast_to(c,(W,W,3)).astype(np.uint8); arr[...,3]=np.array(m)
    return Image.fromarray(arr,'RGBA')
OUT=(8,88,158,255); o=int(.024*W)
canvas=Image.new('RGBA',(W,W),(0,0,0,0))
def part(poly, top, bottom):
    global canvas
    m=mask(poly); ys=poly[:,1]; y0,y1=W-ys.max(),W-ys.min()
    # image y is flipped (poly in maths coords)
    flip=np.array(poly); flip[:,1]=W-flip[:,1]
    m=mask(flip); ys=flip[:,1]
    ring=Image.new('L',(W,W),0); rd=ImageDraw.Draw(ring); pts=[tuple(p) for p in flip]
    rd.polygon(pts,fill=255); rd.line(pts+[pts[0]],fill=255,width=o*2,joint='curve')
    for p in pts[::3]: rd.ellipse([p[0]-o,p[1]-o,p[0]+o,p[1]+o],fill=255)
    ol=Image.new('RGBA',(W,W),OUT); canvas=Image.composite(ol,canvas,ring)
    g=grad(m,top,bottom,(ys.min(),ys.max())); canvas=Image.alpha_composite(canvas,g)
    return flip
GREEN_T,GREEN_B=(214,255,140),(104,214,18)
part(tail,GREEN_T,GREEN_B); part(fin,GREEN_T,GREEN_B); part(belly_fin,GREEN_T,GREEN_B)
bflip=part(body,(150,232,255),(14,170,236))
d=ImageDraw.Draw(canvas)
# gill arc
gx=.42*W; d.arc([gx-.08*W,W-.66*W,gx+.08*W,W-.34*W],-60,60,fill=(10,120,190,255),width=int(.018*W))
# eye
ex,ey=.74*W,W-.57*W; r=.055*W
d.ellipse([ex-r-o*.6,ey-r-o*.6,ex+r+o*.6,ey+r+o*.6],fill=OUT); d.ellipse([ex-r,ey-r,ex+r,ey+r],fill=(255,255,255,255))
pr=.03*W; d.ellipse([ex-pr+.01*W,ey-pr,ex+pr+.01*W,ey+pr],fill=(6,52,96,255))
d.ellipse([ex-pr*.3,ey-pr*1.0,ex+pr*.4,ey-pr*.3],fill=(255,255,255,255))
# gloss highlights
gl=Image.new('RGBA',(W,W),(0,0,0,0)); gd=ImageDraw.Draw(gl)
gd.ellipse([.44*W,W-.70*W,.68*W,W-.62*W],fill=(255,255,255,215))
gd.ellipse([.13*W,W-.70*W,.17*W,W-.58*W],fill=(255,255,255,140))
gl=gl.filter(ImageFilter.GaussianBlur(.004*W))
from PIL import ImageChops
clip=ImageChops.lighter(mask(bflip),mask(np.array([[p[0],W-p[1]] for p in tail])))
a=np.minimum(np.array(gl)[...,3],np.array(clip.filter(ImageFilter.GaussianBlur(.01*W)).point(lambda v:255 if v>250 else 0)))
gl.putalpha(Image.fromarray(a.astype(np.uint8)))
canvas=Image.alpha_composite(canvas,gl)
canvas=canvas.resize((S,S),Image.LANCZOS)
canvas.save(out)
