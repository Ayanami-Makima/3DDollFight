"""Additional architectural meshes for the three playable courts."""
from performance_sets import *
from waterfront import BOAT_ORIGIN, BOAT_STATIONS, cargo_wharves, quay_crane
from belfry_frames import bell_frame, seats, nave, apse
from mountain_foundations import build as build_summit
from arena_dressing import quay_edges, choir_bays, mountain_grove, pavilion_details

def wheelhouse(s, origin):
 """Build the four walls around rebated windows; the roof bears on their common top edge."""
 half_length, half_width = 1.24, .79
 bottom, sill, lintel, roof_seat = .55, 1.25, 1.69, 1.81
 wall = (.74,.69,.53)
 s.group('Wheelhouse', origin)
 for along, outward, span, offset, lights in [
     (X,Z,half_length,half_width,4), (X,mul(Z,-1),half_length,half_width,4),
     (Z,X,half_width,half_length,2), (Z,mul(X,-1),half_width,half_length,2)]:
  pitch = 2*span/lights
  for i in range(lights):
   center = add(origin, add(mul(along,(i+.5)*pitch-span), mul(outward,offset)))
   def rectangle(half, low, high, recess):
    face = sub(center,mul(outward,recess))
    return [add(face,add(mul(along,u),(0,y,0))) for u,y in
            [(-half,low),(half,low),(half,high),(-half,high)]]
   def surround(outer, inner, material, tint):
    for j in range(4):
     k = (j+1)%4
     s.face([outer[j],outer[k],inner[k],inner[j]],material,tint,outward)

   half = pitch/2-.065
   opening = rectangle(half,sill,lintel,0)
   bezel = rectangle(half-.032,sill+.032,lintel-.032,.023)
   pane = rectangle(half-.047,sill+.047,lintel-.047,.035)
   surround(rectangle(pitch/2,bottom,roof_seat,0),opening,'iron',wall)
   surround(opening,bezel,'brass',(.51,.53,.45))
   surround(bezel,pane,'hide',(.22,.29,.29))
   s.face(pane,'glass',(.98,.70,.37) if i in (0,3) else (.21,.57,.69),outward)
 corners = [(-half_length,-half_width),(half_length,-half_width),
            (half_length,half_width),(-half_length,half_width)]
 s.face([add(origin,(x,roof_seat,z)) for x,z in corners],'iron',wall,UP)
 s.face([add(origin,(x,bottom,z)) for x,z in corners],'iron',wall,mul(UP,-1))

 s.group('WheelhouseRoof',origin)
 thickness = .12
 s.box(add(origin,(0,roof_seat+thickness/2,0)),
       (2*half_length+.23,thickness,2*half_width+.22),'iron',TEAL,.034)
 top = roof_seat+thickness
 stack = add(origin,(.56,top-.005,.14))
 s.lathe(stack,UP,[(0,.22),(.028,.22),(.038,.17),(.12,.19),(.46,.15),
                   (.51,.185),(.55,.179),(.55,0)],'iron',(.40,.33,.28),24)
 s.group('Structure')

def signal(s,p,r,color):
    s.lathe(p,UP,[(0,r*1.11),(.55*r,r*1.11),(.57*r,r*.93)],'iron',IRON,10)
    s.lathe(p,UP,[(.53*r,r), (1.5*r,r), (1.85*r,r*.7),(1.94*r,0)],'signal',color,12)


def deck_fittings(s, point, rail):
    # Gunnel rub rails and individual rubber fenders tied to the rail by a lashing.
    for sign in [-1,1]:
        for x in [-2.45,-1.55,-.65,.25,1.15,2.05]:
            z=sign*(1.21-.05*abs(x)/2.5)
            p=point(x,.31,z)
            for dx in [-.058,.058]:
                s.pipe([rail(x+dx,sign,1.04),point(x+dx,.76,z),add(p,(dx,.16,0))],.011,'hide',ROPE,5)
            s.ring(p,X,UP,.184,.057,'iron',(.18,.20,.22),20,7)
        for i in range(4):
            x=1.05+(i-1.5)*.62
            start=point(x-.06,1.68,sign*.784)
            end=point(x+.128,1.36,sign*.773)
            s.pipe([start,end],.009,'iron',(.16,.22,.24),6)
            s.pipe([add(end,(-.153,-.015,0)),add(end,(.061,.112,0))],.014,'iron',(.20,.22,.24),6)
        s.billet(point(-.22,1.78,sign*.803),point(2.32,1.78,sign*.803),.037,.034,'brass',BRONZE)
        s.billet(point(-.30,1.87,sign*.90),point(2.40,1.87,sign*.90),.022,.034,'lamp',(.98,.69,.36))
        signal(s,point(.12,1.924,sign*.78),.075,(1,.14,.034) if sign<0 else (.12,1,.59))
    # Low radar housing and cabin lights, with a clear silhouette over the foredeck.
    s.lathe(point(.76,1.925,0),UP,[(0,.174),(.066,.174),(.078,.079),(.36,.069)],'iron',IVORY,16)
    s.box(point(.76,2.31,0),(.83,.104,.115),'iron',IVORY,.012)


