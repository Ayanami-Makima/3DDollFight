"""Carpentry, stone bearings, and the rear screen of the playable belfry."""
from stage_mesh import UP, X, Z, TAU, add, dye, noise, polar, mul, sub
import math

OAK=(.67,.43,.24)
END_GRAIN=(.48,.32,.24)
STONE=(.77,.74,.69)
SLATE=(.53,.59,.60)
BRASS=(.86,.67,.40)
GUNMETAL=(.41,.45,.44)

# Five full-height bays between the crossing and the east wall.
HALF_NAVE=4.68
AISLE=8.07
BAYS=(4.3,8.4,12.5,16.6,20.7,24.8)
SPRING=6.65
CROWN=11.82
ROSE_Y=6.57
ROSE_R=1.90


def bell_frame(s):
    cx,cz=-3.49,10.23
    def p(x,y,z):return (cx+x,y,cz+z)
    s.group('BellTrestle')
    for side in (-1,1):
        x=side*.78
        for end in (-1,1):
            z=end*.52
            s.box(p(x,.07,z),(.40,.18,.41),'basalt',SLATE,.035)
            s.box(p(x,.173,z),(.33,.08,.34),'masonry',STONE,.019)
            # Feet splay outwards. Each pair takes the load down from one bearing.
            s.beam(p(x,.19,z),p(x,2.59,end*.105),.176,.187,'wood',OAK,.019)
            s.box(p(x,.30,z*.94),(.20,.084,.215),'iron',GUNMETAL,.012)
        s.beam(p(x,.30,-.50),p(x,.30,.50),.18,.16,'wood',END_GRAIN,.018)
        s.beam(p(x,1.43,-.33),p(x,1.43,.33),.17,.13,'wood',END_GRAIN,.014)
        s.box(p(x,2.55,0),(.31,.19,.62),'wood',OAK,.022)
        s.box(p(x,2.675,0),(.24,.108,.34),'iron',GUNMETAL,.021)
        s.lathe(p(x,2.78,0),X,[(-.118,.145),(-.096,.154),(.091,.154),(.12,.141)],'brass',BRASS,28)
        for dz in (-.13,.13):
            s.lathe(p(x,2.73,dz),UP,[(0,.027),(.036,.027),(.036,0)],'iron',GUNMETAL,6)
    for end in (-1,1):
        z=end*.51
        s.beam(p(-.80,.36,z),p(.80,.36,z),.11,.15,'wood',OAK,.014)
        s.beam(p(-.75,.38,z),p(-.31,.77,z*.81),.11,.12,'wood',OAK,.013)
        s.beam(p(.75,.38,z),p(.31,.77,z*.81),.11,.12,'wood',OAK,.013)
        s.beam(p(-.47,.70,z*.82),p(.47,.70,z*.82),.105,.12,'wood',OAK,.013)
    s.group('BellCasting',p(0,2.78,0))
    s.lathe(p(0,2.78,0),X,[(-.98,.052),(-.95,.074),(-.60,.075),(-.5,.10),(.5,.10),(.60,.075),(.95,.074),(.98,.052),(.98,0)],'iron',GUNMETAL,24)
    s.box(p(0,2.72,0),(1.20,.245,.225),'wood',OAK,.047)
    for dx in (-.45,.45):
        s.box(p(dx,2.72,0),(.068,.254,.232),'iron',GUNMETAL,.018)
    for dx in (-.14,.14):
        s.ring(p(dx,2.50,0),X,UP,.132,.037,'brass',BRASS,32,9)
    c=p(0,1.32,0)
    # Closed bronze shell with a return up the inside. The clapper attaches beneath the crown.
    s.lathe(c,UP,[(1.10,.018),(1.09,.146),(1.03,.206),(.99,.265),(.87,.30),(.65,.333),(.43,.374),(.26,.426),(.15,.51),(.095,.567),(.054,.585),(.014,.586),(0,.560),(.026,.541),(.10,.496),(.23,.393),(.47,.335),(.72,.295),(.91,.250),(.99,.174),(1.0,.035)],'brass',BRASS,64)
    for h,rad in [(.102,.563),(.15,.511),(.80,.318),(.865,.303),(.965,.277)]:
        s.ring(add(c,(0,h,0)),X,Z,rad,.012,'brass',(.97,.78,.49),60,7)
    # A chased scallop frieze cast into the lip, below a pair of fluted mouldings.
    for k in range(20):
        angle=k*TAU/20
        strand=[]
        for j in range(7):
            t=j/6
            rise=math.sin(math.pi*t)
            strand.append(add(c,polar(.498-.044*rise,angle+t*TAU/20,.197+.067*rise)))
        s.pipe(strand,.011,'gilt',BRASS,5)
    for side in [-1,1]:
        s.ring(p(side*.58,2.78,0),(0,0,1),UP,.348,.028,'iron',GUNMETAL,36,6)
        for i in range(6):
            angle=i*TAU/6
            s.pipe([p(side*.58,2.78,0),p(side*.58,2.78+.343*math.sin(angle),.343*math.cos(angle))],.018,'brass',BRASS,6)
    s.lathe(c,UP,[(-.10,.017),(-.08,.067),(-.035,.098),(.036,.094),(.10,.052),(.17,.028),(.91,.025),(.99,.05),(1.0,0)],'iron',GUNMETAL,24)
    s.group('Structure')

