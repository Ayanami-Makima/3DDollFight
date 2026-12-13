"""Dials in local metres. Separate hubs allow phase-locked motion about the bearing axes."""
import math
from stage_mesh import UP, X, Z, TAU, PI, dye, unit, cross, add, mul, sub, polar, xy, noise

SLATE=(.67,.64,.60)
SHALE=(.55,.54,.51)
GILT=(.91,.76,.52)
BRONZE=(.69,.49,.32)
PATINA=(.46,.59,.53)
IVORY=(.95,.85,.66)


def rose(s,origin,u,v,r,points):
    n=unit(cross(u,v))
    def pt(a,d):return add(origin,add(mul(u,d*math.cos(a)),mul(v,d*math.sin(a))))
    for k in range(points):
        a=k*TAU/points
        tip=pt(a,r*(1 if k%2==0 else .64))
        centre=pt(a,r*.21)
        for sign in (-1,1):
            s.face([centre,tip,pt(a+sign*PI/points,r*.34)],'gilt',GILT if sign==1 else BRONZE,n)


# Twelve different small asterisms in cut slate around the central compass.
ASTERS=[
    [(-3,0),(-1,1),(1,1),(2,-1),(3,-2)],
    [(-3,2),(-1,-1),(0,-2),(1,-1),(3,2)],
    [(-3,-2),(-2,2),(1,2),(3,-1),(0,0),(-2,2)],
    [(-3,0),(-1,0),(0,2),(1,0),(3,-1)],
    [(-3,-1),(1,-2),(2,0),(1,2),(-1,1),(0,0)],
    [(-3,1),(-1,-2),(0,0),(2,-1),(3,2)],
    [(-3,-2),(-2,1),(0,2),(2,1),(3,-2),(-2,1)],
    [(-3,2),(-3,0),(-2,-1),(1,-2),(3,0),(2,1)],
    [(-3,-1),(0,1),(3,0),(0,-2),(0,1),(-1,2)],
    [(-3,2),(-2,-1),(1,-2),(2,1),(3,2),(-3,2)],
    [(-3,1),(-2,2),(0,-1),(2,1),(3,-2)],
    [(-3,1),(-2,2),(0,-2),(2,1),(3,0),(2,-1)]
]


def inlaid_floor(s):
    rose(s,(0,.001,0),X,Z,.73,16)
    s.lathe((0,.001,0),UP,[(0,.17),(.002,.154),(.003,0)],'basalt',SHALE,48)
    s.ring((0,.003,0),X,Z,.175,.006,'brass',BRONZE,48,4)
    for r,metal,color in [(1.045,'gilt',GILT),(1.14,'brass',BRONZE),(1.63,'gilt',GILT),(3.07,'brass',BRONZE)]:
        s.ring((0,-.003,0),X,Z,r,.008,metal,color,96,4)
    for sector,design in enumerate(ASTERS):
        a=TAU*sector/12
        t=a-PI/12
        s.sector((0,0,0),X,Z,UP,1.15,1.625,t+.004,t+PI/6-.004,-.016,-.001,'basalt',SHALE if sector%2 else SLATE,8,.004)
        s.billet(polar(1.05,t,.001),polar(1.70,t,.001),.013,.003,'gilt',GILT,polar(1,t+PI/2))
        coords=[polar(1.38+y*.073,a+x*.06,.003) for x,y in design]
        for p,q in zip(coords,coords[1:]):
            s.billet(p,q,.006,.003,'brass',(.58,.47,.34))
        for j,p in enumerate(coords):
            s.lathe(p,UP,[(0,.034 if j==0 else .022),(.002,0)],'gilt',GILT if not j else BRONZE,8)
        for r in [1.87,2.14,2.9]:
            s.lathe(polar(r,t,.001),UP,[(0,.024),(.002,0)],'gilt',GILT,8)