def breakwater(s):
    # A low stepped sea wall interrupts the flat join between waves and the skyline.
    for k in range(-8,9):
        x=k*2.04
        s.billet((x-1.01,-.63,18),(x+1.01,-.63,18),1.14,1.64,'masonry',(.24,.33,.42),Z)
        s.billet((x-1.018,.217,18),(x+1.018,.217,18),1.22,.13,'iron',(.29,.43,.53),Z)
        if k%2==0:
            s.billet((x,.23,17.76),(x,.87,17.76),.080,.080,'iron',IRON)
            s.lathe((x,.85,17.76),UP,[(0,.09),(.128,.079),(.128,0)],'lamp',(1,.62,.25),10)
    for x in [-8.16,8.16]:
        s.lathe((x,.25,18.07),UP,[(0,.48),(.48,.4),(1.34,.26),(1.42,.36),(1.57,.36),(1.57,0)],'masonry',(.68,.61,.56),12)
        signal(s,(x,1.82,18.07),.13,(1,.11,.05))


def workboat(s):
 o=BOAT_ORIGIN
 def point(x,y,z):return add(o,(x,y,z))
 s.group("Workboat",o)
 # Build both sides and the transoms from identical sections, including the sheer of the deck.
 colors=[(.48,.20,.13),(.40,.20,.16),(.33,.47,.49),(.91,.73,.39)]
 def edge(station,sign,j):
  x,w,h=station
  height,scale=[(-.37,.32),(-.14,.71),(.15,.95),(h,1),(h+.067,.97)][j]
  return point(x,height,sign*w*scale)
 def middle(t):return point(t[0],t[2]+.06,0)
 for sign in [-1,1]:
  for a,b in zip(BOAT_STATIONS,BOAT_STATIONS[1:]):
   for k,col in enumerate(colors):
    s.face([edge(a,sign,k),edge(b,sign,k),edge(b,sign,k+1),edge(a,sign,k+1)],'iron',col,(0,0,sign))
   s.face([edge(a,sign,4),edge(b,sign,4),middle(b),middle(a)],'wood',(.64,.57,.42),UP)
   s.pipe([edge(a,sign,2),edge(b,sign,2)],.029,'iron',IRON,7)
 for a,b in zip(BOAT_STATIONS,BOAT_STATIONS[1:]):
  s.face([edge(a,-1,0),edge(b,-1,0),edge(b,1,0),edge(a,1,0)],'iron',colors[0],(0,-1,0))
 for t,normal in [(BOAT_STATIONS[0],(-1,0,0)),(BOAT_STATIONS[-1],X)]:
  for k,col in enumerate(colors):
   s.face([edge(t,-1,k),edge(t,1,k),edge(t,1,k+1),edge(t,-1,k+1)],'iron',col,normal)
  s.face([edge(t,-1,4),middle(t),edge(t,1,4)],'wood',(.64,.57,.42),normal)

 def section(x):
  for a,b in zip(BOAT_STATIONS,BOAT_STATIONS[1:]):
   if a[0]<=x<=b[0]:return blend(a,b,(x-a[0])/(b[0]-a[0]))
  raise ValueError(x)
 def rail(x,sign,y):
  _,w,h=section(x)
  return point(x,h+.045 if y is None else y,sign*w*.87)
 posts=[-3.50+i*.49 for i in range(14)]
 # The rail follows the bends exactly, so each fender line lands on the lower tube.
 spans=sorted(posts+[x for x,_,_ in BOAT_STATIONS if posts[0]<x<posts[-1]])
 for sign in [-1,1]:
  for x in posts:s.pipe([rail(x,sign,None),rail(x,sign,1.26)],.022,'iron',IVORY,7)
  for h in [1.04,1.26]:s.pipe([rail(x,sign,h) for x in spans],.025,'iron',IVORY,7)
 wheelhouse(s,point(1.05,0,0))
 s.group('Workboat',o)
 deck_fittings(s,point,rail)
 # A low hatch follows the foredeck sheer.
 s.box(point(-1.52,.67,0),(1.51,.16,1.12),'iron',(.31,.42,.42),.033)
 s.box(point(-1.52,.77,0),(1.59,.071,1.20),'iron',(.46,.53,.48),.016)
 for side in (-1,1):
  for i in (-1,0,1):
   s.box(point(-1.52+.61*i,.734,.61*side),(.081,.098,.033),'iron',IRON,.007)
 w=point(.81,1.00,-.827);s.ring(w,X,UP,.21,.049,'weave',RED,38,9)
 for a in [0,PI*.5,PI,PI*1.5]:
  s.pipe([add(w,xy(.21,a+q*.05)) for q in range(-3,4)],.051,'weave',IVORY,8)
 s.group('Structure')