def seats(s):
    for side,label in [(-1,'West'),(1,'East')]:
        for x,z,h,r,where in [(3.32,2.86,.66,1.04,'Front'),(2.51,12.11,.54,.62,'Rear')]:
            p=(side*x,h,z)
            # The front plinths carry the statue feet, the rear pair carry the votive trays.
            s.group('Seat_'+label+where,p)
            o=(p[0],0,z)
            s.lathe(o,UP,[(-.019,0),(-.019,r*1.04),(.065,r*1.04),(.10,r),(.15,r*.88),
                          (h-.132,r*.82),(h-.105,r*.91),(h-.073,r), (h,r),(h,0)],'basalt',SLATE,8)
            s.lathe(o,UP,[(.135,r*.907),(.16,r*.912),(h-.145,r*.850),(h-.129,r*.831)],'masonry',STONE,8)
            for k in range(8):
                ang=(k+.5)*TAU/8
                c=add(o,polar(.855*r,ang,h-.093))
                s.lathe(c,UP,[(0,.018),(.012,.019),(.013,0)],'brass',BRASS,8)
            s.group('Structure')
    # Two votive stands on the rear plinths free the view through to the organ.
    for side in (-1,1):
        x=side*2.51
        base=(x,.536,12.11)
        s.lathe(base,UP,[(0,.43),(.08,.44),(.14,.25),(.46,.12),(.63,.37),(.66,.38),(.66,0)],'brass',BRASS,20)
        for i in range(9):
            a=i*TAU/9
            h=.17+.24*math.sin(i*5.31)**2
            p=add(base,polar(.298,a,.65))
            s.lathe(p,UP,[(0,.048),(h,.043),(h,.001)],'hide',(.96,.82,.59),9)
            s.lathe(add(p,(0,h,0)),UP,[(0,.01),(.042,.029),(.14,0)],'lamp',(1,.57,.16),7)
    # Suspend the two lanterns from forged crooks on the inner pier shafts.
    for sign,name,z,drop in [(-1,'Front',BAYS[1],.51),(1,'Rear',BAYS[2],.57)]:
        x=sign*(HALF_NAVE-1.28)
        root=(sign*(HALF_NAVE-.32),4.87,z)
        hook=(x,4.87-drop,z)
        s.billet(root,(x,4.87,z),.076,.10,'iron',GUNMETAL)
        s.billet(add(root,(0,-.56,0)),(x+sign*.13,4.86,z),.055,.068,'iron',GUNMETAL)
        s.pipe([(x,4.87,z),hook],.013,'iron',GUNMETAL,6)
        s.group('Seat_Lamp'+name,hook)
        s.ring(add(hook,(0,.03,0)),X,UP,.044,.012,'iron',GUNMETAL,12,6)
        s.group('Structure')


def arch(s,origin,across,half_span,shoulder,rise,thickness,depth,stained=False):
    """A two-centred pointed arch. The reveal and glass follow the same arc."""
    w=half_span
    radius=(w*w+rise*rise)/(2*w)
    theta=math.atan2(rise,radius-w)
    front=(across[2],0,-across[0])
    def pt(u,y,z=0):return add(origin,add(mul(across,u),add((0,y,0),mul(front,z))))
    for side in (-1,1):
        def point(i,z=0):
            a=theta*i/10
            return pt(side*(w-radius+radius*math.cos(a)),shoulder+radius*math.sin(a),z)
        for i in range(10):
            s.billet(point(i),point(i+1),depth,thickness,'masonry',
                     dye(STONE,.81+.17*noise(i+side)),front)
        s.pipe([point(i,depth*.49) for i in range(11)],.26*thickness,'basalt',SLATE,7)
        if not stained:continue
        # Tall grey leaded lancets. Each light has stone jambs, a sill and iron saddle bars.
        s.billet(pt(side*w,0),pt(side*w,shoulder),depth,thickness,'masonry',STONE,front)
        s.billet(pt(side*w,0),pt(0,0),depth,thickness,'basalt',SLATE,front)
        n=10
        tone=(.48,.52,.52) if side<0 else (.49,.50,.47)
        for j in range(n):
            bottom,top=shoulder*j/n,shoulder*(j+1)/n
            s.face([pt(0,bottom),pt(side*w,bottom),pt(side*w,top),pt(0,top)],'grisaille',
                   dye(tone,.83+.19*noise(13*j+side)),front)
            s.billet(pt(0,top,.015),pt(side*w,top,.015),.024,.018,'iron',GUNMETAL,front)
            s.face([pt(0,shoulder),point(j),point(j+1)],'grisaille',tone,front)
    if stained:s.billet(pt(0,0,.025),pt(0,shoulder+rise,.025),.052,.035,'iron',GUNMETAL,front)


