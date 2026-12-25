"""Two-sided motor keys for the fixed transfer jambs."""
import sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).parent))
import sdk

glyphs={'A':'699F999','C':'7888887','D':'E99999E','E':'F88E88F','F':'F88E888',
        'G':'788B997','H':'999F999','I':'E44444E','L':'888888F','M':'9FF9999',
        'O':'6999996','P':'E99E888','R':'E99EA99','S':'788611E','T':'E444444',
        'U':'9999996','Y':'9996444','W':'9999FF9','B':'E99E99E','N':'9DDBB99',
        'V':'9999966','K':'99ACCA9','X':'9966699','Z':'F12488F',
        '0':'6999996','3':'E11611E','1':'4C4444E','2':'691248F','4':'999F111','/':'1122448',
        '5':'F88E11E','6':'688E996','7':'F112444','8':'6996996','9':'6997116'}
for name,word in [('Park','LOCK'),('Spin','SPIN')]:
    for lit in (False,True):
        v=[];f=[];m=[]
        def rect(mat,x,y,a,b,z):
            n=len(v)
            v.extend((x+u,-z,y+t) for u,t in [(-a,-b),(a,-b),(a,b),(-a,b)])
            for i in (1,2):
                f.append((n,n+i,n+i+1) if z>0 else (n,n+i+1,n+i))
                m.append(mat)
        for s in (-1,1):
            rect('EmissiveWhite' if lit else 'PaintedMetalYellow',0,0,.067,.113,s*.013)
            rect('PaintedMetalDarker',0,0,.059,.105,s*.015)
            # The deck normal is local +X. Mirror lettering on opposite faces.
            for i,ch in enumerate(word):
                for j,row in enumerate(glyphs[ch]):
                    bits=int(row,16)
                    k=0
                    while k<4:
                        if not bits&(8>>k):k+=1;continue
                        start=k
                        while k<4 and bits&(8>>k):k+=1
                        y=-s*(i*5+(start+k)/2-(len(word)*5-1)/2)*.008
                        rect('EmissiveGreen' if name=='Spin' else 'EmissiveWhite',
                            (3-j)*.010,y,.00495,(k-start)*.004-.00005,s*.018)
        corners=[(x,y,z) for y in (-.113,.113) for x,z in [(-.067,-.018),(-.067,.018),(.067,.018),(.067,-.018)]]
        sdk.build(sdk.assets/'Transfer',name+('Lit' if lit else ''),[(v,f,m)],[([0,0,0],corners)])
