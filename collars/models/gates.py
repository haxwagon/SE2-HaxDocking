"""Pressure leaves and bridge panels. Local XYZ in metres, pivot at each part's centre."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
import sdk
folder=sdk.assets/'Transfer'
W,G,D,Y,C,L='PaintedMetalColorable','PaintedMetalGrey','PaintedMetalDarker','PaintedMetalYellow','BrushedMetal','EmissiveWhite'
def geometry(w,h,t,door,lod,lit=False):
    v=[];f=[];m=[]
    def box(material,x,y,z,a,b,c,ch=0):
        n=len(v)
        a/=2;b/=2;c/=2
        outline=[(-a,-b),(a,-b),(a,b),(-a,b)]
        if ch and not lod:
            outline=[(-a+ch,-b),(a-ch,-b),(a,-b+ch),(a,b-ch),(a-ch,b),(-a+ch,b),(-a,b-ch),(-a,-b+ch)]
        k=len(outline)
        for dz in [-c,c]:
            for dx,dy in outline:v.append((x+dx,-z-dz,y+dy))
        def tri(i,j,l):f.append((n+i,n+j,n+l));m.append(material)
        for i in range(1,k-1):
            tri(0,i+1,i);tri(k,k+i,k+i+1)
        for i in range(k):
            j=(i+1)%k
            tri(i,j,j+k);tri(i,j+k,i+k)
    if not door:
        # One watertight skin. Change material along shared edges instead
        # of stacking thin boxes on top of the sleeve walls.
        bands=[(0,D),(.030,C),(.044,Y),(.061,D),(.103,G),(.118,D),
               (.186,G),(.201,D),(.269,G),(.284,D)]
        if lod:bands=[(0,D)]
        stops=[(u,mat) for u,mat in bands]+[(t-u,bands[i-1][1]) for i,(u,_) in reversed(list(enumerate(bands))) if i]+[(t,D)]
        for j,(u,mat) in enumerate(stops):
            n=len(v)
            v.extend((a*w/2,t/2-u,b*h/2) for a,b in [(-1,-1),(1,-1),(1,1),(-1,1)])
            if j==0:
                f.extend([(0,2,1),(0,3,2)])
                m.extend([mat]*2)
            else:
                for i in range(4):
                    a=n+i;b=n+(i+1)%4
                    f.extend([(a-4,b-4,b),(a-4,b,a)])
                    m.extend([stops[j-1][1]]*2)
        f.extend([(n,n+1,n+2),(n,n+2,n+3)])
        m.extend([D]*2)
        return v,f,m
    box(D,0,0,0,w,h,t-.012 if door and lod<2 else t)
    if lod<2:
        for s in [-1,1]:
            if door:
                box(W,0,0,s*(t/2-.005),w-.028,h-.038,.006,.035)
                box(G,0,0,s*(t/2-.0028),w*.68,h-.156,.003,.045)
                if not lod:
                    box(C,0,0,s*(t/2-.0014),w*.64,h-.188,.002,.023)
                    for d in [-1,1]:
                        box(L if lit else Y,d*(w/2-.067),0,s*(t/2-.002),.048,h-.067,.004,.01)
                        box(L if lit else D,0,d*(h/2-.121),s*(t/2-.0005),w*.52,.032,.001,.008)
                        for j in range(3):
                            box(L,(j-1)*.052,d*(h/2-.168 if h==.5 else .04),s*(t/2-.0006),.033,.019,.001,.003)
    return v,f,m
if __name__=='__main__':
    folder.mkdir(exist_ok=True)
    sdk.metadata(folder)
    for tag,x in [('Walk',1.25),('Fly',.50)]:
        leaf,width=(.375,1.6) if tag=='Walk' else (.5,1.1)
        for part,w,h,t in [('Gate',2*x,leaf,.074),('GateLit',2*x,leaf,.074),('Deck',.05,width,.6),('Jamb',2*x,.05,.6)]:
            key=tag+part
            box=[(u*w/2,v*h/2,z*t/2) for v in (-1,1) for u,z in [(-1,-1),(-1,1),(1,1),(1,-1)]]
            sdk.build(folder,key,[geometry(w,h,t,part.startswith('Gate'),lod,part=='GateLit') for lod in (range(3) if part.startswith("Gate") else (0,2))], [([0,0,0],box)])