def clustered_pier(s,sign,z):
    o=(sign*HALF_NAVE,0,z)
    profile=[(-.025,.83),(.16,.83),(.20,.76),(.35,.71),(.44,.62),(.55,.59),(.62,.47),
             (SPRING-.36,.45),(SPRING-.31,.56),(SPRING-.16,.66),(SPRING,.71),(SPRING,.001)]
    s.lathe(o,UP,profile,'masonry',STONE,12)
    for j in range(8):
        shaft=add(o,polar(.45,j*TAU/8))
        s.lathe(shaft,UP,[(.38,.16),(.52,.17),(.62,.116),(SPRING-.32,.109),
                          (SPRING-.23,.162),(SPRING-.14,.15)],'masonry',dye(STONE,.83+.14*noise(j)),9)
    for h,r in [(.20,.76),(.49,.64),(3.62,.62),(3.74,.66),(SPRING-.20,.66)]:
        s.lathe(o,UP,[(h-.05,.49),(h-.03,r),(h+.036,r),(h+.065,.48)],'basalt',SLATE,12)


def nave(s):
    # The arcade is open onto a second aisle. Distant arches diminish in perspective
    # without reducing the scale of the architecture or the furniture.
    for z in BAYS:
        arch(s,(0,0,z),X,HALF_NAVE,SPRING,CROWN-SPRING,.41,.53)
        for sign in (-1,1):
            clustered_pier(s,sign,z)
            arch(s,(sign*(AISLE+HALF_NAVE)*.5,0,z),X,(AISLE-HALF_NAVE)/2,3.66,2.46,.29,.41)
            buttress=(sign*AISLE,0,z)
            s.billet(buttress,add(buttress,(0,7.93,0)),.79,.94,'masonry',SLATE)
            s.box(add(buttress,(0,.32,0)),(1.14,.70,1.14),'basalt',SLATE,.048)

    for bay,(a,b) in enumerate(zip(BAYS,BAYS[1:])):
        z=(a+b)/2
        d=(b-a)/2
        for side in (-1,1):
            arch(s,(side*HALF_NAVE,0,z),Z,d,3.70,2.83,.38,.65)
            s.billet((side*HALF_NAVE,6.67,a),(side*HALF_NAVE,6.67,b),.67,.31,'basalt',SLATE,X)
            s.billet((side*AISLE,6.72,a),(side*AISLE,6.72,b),.70,2.73,'masonry',STONE,X)
            s.billet((side*AISLE,.46,a),(side*AISLE,.46,b),.70,.98,'basalt',SLATE,X)
            for dz in (-.70,.70):
                arch(s,(side*AISLE,.86,z+dz),Z,.70,3.29,1.43,.133,.36,True)
            for j in range(2):
                zz=z+(-1 if j==0 else 1)*d*.5
                arch(s,(side*HALF_NAVE,6.72,zz),Z,d*.5,1.70,1.84,.16,.27,True)

            for end in (-1,1):
                # Cross ribs run diagonally to the keystone. Two vaulted webs meet on each rib.
                def vertex(u,v):
                    # A groin vault is the intersection of two open barrels. Its ridge
                    # stays high all the way along the nave, including at each bay boundary.
                    t=min(u,v)
                    rise=CROWN-SPRING
                    radius=(HALF_NAVE**2+rise**2)/(2*HALF_NAVE)
                    offset=radius-HALF_NAVE*(1-t)
                    return (side*HALF_NAVE*u,SPRING+math.sqrt(max(0,radius**2-offset**2)),z+end*d*v)
                grid=[math.sin(i*TAU/32) for i in range(9)]
                for i,(u,U) in enumerate(zip(grid,grid[1:])):
                    for j,(v,V) in enumerate(zip(grid,grid[1:])):
                        quad=[vertex(u,v),vertex(U,v),vertex(U,V),vertex(u,V)]
                        stone=dye(SLATE,.68+.16*noise(j+i*9+bay))
                        if i==j:
                            s.face(quad[:3],'masonry',stone,(0,-1,0))
                            s.face([quad[0],quad[2],quad[3]],'masonry',stone,(0,-1,0))
                        else:
                            s.face(quad,'masonry',stone,(0,-1,0))
                rib=[add(vertex(math.sin(k*TAU/72),math.sin(k*TAU/72)),(0,-.056,0)) for k in range(19)]
                s.pipe(rib,.147,'masonry',STONE,8)
        s.lathe((0,CROWN-.22,z),UP,[(0,0),(.03,.24),(.17,.33),(.24,.31)],'masonry',STONE,16)


