"""Secondary architecture visible from the standard side-on fighting camera."""
from stage_mesh import *
from mountain_foundations import height

BRONZE=(.72,.57,.37)
METAL=(.49,.57,.60)
STONE=(.70,.69,.66)

def quay_edges(s):
    for side in [-1,1]:
        # Twin bitts, heel plates and swept mooring horns along the playable quay.
        for x,z in [(side*2.71,2.99),(side*4.71,2.70)]:
            s.box((x,.021,z),(.51,.056,.38),'iron',METAL,.023)
            for delta in [-.12,.12]:
                o=(x+delta,.04,z)
                s.lathe(o,UP,[(0,.094),(.04,.097),(.22,.065),(.26,.10),(.30,.102),(.32,.077),(.32,.001)],'iron',(.47,.59,.60),20)
            for a in [-.188,.188]:
                for b in [-.123,.123]:
                    s.lathe((x+a,.053,z+b),UP,[(0,.022),(.015,.022),(.022,.001)],'brass',BRONZE,6)
        # Recessed service panels near the front corners; edges and fasteners catch light as the camera tracks.
        for k in range(2):
            o=(side*(2.34+k*.83),.008,-.88)
            s.box(o,(.58,.013,.43),'iron',(.35,.40,.43),.005)
            for j in range(6):
                x=o[0]-.207+j*.082
                s.beam((x,.018,o[2]-.173),(x,.018,o[2]+.173),.031,.012,'iron',METAL,.004)
    for sign in [-1,1]:
        x=2.04+sign*.19
        s.pipe([(x,-.91,3.47),(x,-.04,3.47),(x,.10,3.41),(x,.11,3.34),(x,.014,3.28)],.024,'iron',METAL,9)
    for j in range(4):
        y=-.11-j*.21;s.pipe([(1.85,y,3.47),(2.23,y,3.47)],.018,'iron',BRONZE,8)

def choir_bays(s):
    # Oak choir stalls flank the nave. Arm rests, separate seat slabs and carved finials have real thickness.
    for side in [-1,1]:
        for idx in range(3):
            x=side*5.84;z=4.38+idx*.73
            s.box((x,.10,z),(.64,.20,.68),'basalt',(.49,.48,.46),.031)
            s.box((x,.37,z),(.60,.09,.60),'wood',(.60,.39,.25),.028)
            s.box((x+side*.25,.62,z),(.073,.68,.68),'wood',(.66,.41,.26),.023)
            for sign in [-1,1]:
                o=(x-side*.22,.14,z+sign*.27)
                s.lathe(o,UP,[(0,.054),(.09,.06),(.16,.035),(.44,.036),(.49,.064),(.53,.045),(.59,.017)],'wood',(.61,.40,.28),12)
                s.beam(add(o,(0,.43,0)),add(o,(side*.48,.48,0)),.065,.066,'wood',(.70,.47,.27),.014,Z)
        # A second rank recedes into the choir. Normal seat height gives the piers scale.
        for bank in range(2):
            z0=12.98+bank*4.10
            x=side*3.08
            s.box((x,.22,z0+1.21),(.63,.44,2.87),'wood',(.47,.34,.26),.014)
            s.box((x,.45,z0+1.21),(.68,.092,2.89),'wood',(.61,.42,.23),.012)
            s.box((x+side*.31,.69,z0+1.21),(.09,1.34,2.87),'wood',(.47,.31,.21),.013)
            for j in range(5):
                o=(x-side*.25,.40,z0-.19+j*.7)
                s.billet(o,add(o,(0,.45,0)),.07,.08,'wood',(.55,.39,.21))
                s.billet(add(o,(0,.43,0)),add(o,(side*.59,.52,0)),.07,.08,'wood',(.61,.44,.26))


# Trunk foot in the ridge XZ plane, followed by trunk height.
PINES=((-6.14,5.40,2.30),(-6.01,7.12,2.89),(4.69,5.46,2.48),
       (4.03,6.12,1.77),(-8.10,10.41,2.21),(-2.13,4.72,1.24))


