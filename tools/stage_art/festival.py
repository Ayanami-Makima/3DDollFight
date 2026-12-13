"""Carpentry and waterfront for the festival ring. +Z faces the main camera's sightline."""
from stage_mesh import UP, X, Z, TAU, PI, add, mul, blend, noise, dye, polar
import math

CEDAR=(.66,.35,.18)
LACQUER=(.93,.235,.10)
CHARCOAL=(.26,.32,.40)
MIDNIGHT=(.15,.21,.29)
GOLD=(1,.72,.31)
PAPER=(1,.72,.34)


def lantern(s, hook, size, paper):
    # Hollow ribbed paper with dark end collars. The bail connects to the wire at the pivot.
    o=add(hook,(0,-1.9*size,0))
    s.pipe([hook,add(o,(0,1.25*size,0))],.012,'paper',MIDNIGHT,5)
    s.lathe(o,UP,[(size*y,size*r) for y,r in [
        (-1.21,.46),(-1,.79),(-.54,.97),(.54,.97),(1,.79),(1.21,.46)]],'paper',paper,12)
    # Small braided tails hang from the lower ferrule.
    knot=add(o,(0,-1.33*size,0))
    s.lathe(knot,UP,[(0,.018),(-.034,.014),(-.086,.023),(-.09,0)],'weave',(.56,.18,.08),6)
    for sign in (-1,1):
        s.lathe(o,UP,[(sign*1.16*size,.58*size),(sign*1.38*size,.58*size),(sign*1.38*size,0)],'paper',(.09,.06,.05),10)
        for y,r in [(.44,.975),(.82,.87)]:
            s.ring(add(o,(0,sign*y*size,0)),X,Z,r*size,.006,'paper',(.32,.12,.06),12,3)


def tiled_roof(s,p,w,depth,base,rise):
    # Hipped roof. A raised lip turns up at all four corners.
    def eave(i,t,u):
        x=w-u*.36*depth
        z=depth*(1-u)
        a,b=[(t*x,z),(x,-z*t),(-t*x,-z),(-x,z*t)][i]
        return p(a,base+rise*(u*.70+u*u*.30+.22*abs(t)**4*(1-u)),b)
    for i in range(4):
        count=12 if i%2==0 else 6
        for k in range(count):
            l=2*k/count-1
            r=l+2/count
            for j in range(3):
                a,b=j/3,(j+1)/3
                q=[eave(i,l,a),eave(i,r,a),eave(i,r,b),eave(i,l,b)]
                s.face(q[:3] if j==2 and i%2 else q,'basalt',dye(CHARCOAL,.95+.18*noise(k)),UP)
            s.billet(eave(i,l,0),eave(i,r,0),.10,.095,'wood',CEDAR)
            if i==2 or k==0:
                s.pipe([eave(i,l,t/3) for t in range(4)],.055 if not k else .022,'basalt',(.47,.52,.56),5)
    s.billet(eave(0,-1,1),eave(0,1,1),.13,.14,'basalt',CHARCOAL)


def bank_center(bank,i):
    return bank*(3.63+i*3.77),14.4+.20*i+.37*noise(i+3)