def apse(s):
    # The grande rose occupies one opening in the distant wall. Grey-green
    # flashed glass stays behind a thick stone wheel and leaded tracery.
    z=BAYS[-1]
    def at(a,r,depth=0):
        return (r*math.cos(a),ROSE_Y+r*math.sin(a),z+depth)
    frame=2.52
    for i in range(64):
        a=TAU*i/64
        b=TAU*(i+1)/64
        def limit(t):return frame/max(abs(math.sin(t)),abs(math.cos(t)))
        s.face([at(a,ROSE_R),at(b,ROSE_R),at(b,limit(b)),at(a,limit(a))],
               'masonry',dye(STONE,.77+.13*noise(i//4)),(0,0,-1))
        s.face([at(a,ROSE_R),at(b,ROSE_R),at(b,ROSE_R,.34),at(a,ROSE_R,.34)],
               'basalt',SLATE,(-math.cos(a),-math.sin(a),0))
        for j,(inner,outer) in enumerate([(0,.54),(.54,1.38),(1.38,ROSE_R)]):
            tint=[(.67,.57,.41),(.52,.55,.54),(.42,.46,.48)][j]
            s.face([at(a,outer,.29),at(b,outer,.29),at(b,inner,.29),at(a,inner,.29)],
                   'clerestory',dye(tint,.82+.14*noise(i+64*j)),(0,0,-1))
    for r,w in [(.49,.066),(1.43,.070),(1.86,.10),(2.015,.11),(2.18,.043)]:
        s.ring(at(0,0,.065 if r<1.9 else -.017),X,UP,r,w,'masonry',SLATE,64,7)
    for k in range(12):
        a=k*TAU/12
        s.pipe([at(a,.45,.065),at(a,1.86,.065)],.055,'masonry',STONE,7)
        s.ring(at(a+TAU/24,1.16,.093),X,UP,.279,.041,'basalt',STONE,18,5)
    for side in (-1,1):
        s.billet((side*frame,5.9,z+.32),(side*8.65,5.9,z+.32),.47,11.86,'masonry',SLATE,Z)
        for j in range(2):
            arch(s,(side*(2.98+j*.89),2.02,z-.16),X,.42,3.94,1.36,.14,.28,True)
    for h,depth in [((ROSE_Y-frame)*.5,ROSE_Y-frame),(10.68,3.2)]:
        s.billet((-frame,h,z+.23),(frame,h,z+.23),.46,depth,'masonry',SLATE,Z)
    # Dais, altar table, shafts of the pipe organ and the stepped wooden cases.
    for j in range(5):
        s.box((0,.073+j*.145,19.47+j*.36),(8.47,.156,.39),'masonry',dye(STONE,.82+.12*noise(j)),.013)
    s.box((0,.35,23.04),(8.47,.75,3.93),'masonry',SLATE,.031)
    s.box((0,1.16,21.92),(2.86,.93,1.05),'masonry',STONE,.039)
    s.box((0,1.71,21.92),(3.15,.16,1.26),'masonry',STONE,.023)
    for side in (-1,1):
        for column in range(3):
            x=side*(1.12+column*1.08)
            base=(x,.72,23.23)
            h=2.18+column*.74
            s.box(add(base,(0,.50,0)),(1.08,1.04,.90),'wood',END_GRAIN,.027)
            for j in range(-3,4):
                foot=add(base,(j*.141,.94,0))
                top=h-.32*abs(j)
                s.lathe(foot,UP,[(0,.023),(.23,.054),(.32,.063),(top-.03,.063),(top,.072),(top,.044)],
                        'iron',dye((.72,.68,.61),.79+.17*noise(j+column)),11)
            s.box(add(base,(0,1.45,-.22)),(1.075,.093,.10),'wood',END_GRAIN,.012)