def mountain_grove(s):
    """Bent trunks, exposed roots and asymmetrical sprays in the lee of each ledge."""
    for idx,(x,z,h) in enumerate(PINES):
        y=height(x,z)-.19
        base=(x,y,z)
        for j in range(5):
            dx,_,dz=polar(.41,j*TAU/5+idx)
            s.pipe([(x,y+.37,z),(x+dx*.47,y+.21,z+dz*.47),
                    (x+dx,height(x+dx,z+dz)-.16,z+dz)],.046,'wood',(.52,.36,.25),6)
        def tree(t,origin=base):
            return add(origin,(-.37*t*t+.09*math.sin(7*t+idx)*t,h*t,.15*math.sin(t*3)))
        for j in range(8):
            p,q=tree(j/8),tree((j+1)/8)
            r=(1-j/9)*h*.049
            s.lathe(p,unit(sub(q,p)),[(-.027,r),(distance(p,q)+.02,r*.86)],'wood',(.55,.35,.24),8)
        for j in range(16):
            t=.29+j*.045
            angle=j*2.4+idx*.83
            reach=h*(.36+.26*noise(7*idx+j))*(1-.78*t)
            trunk=tree(t)
            elbow=add(trunk,polar(.46*reach,angle,-.072))
            tip=add(trunk,polar(reach,angle,.114+.1*noise(j)))
            s.pipe([trunk,elbow,tip],.029*(1-.53*t),'wood',(.55,.40,.29),5)
            for branch in [-1,0,1]:
                twig=add(tip,polar(reach*.33,angle+1.83*branch,.062+.052*noise(idx+j+branch)))
                s.pipe([elbow,twig],.015,'wood',(.44,.33,.27),4)
                # Irregular flattened pads with alternating inner and outer needles.
                r=.45*reach
                outline=[]
                for k in range(16):
                    u=k*TAU/16
                    length=r*(.67+.24*(k%2)+.32*noise(k*7+j+idx))
                    outline.append(add(twig,polar(length,u,.065*noise(k+j+branch)-.043)))
                top=add(twig,(-.074,.065+.085*noise(j),0))
                for k,pt in enumerate(outline):
                    col=dye((.29,.52,.39),.66+.42*noise(k+j+branch+idx))
                    s.face([pt,outline[k-1],top],'needles',col,UP)
                    s.face([pt,outline[k-1],add(twig,(0,-.065,0))],'needles',dye(col,.59),mul(UP,-1))
                    # Wisps extend beyond the dense core and break up the straight silhouette.
                    if k%2 and reach>.24:
                        sprig=blend(twig,pt,.74)
                        for j2 in (-1,1):
                            offset=polar(.035,k*TAU/16+1.57*j2)
                            end=add(pt,polar(.034+.08*noise(j+k+j2),k*TAU/16+.29*j2,
                                             .098*noise(idx+branch+k*5)-.056))
                            s.face([sprig,add(pt,offset),end],'needles',dye(col,.94+.19*j2),UP)


def pavilion_details(s,o):
    """Fitted lattice screens, bracket stacks, ridge finials and lanterns at the eaves."""
    from festival import lantern
    dark=(.42,.21,.12)
    red=(.92,.27,.12)
    for sign in (-1,1):
        for depth in (-1,1):
            p=add(o,(.77*sign,0,.68*depth))
            for i in range(3):
                h=1.52+.093*i
                offset=.22+.124*i
                s.billet(add(p,(0,h,-offset)),add(p,(0,h,offset)),.11,.10,'wood',red,X)
                s.billet(add(p,(-offset,h+.036,0)),add(p,(offset,h+.036,0)),.12,.094,'wood',dark,Z)
            for h in [.23,1.30,1.50]:
                s.ring(add(p,(0,h,0)),X,Z,.091,.012,'gilt',(.88,.62,.24),16,4)
            hook=add(o,(1.16*sign,1.83,1.09*depth))
            s.billet(add(p,(0,1.68,0)),hook,.081,.09,'wood',dark)
            lantern(s,hook,.111,(1,.49,.11))
            for j in range(3):
                tail=add(hook,((j-1)*.026,-.34,0))
                s.pipe([tail,add(tail,(0,-.16+.023*j,0))],.012,'weave',red,4)
            s.pipe([add(o,(1.48*sign,2.03,1.48*depth)),
                    add(o,(1.13*sign,2.24,1.13*depth)),
                    add(o,(.33*sign,2.72,.33*depth))],.047,'gilt',BRONZE,6)
        for h in [.28,.66]:
            if sign==1:s.billet(add(o,(-.77,h,.68)),add(o,(.77,h,.68)),.065,.057,'wood',red,Z)
            s.billet(add(o,(sign*.77,h,-.68)),add(o,(sign*.77,h,.68)),.065,.057,'wood',red,X)
        for i in range(9):
            x=(i-4)*.15
            s.billet(add(o,(sign*.77,.28,x)),add(o,(sign*.77,.66,x)),.041,.045,'wood',dark)
    for i in range(10):
        x=(i-4.5)*.146
        s.billet(add(o,(x,.28,.68)),add(o,(x,.66,.68)),.035,.05,'wood',dark)
    s.box(add(o,(0,2.69,0)),(.73,.08,.73),'basalt',(.43,.49,.56))