def village(s):
    # A continuous stone quay carries alternating one and two-storey timber houses.
    for bank in [-1,1]:
        for i in range(4):
            w=1.47+.21*noise(i+bank)
            x,z=bank_center(bank,i)
            def p(u,y,v):return (x+u,y,z+v)
            floors=1+(i+(bank==1))%2
            h=1.62+(floors-1)*1.46+.23*noise(2*i)
            s.billet(p(-2,-1.36,0),p(2,-1.36,0),4.8,2.04,'masonry',CHARCOAL,Z)
            s.billet(p(-2,-.29,-2.00),p(2,-.29,-2.00),.98,.17,'wood',CEDAR,Z)
            s.billet(p(-w,(h-.28)/2,0),p(w,(h-.28)/2,0),2.30,h+.29,'wood',(.84,.64,.42),Z)
            for u in [-w,0,w]:
                s.billet(p(u,-1.28,-2.37),p(u,.12,-2.37),.14,.16,'wood',CEDAR)
                s.billet(p(u,-.32,-1.16),p(u,h,-1.16),.12,.14,'wood',CHARCOAL)
            tiled_roof(s,p,w+.26,1.72,h,.64)
            for row in range(floors):
                y=.68+row*1.48
                for side in [-1,1]:
                    mid=w*side*.5
                    # Lit shoji alternate with closed timber shutters and indigo shop curtains.
                    lit=noise(mid+row+bank*7)
                    glow=dye((1,.53+.18*noise(i*3+row),.24),.44+.29*lit)
                    if row==0 and (i+side+bank)%3==0:
                        for m in range(6):
                            u=mid+(m-2.5)*.18
                            s.billet(p(u,-.20,-1.17),p(u,1.19,-1.17),.145,.04,'wood',CHARCOAL,X)
                        continue
                    for m in range(4):
                        u=mid+(m-1.5)*.27
                        s.billet(p(u,y-.41,-1.162),p(u,y+.41,-1.162),.223,.025,'paper',dye(glow,.78+.21*noise(m+lit)),X)
                    for t in [-.44,-.09,.18,.44]:
                        s.billet(p(mid-.59,y+t,-1.19),p(mid+.59,y+t,-1.19),.04,.052,'wood',CHARCOAL,Z)
            for j in range(8):
                u=(j-3.5)*w*.22
                dye_color=(.17,.25,.45) if (i+bank)%3 else (.80,.19,.10)
                s.billet(p(u,.92,-1.72),p(u,1.32,-1.72),w*.21,.027,'weave',dye_color,X)
                if j%3==1:
                    s.lathe(p(u,1.11,-1.74),Z,[(0,.082),(.001,0)],'gilt',GOLD,8)
            if floors==2:
                s.billet(p(-w-.25,1.40,-1.4),p(w+.25,1.40,-1.4),.75,.11,'basalt',CHARCOAL,Z)
                for u in (-w+.22,w-.22):
                    lantern(s,p(u,1.36,-1.61),.156,(1,.25,.065))
            for u in [-w,w]:
                s.billet(p(u,-.22,-1.71),p(u,1.41,-1.71),.09,.09,'wood',CEDAR)
            s.billet(p(-w,1.34,-1.71),p(w,1.34,-1.71),.09,.09,'wood',LACQUER)
            s.billet(p(-w,.29,-2.37),p(w,.29,-2.37),.085,.074,'wood',LACQUER)
            for j in range(9):
                u=w*(j*.25-1)
                s.billet(p(u,-.28,-2.37),p(u,.34,-2.37),.06,.06,'wood',LACQUER)
            if floors==1:
                s.billet(p(-w,1.32,-1.72),p(w,1.32,-1.72),.40,.09,'basalt',CHARCOAL,Z)
            for u in (-w,w):
                s.billet(p(u,.31,-2.37),p(u,.52,-2.37),.136,.136,'paper',(.86,.47,.15))
                s.billet(p(u,.52,-2.37),p(u,.56,-2.37),.186,.186,'basalt',CHARCOAL)

    # Stacked shrine roofs above a wooded headland, visible between the near pavilions.
    x=-6.25
    s.lathe((x,0,20),UP,[(-1.6,5.3),(.12,4.2),(1.42,2.3),(1.42,0)],'masonry',CHARCOAL,18)
    for k in range(4):
        w=1.42-.18*k
        y=1.38+k*1.16
        def p(u,h,v):return (x+u,h+y,20+v)
        s.billet(p(0,0,0),p(0,1.16,0),2*w,2*w,'wood',LACQUER)
        for j in range(-2,3):
            u=w*j*.32
            s.billet(p(u,.23,-w),p(u,.68,-w),.152*w,.034,'paper',dye(PAPER,.64),X)
        tiled_roof(s,p,w+.76,w+.60,.87,.54)
    s.lathe((x,6.23,20),UP,[(0,.17),(.13,.23),(.27,.096),(.45,.16),(1.37,0)],'brass',GOLD,10)
    # Two groves with broken silhouettes frame a clear sightline through the gate.
    for side in (-1,1):
        s.billet((side*2.35,-.77,20),(side*19,-.77,20),6.1,1.35,'basalt',CHARCOAL,Z)
        for i in range(31):
            seed=i+43*side
            x=side*(2.83+.46*i+.57*noise(seed))
            z=17.7+4.58*noise(seed+71)
            h=1.08+2.28*noise(seed+402)+.67*math.sin(i*.73)
            if -7.9<x<-4.3:h*=.69
            tint=(.125,.28,.28) if i%5 else (.45,.19,.12)
            col=dye(tint,.74+.38*noise(i+21))
            lean=.48*noise(seed+3)-.24
            s.pipe([(x,-.35,z),(x+lean,h*.5,z),(x,h,z)],.084,'wood',MIDNIGHT,5)
            for j in range(5):
                k=seed*55+j*7
                a=seed+j*2.39
                spread=.25 if j==4 else .48+.25*noise(k)
                r=.47+.32*noise(k+1)
                c=add((x,h*(.54+.115*j),z),polar(spread,a))
                s.billet((x,c[1]-.21,z),c,.068,.074,'wood',MIDNIGHT)
                # Uneven needle sprays have a brighter crown and a shaded underside.
                edge=[add(c,polar(r*(.60+.58*noise(k+n)),a+n*TAU/12,.17*noise(k+9*n))) for n in range(12)]
                for n,p in enumerate(edge):
                    q=edge[n-1]
                    s.face([p,q,add(c,(0,.54*r,0))],'needles',dye(col,.96+.18*j+.28*noise(k+n)),UP)
                    s.face([p,q,add(c,(0,-.29*r,0))],'needles',dye(col,.70),(0,-1,0))

    # Torii at the mouth of the channel. Dark stone boots extend below low water.
    def t(x,y,z=0):return (x+.36,y,12.35+z)
    for side in [-1,1]:
        base=t(side*1.40,-1.24)
        s.lathe(base,UP,[(0,.32),(.74,.3),(.77,.21),(.94,.21)],'basalt',CHARCOAL,14)
        s.lathe(base,UP,[(.78,.19),(3.81,.148),(3.84,.224),(3.98,.224)],'wood',LACQUER,14)
        s.billet(t(side*1.41,2.11,-.29),t(side*1.41,2.11,.29),.135,.135,'brass',GOLD)
    s.billet(t(-1.82,2.11),t(1.82,2.11),.18,.19,'wood',LACQUER)
    s.billet(t(0,2.12),t(0,2.74),.32,.22,'wood',LACQUER)
    # Shimenawa between the posts and an arched footbridge across the inlet beyond.
    def rope(j):
        k=j/8-1
        return t(1.42*k,1.72+.26*k*k)
    s.pipe([rope(j) for j in range(17)],.042,'hide',GOLD,6)
    for j in [2,5,8,11,14]:
        k=rope(j)
        for layer in range(3):
            h=add(k,(.032*layer,-.056*layer,0))
            s.face([add(h,(u,v,0)) for u,v in [(-.06,0),(.06,0),(.02,-.09),(-.09,-.09)]],'gilt',PAPER,Z)
    for j in range(12):
        def cap(k,y):return t((k-6)*.385,y+.205*((k-6)/6)**4)
        for y,m,c in [(2.75,'wood',LACQUER),(2.91,'basalt',CHARCOAL)]:
            s.billet(cap(j,y),cap(j+1,y),.43 if m=='basalt' else .32,.172,m,c,Z)

    def bridge(k,y):
        u=k/9-1
        return (u*2.95,.68*(1-u*u)-.26+y,14.46)
    for j in range(18):
        s.billet(bridge(j,0),bridge(j+1,0),1.27,.18,'wood',CEDAR,Z)
        for side in [-1,1]:
            a=(0,.54,.61*side)
            s.billet(add(bridge(j,0),a),add(bridge(j+1,0),a),.065,.076,'wood',LACQUER,Z)
            s.billet(add(bridge(j,0),(0,0,.61*side)),add(bridge(j,0),a),.053,.055,'wood',LACQUER)
    for j in (5,13):
        p=bridge(j,0)
        s.billet((p[0],-1.44,p[2]),p,.17,1.08,'wood',CEDAR,X)