def escapement(s,gear,sign):
    # The clock sits on the front of the arcade. Its two axles pass through the slate drum.
    c=(0,2.36,5.99*sign)
    n=(0,0,-sign)
    def p(x,y,offset):return add(add(c,(x,y,0)),mul(n,offset))
    def at(r,a,z):return add(p(0,0,z),xy(r,a))
    # Cast rim set into a recessed twelve-piece stone surround. The clock face
    # is made of dark oak planks. Brass lettering and hardware sit on top of it.
    s.lathe(c,n,[(-1.99,.47),(-.70,.62),(-.41,1.57),(-.15,1.74),(.014,1.70),(.016,0)],'basalt',SHALE,84)
    for k in range(12):
        a=k*TAU/12
        s.sector(c,X,UP,n,1.50,1.74,a+.004,a+TAU/12-.004,-.09,.074,'masonry',
                 dye((.65,.61,.54),.75+.30*noise(k)),6,.017)
    for i in range(-8,9):
        lo,hi=i*.144-.070,i*.144+.070
        def end(x):return math.sqrt(1.25**2-x*x)
        s.face([p(lo,-end(lo),.032),p(hi,-end(hi),.032),p(hi,end(hi),.032),p(lo,end(lo),.032)],
               'wood',dye((.47,.39,.34),.81+.29*noise(i)),n)
    s.lathe(c,n,[(.02,1.52),(.062,1.5),(.060,1.24),(.019,1.21)],'iron',(.51,.49,.45),96)
    for r,w,tint in [(1.57,.033,BRONZE),(1.49,.016,GILT),(1.24,.028,BRONZE),(1.19,.011,GILT)]:
        s.ring(p(0,0,.064),X,UP,r,w,'brass',tint,96,6)
    numerals=['XII','I','II','III','IV','V','VI','VII','VIII','IX','X','XI']
    for i,numeral in enumerate(numerals):
        # Orient the chapter ring toward the viewer on both sides of the chamber.
        a=PI/2+sign*i*TAU/12
        s.lathe(at(1.535,a,.06),n,[(0,.028),(.026,.023),(.033,0)],'brass',BRONZE,8)
        for j,ch in enumerate(numeral):
            offset=(j-(len(numeral)-1)/2)*.092
            def stroke(x,y):return add(at(1.364+y,a,.068),mul(xy(1,a+sign*PI/2),x+offset))
            for d in ([-1,1] if ch!='I' else [0]):
                s.billet(stroke(-d*.036 if ch=='X' else 0,-.082),stroke(d*.036,.082),
                         .015,.013,'gilt',IVORY,Z)
        for j in range(1,5):
            b=a+j*TAU/60
            s.billet(at(1.43,b,.067),at(1.47,b,.067),.012,.011,'brass',GILT,Z)
    # Split the axle distance in the tooth-count ratio. Cut the pinion half a pitch out of phase.
    pitch=(.849+.36)/54
    for x,count,name,color in [(-.36,36,'ClockWheel',GILT),(.849,18,'ClockPinion',(.71,.58,.40))]:
        r=count*pitch
        hub=p(x,0,.15)
        s.lathe(hub,n,[(-.12,.064),(.110,.064),(.113,0)],'gilt',BRONZE,16)
        s.group(name+str(sign),hub)
        gear(s,hub,X,UP,n,r,count,.102,'gilt',color,gap=name=='ClockPinion')
        s.ring(hub,X,UP,r*.71,.015,'gilt',IVORY,48,5)
        s.group('Structure')
    pivot=p(0,0,.32)
    # A bridge from the wheel axle holds the central hand shaft clear of the rotating spokes.
    s.billet(p(-.36,0,.261),p(0,0,.261),.055,.106,'gilt',BRONZE,Z)
    s.lathe(pivot,n,[(-.075,.074),(.02,.074),(.05,.14),(.082,.121),(.09,0)],'gilt',GILT,32)
    s.group('DialHands'+str(sign),pivot)
    for a,r in [(PI*.28,1.16),(PI*.82,.86)]:
        s.face([at(-.21,a,.32),at(.27,a-.102,.32),at(r,a,.32),at(.27,a+.102,.32)],'gilt',IVORY,n)
    s.group('Structure')


def planets(s):
    # Separate vertical axle for each armature. The pedestal caps are at y = .45.
    for sign in (-1,1):
        for z in (3.75,-3.88):
            o=(sign*4.4,.446,z)
            s.lathe(o,UP,[(0,.36),(.065,.36),(.14,.21),(.51,.105),(.68,.29),(.77,.24),(.78,0)],'gilt',BRONZE,24)
            c=add(o,(0,1.43,0))
            s.lathe(c,UP,[(-.75,.031),(.72,.035),(.74,0)],'gilt',GILT,12)
            for k in range(4):
                s.ring(add(o,(0,.16+.08*k,0)),X,Z,.206-.017*k,.017,'gilt',GILT,32,5)
            s.ring(c,X,UP,.71,.042,'gilt',GILT,48,6)
            s.group('PlanetCage'+str(sign)+'_'+str(z),c)
            tilt=unit((.74,sign*.41,0))
            s.ring(c,tilt,Z,.53,.025,'gilt',GILT,48,6)
            s.ring(c,unit((.78,-sign*.62,0)),Z,.43,.013,'brass',BRONZE,44,5)
            s.lathe(c,UP,[(.211*math.sin(i*PI/12),.211*math.cos(i*PI/12)) for i in range(-6,7)],'brass',PATINA if sign>0 else BRONZE,24)
            s.ring(c,X,Z,.218,.008,'brass',GILT,32,5)
            for k in range(3):
                s.ring(c,polar(1,k*PI/3),UP,.215,.005,'brass',BRONZE,24,4)
            s.group('Structure')