def dock(folder):
 s=Scene('QuayMachinery');cargo_wharves(s);workboat(s);quay_crane(s);quay_edges(s);breakwater(s)
 # Drum winches: machined flanges, shaft journals, cable windings and pawl gears on cast beds.
 for sign in [-1,1]:
  q=(sign*3.38,.16,1.99);u=X
  s.box(add(q,(0,-.095,0)),(1.24,.12,.61),'iron',(.37,.40,.37),.028)
  for k in [-1,1]:
   p=add(q,(k*.42,0,0));s.box(add(p,(0,.12,0)),(.14,.40,.45),'iron',TEAL,.055)
  center=add(q,(0,.32,0));s.lathe(center,u,[(-.55,.084),(-.50,.095),(-.42,.09),(-.33,.26),(-.28,.27),(-.26,.17),(.26,.17),(.28,.27),(.33,.27),(.38,.095),(.55,.084)],'iron',(.62,.60,.49),32)
  s.pipe([add(center,(-.25+.5*i/128,.195*math.sin(i*TAU/12),.195*math.cos(i*TAU/12))) for i in range(129)],.018,'iron',(.55,.50,.42),6)
  gear(s,add(center,(.48,0,0)),UP,Z,X,.19,16,.042,'brass',BRONZE)
  for k in range(3):
   p=add(q,(sign*.58,.005,-.43));s.ring(add(p,(0,k*.026,0)),X,Z,.21-.02*k,.020,'hide',ROPE,35,6)
 # Welded net-mending shed with corrugated, overlapping roof and outward-open louvres.
 c=(-4.76,0,3.55)
 for sign in [-1,1]:
  s.billet(add(c,(sign*.98,1.84,-.88)),add(c,(sign*.98,2.02,.89)),.078,.094,'iron',IRON)
  for z in [-.64,.64]:
   p=add(c,(sign*.98,0,z));s.beam(p,add(p,(0,1.93+z*.1,0)),.10,.13,'wood',DARKWOOD,.014)
 for k in range(30):
  x=-1.09+k*.075
  p=add(c,(x,1.85+.025*(k%2),-.88));q=add(c,(x,2.03+.025*(k%2),.89))
  p2=add(c,(x+.075,1.85+.025*((k+1)%2),-.88));q2=add(c,(x+.075,2.03+.025*((k+1)%2),.89))
  s.face([p,q,q2,p2],'iron',(.47,.51,.51),UP)
 for k in range(8):
  row=add(c,(0,.32+k*.17,.65));s.beam(add(row,(-1.02,0,0)),add(row,(1.02,0,0)),.062,.13,'wood',TEAL,.01,Z)
 for sign in [-1,1]:
  s.beam((sign*3.85,.03,1.87),(sign*5.72,.03,1.87),.36,.059,'iron',IRON,.018,Z)
  for j in range(19):
   xx=sign*(3.86+j*.098);s.beam((xx,.07,1.70),(xx,.07,2.05),.018,.02,'iron',(.46,.49,.49),.004,X)
 s.save(folder)

def belfry(folder):
 s=Scene('BelfryVault')
 nave(s)
 apse(s)
 choir_bays(s)
 bell_frame(s)
 seats(s)
 s.save(folder)