def festoons(s):
    # The attachment curve is sampled once for the carrying rope and every hanger.
    for sign in [-1,1]:
        def anchor(i):
            x=(i-12)/12
            return (x*3.98,2.88+.60*x*x,sign*3.98)
        s.pipe([anchor(i) for i in range(25)],.016,'hide',GOLD,5)
        for i in range(1,24,2):
            lamp=anchor(i)
            s.group('FestivalLight'+str(sign)+'_'+str(i),lamp)
            lantern(s,lamp,.118 if i%4==1 else .102, (.87,.34,.19) if i%4==1 else (.99,.75,.44))
            s.group('Structure')
    s.group('Structure')
    for sign in [-1,1]:
        x=sign*3.98
        for z in (-3.98,3.98):
            for y in (1.17,1.26,2.80,3.48):
                s.box((x,y,z),(.36,.052,.36),'brass',GOLD,.012)
            # Vertical split pennants wrap around the outside faces of the pillars.
            for j in range(3):
                y=2.00+.29*j
                s.face([(x-.115,y,z-.16),(x,y+.112,z-.16),(x+.115,y,z-.16),(x,y-.112,z-.16)],'brass',GOLD,Z)


def straw(s,c,axis,index):
    # Loose ends and dyed binding visible on each sheaf around the combat ring.
    col=dye((1,.78,.43),.80+.16*noise(index))
    for i in range(9):
        a=i*PI/8
        def tuft(x,r):return add(add(c,mul(axis,x)),(axis[2]*r*math.cos(a),r*math.sin(a),-axis[0]*r*math.cos(a)))
        s.pipe([tuft(t,r) for t,r in [(-.294,.124),(-.165,.15),(.17,.15),(.297,.125)]],
               .008,'hide',col,4)
