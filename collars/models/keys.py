"""Two-sided motor keys for the fixed transfer jambs."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
import sdk

for name in ('Park','Spin'):
    for lit in (False,True):
        v=[];f=[];m=[]
        def face(mat,rect,z):
            n=len(v)
            v.extend((x,-z,y) for x,y in rect)
            for i in range(1,len(rect)-1):
                f.append((n,n+i,n+i+1) if z>0 else (n,n+i+1,n+i))
                m.append(mat)
        def rect(x,a,b):return [(x-a,-b),(x+a,-b),(x+a,b),(x-a,b)]
        for s in (-1,1):
            face('EmissiveWhite' if lit else 'PaintedMetalYellow',rect(0,.117,.098),s*.016)
            face('PaintedMetalDarker',rect(0,.108,.089),s*.017)
            top='EmissiveWhite' if name=='Park' else 'EmissiveGreen'
            if name=='Park':
                for x in (-.028,.028):face(top,rect(x,.012,.052),s*.018)
            else:
                face(top,[(-.041,-.057),(.057,0),(-.041,.057)],s*.018)
        # Back and front keys share one model and the same collision volume.
        corners=[(x,y,z) for y in (-.098,.098) for x,z in [(-.117,-.018),(-.117,.018),(.117,.018),(.117,-.018)]]
        sdk.build(sdk.assets/'Transfer',name+('Lit' if lit else ''),[(v,f,m)],[([0,0,0],corners)])