def peak(folder):
 s=Scene('SummitSanctum');build_summit(s);mountain_grove(s)
 # Retaining drum below the exact playable rim: coursed broken stone and radial bronze cramps.
 for row in range(3):
  for i in range(32):
   a=(i+.47*(row%2))*TAU/32;b=a+TAU/32
   mid=(a+b)/2; lo=-.27-row*.205;hi=lo+.205
   r=2.10-row*.10
   s.sector((0,0,0),X,(0,0,.805),UP,r-.22,r+.058*(noise(i+row)-.3),a+.005,b-.005,lo,hi,'basalt',dye((.58,.62,.66),.72+.31*noise(i+row*31)),3,.016)
 # The rope crossing sags between two anchor stones; hand splices, vertical hangers and cut planks are separate geometry.
 start=(-1.24,-.02,1.19);end=(-3.94,-.043,4.68);length=distance(start,end)
 direction=unit((end[0]-start[0],0,end[2]-start[2]));across=unit(cross(UP,direction))
 def bridge(t):return add(blend(start,end,t),(0,-.19*math.sin(PI*t),0))
 for i in range(24):
  t=(i+.5)/24;p=bridge(t);w=.39+.045*noise(i);dz=.018*(noise(i+61)-.5)
  s.beam(add(p,mul(across,-w)),add(p,mul(across,w+dz)),length/24*.83,.078,'wood',dye((.80,.65,.47),.74+.30*noise(2*i)),.014,direction)
  for sign in [-1,1]:
   bolt=add(p,add(mul(across,sign*(w-.062)),(0,.052,0)));s.lathe(bolt,UP,[(0,.012),(.012,.011),(.014,.001)],'iron',IRON,7)
 for sign in [-1,1]:
  def cable(t,y):
   return add(bridge(t),add(mul(across,sign*(.43+.038*math.sin(t*PI))),(0,y-.095*math.sin(PI*t),0)))
  for h in [-.041,.41,.72]:
   s.pipe([cable(i/34,h) for i in range(35)],.027 if h==.72 else .017,'hide',ROPE,8)
  for k in range(9):
   t=k/8;s.pipe([cable(t,0),cable(t,.72)],.018,'hide',ROPE,7)
   if k%4==0:
    s.pipe([cable(t,-.085),cable(t,.86)],.052,'wood',DARKWOOD,10)
    for h in (.40,.43,.69,.72,.75):
     s.ring(cable(t,h),X,Z,.055,.012,'hide',ROPE,10,4)
 # An open mountain way station on the far bridge abutment. Curved tiled roofs and bracket arms have thickness.
 o=(-4.40,-.050,5.66)
 pavilion_details(s,o)
 for dx in [-.77,.77]:
  for dz in [-.68,.68]:
   p=add(o,(dx,0,dz))
   s.lathe(p,UP,[(0,.17),(.12,.18),(.18,.12),(.24,.096),(1.66,.084),(1.73,.13)],'wood',CEDAR,16)
   for sign in [-1,1]:s.beam(add(p,(0,1.35,0)),add(p,(sign*.32,1.69,0)),.069,.092,'wood',RED,.013)
 s.box(add(o,(0,.01,0)),(2.21,.19,1.99),'masonry',INK,.05)
 for d in [-1,1]:
  s.beam(add(o,(-1.03,1.74,d*.72)),add(o,(1.03,1.74,d*.72)),.16,.14,'wood',CEDAR,.019)
 for i in range(4):
  def roofp(x,t):
   r=1.48*(1-.77*t);h=1.78+.73*t+.21*t*t+.25*abs(x)**3*(1-t)
   return add(o,[(x*r,h,r),(r,h,-x*r),(-x*r,h,-r),(-r,h,x*r)][i])
  for j in range(20):
   a=-1+j/10;b=-1+(j+1)/10
   for k in range(4):
    t=k/4;u=(k+1)/4;pts=[roofp(a,t),roofp(b,t),roofp(b,u),roofp(a,u)]
    s.face(pts,'basalt',(.38,.54,.61),UP);s.face([add(p,(0,-.073,0)) for p in pts],'wood',DARKWOOD,(0,-1,0))
   s.pipe([add(roofp(a,k/6),(0,.022,0)) for k in range(7)],.026,'basalt',(.58,.69,.70),7)
   s.pipe([roofp(a,0),roofp(b,0)],.023,'brass',BRONZE,6)
 s.lathe(add(o,(0,2.63,0)),UP,[(0,.27),(.12,.22),(.19,.12),(.24,.17),(.35,.10),(.49,.021),(.50,0)],'brass',BRONZE,24)
 # A lasting navigation mark, with deeply incised compass points on the instrument abutment.
 for i in range(8):
  q=i*TAU/8;p=(2.94,.193,4.17);d=polar(1,q); side=cross(UP,d)
  s.face([add(p,mul(d,.47)),add(p,add(mul(d,.62),mul(side,.037))),add(p,mul(d,.85)),add(p,add(mul(d,.62),mul(side,-.037)))],'brass',BRONZE,UP)
 s.save(folder)

if __name__=='__main__':
 target=Path(__file__).resolve().parents[2]/'unity/Assets/Resources/DollFight/StageCraft/Sets'
 for model in [quake,swing,dock,belfry,peak]:model(target)

