"""Regression checks against the exported triangles, in Unity stage coordinates.

Run python tools/stage_art/test_stage_bearings.py after regenerating the sets.
"""
import json
import math
import struct
import unittest
from pathlib import Path
import numpy as np

SETS=Path(__file__).resolve().parents[2]/'unity/Assets/Resources/DollFight/StageCraft/Sets'

class Part:
    def __init__(self,origin,triangles):
        self.origin=origin
        self.faces=triangles
    def levels(self,x,z):
        return self.crossings(1,x,z)
    def crossings(self,axis,first,second):
        # Intersect a line parallel to axis with the two-sided mesh.
        i,j=[k for k in range(3) if k!=axis]
        a,b,c=np.moveaxis(self.faces,1,0)
        ux,uz=(b-a)[:,i],(b-a)[:,j];vx,vz=(c-a)[:,i],(c-a)[:,j]
        det=ux*vz-uz*vx
        nonvertical=np.abs(det)>1e-8
        divisor=np.where(nonvertical,det,1.)
        xx,zz=first-a[:,i],second-a[:,j]
        u=(xx*vz-zz*vx)/divisor;v=(ux*zz-uz*xx)/divisor
        inside=nonvertical&(u>=-1e-6)&(v>=-1e-6)&(u+v<=1.000001)
        return (a[:,axis]+u*(b-a)[:,axis]+v*(c-a)[:,axis])[inside]

def model(name,folder=SETS,material=None):
    buf=(folder/(name+'.glb')).read_bytes();size=struct.unpack_from('<I',buf,12)[0]
    doc=json.loads(buf[20:20+size]);data=memoryview(buf)[28+size:]
    def read(i):
        a=doc['accessors'][i];view=doc['bufferViews'][a['bufferView']]
        v=np.frombuffer(data,{5126:'<f4',5123:'<u2',5125:'<u4'}[a['componentType']],count=a['count']*(3 if a['type']=='VEC3' else 1),offset=view['byteOffset']+a.get('byteOffset',0))
        return v.reshape(-1,3) if a['type']=='VEC3' else v
    out={}
    for node in doc['nodes']:
        origin=np.array(node.get('translation',[0,0,0]))*[1,1,-1]
        pieces=[]
        for primitive in doc['meshes'][node['mesh']]['primitives']:
            if material is not None and doc['materials'][primitive['material']]['name']!=material:
                continue
            p=read(primitive['attributes']['POSITION'])*[1,1,-1]+origin
            pieces.append(p[read(primitive['indices']).reshape(-1,3)])
        if pieces:out[node['name']]=Part(origin,np.concatenate(pieces))
    return out

class Bearings(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.orrery=model('StoneOrrery')
        cls.quay=model('QuayMachinery');cls.belfry=model('BelfryVault');cls.summit=model('SummitSanctum');cls.dohyo=model('QuakeDohyo')

    def test_all_36_container_corners_have_a_seat(self):
        for stack,count in [('West',2),('WestRear',2),('East',2),('EastRear',3)]:
            lower=self.quay[('West' if stack.startswith('West') else 'East')+'Apron']
            for i in range(count):
                box=self.quay['Cargo'+stack+str(i)]
                x,y,z=box.origin
                for a in (-1,1):
                    for b in (-1,1):
                        px=x+a*1.454;pz=z+b*.559
                        values=box.levels(px,pz);support=lower.levels(px,pz)
                        self.assertTrue(values.size and support.size,(stack,i,a,b))
                        self.assertAlmostEqual(min(values),max(support),places=4,msg=(stack,i,a,b))
                lower=box

    def test_lantern_pivots_hang_from_wire_outside_fight_volume(self):
        lamps=[obj for key,obj in self.dohyo.items() if key.startswith('FestivalLight')]
        self.assertEqual(len(lamps),24)
        for light in lamps:
            x,y,z=light.origin
            line=self.dohyo['Structure'].levels(x,z)
            self.assertLess(min(abs(line-y)),.018)
            self.assertGreater(np.abs(light.faces[:,:,2]).min(),3.5)
            self.assertGreater(light.faces[:,:,1].min(),2.4)
            self.assertAlmostEqual(light.faces[:,:,1].max(),y,places=4)

    def test_clock_axles_mesh_and_arcade_leaves_both_dials_visible(self):
        for side in ('-1','1'):
            wheel=self.orrery['ClockWheel'+side]
            pinion=self.orrery['ClockPinion'+side]
            np.testing.assert_allclose(wheel.origin[1:],pinion.origin[1:],atol=1e-4)
            distance=pinion.origin[0]-wheel.origin[0]
            def outline(gear,count):
                # Keep the four corners of each tooth, dropping spokes, trim and rear duplicates.
                points=np.unique(gear.faces.reshape(-1,3)[:,:2]-gear.origin[:2],axis=0)
                points=points[np.linalg.norm(points,axis=1)>.84*distance*count/54]
                self.assertEqual(len(points),4*count)
                return points[np.argsort(np.arctan2(points[:,1],points[:,0]))]
            a,b=outline(wheel,36),outline(pinion,18)
            self.assertGreater(np.linalg.norm(a,axis=1).max()+np.linalg.norm(b,axis=1).max(),distance)
            def rotate(points,angle):
                c,s=math.cos(angle),math.sin(angle)
                return points@np.array([[c,s],[-s,c]])
            # One pitch covers the whole symmetric motion. Compare edges of the two
            # exported tooth profiles at the runtime speed ratio.
            def straddles(p,q,u,v):
                dx,dy=(q-p)[...,0],(q-p)[...,1]
                def side(r):return dx*(r-p)[...,1]-dy*(r-p)[...,0]
                return side(u)*side(v)<=0
            for t in np.linspace(0,2*math.pi/36,41):
                left=rotate(a,t)
                right=rotate(b,-2*t)+[distance,0]
                p,q=left[:,None],np.roll(left,-1,axis=0)[:,None]
                u,v=right[None,:],np.roll(right,-1,axis=0)[None,:]
                touching=straddles(p,q,u,v)&straddles(u,v,p,q)
                self.assertFalse(touching.any(),(side,t))
        for x in (-1.,0,1.):
            for y in (1.5,2.2,3.):
                hits=self.orrery['Structure'].crossings(2,x,y)
                self.assertGreater(min(np.abs(hits)),5.5)

    def test_boat_has_both_ends_and_wheelhouse_reaches_deck(self):
        hull=self.quay['Workboat']
        x,y,z=hull.origin
        for h in (-.10,.25,.52):
            ends=hull.crossings(0,y+h,z+.007)-x
            np.testing.assert_allclose([min(ends),max(ends)],[-4.43,3.82],atol=1e-4)
        cabin=self.quay['Wheelhouse']
        for dx in (-1.18,1.18):
            for dz in (-.69,.69):
                u=cabin.origin[0]+dx
                base=min(cabin.levels(u,z+dz))
                deck=hull.levels(u,z+dz)
                self.assertTrue(np.any((deck>=base)&(deck<base+.19)))

    def test_foredeck_is_clear_above_the_guardrail(self):
        boat=self.quay['Workboat']
        vertices=boat.faces.reshape(-1,3)-boat.origin
        forward=vertices[vertices[:,0]<-.5]
        # Includes fittings, stays and any mast authored with the boat.
        self.assertGreater(len(forward),100)
        self.assertLess(forward[:,1].max(),1.30)

    def test_wheelhouse_roof_and_recessed_glazing(self):
        cabin=self.quay['Wheelhouse'];roof=self.quay['WheelhouseRoof']
        x,y,z=cabin.origin
        for dx in (-1.18,0,1.18):
            for dz in (-.75,.75):
                self.assertAlmostEqual(max(cabin.levels(x+dx,z+dz)),
                                       min(roof.levels(x+dx,z+dz)),places=5)
        # Trace through both opposed walls at each light. The pane sits behind
        # the wall above and below it, with a sloped metal rebate on either side.
        for axis,span,depth,count in [(2,1.24,.79,4),(0,.79,1.24,2)]:
            pitch=2*span/count
            for bay in range(count):
                center=cabin.origin[2-axis]-span+(bay+.5)*pitch
                for height,u,recess in [(1.16,center,0),(1.75,center,0),(1.45,center,.035),
                                        (1.45,center+pitch/2-.081,.0115)]:
                    coords=(u,y+height) if axis==2 else (y+height,u)
                    hits=cabin.crossings(axis,*coords)-cabin.origin[axis]
                    np.testing.assert_allclose([min(hits),max(hits)],[-depth+recess,depth-recess],atol=1e-4)

    def test_quay_crane_feet_heel_pin_and_hoist(self):
        tower=self.quay['CraneTower'];apron=self.quay['WestApron']
        for dx in (-.44,.44):
            for dz in (-.56,.56):
                x=tower.origin[0]+dx;z=tower.origin[2]+dz
                self.assertAlmostEqual(min(tower.levels(x,z)),max(apron.levels(x,z)),places=5)
        jib=self.quay['CraneJib'];tackle=self.quay['CraneTackle']
        x,y,z=jib.origin
        axle=tower.crossings(2,x,y)
        heel=jib.crossings(2,x,y)
        self.assertLess(min(axle),min(heel));self.assertGreater(max(axle),max(heel))
        # At the two outgoing tangents the head sheave encloses the rope falls.
        x,y,z=tackle.origin
        for dx in (-.114,.114):
            wheel=jib.crossings(2,x+dx,y-.005)
            rope=tackle.crossings(2,x+dx,y-.005)
            self.assertLess(min(wheel),min(rope));self.assertGreater(max(wheel),max(rope))

    def test_nave_ridge_and_rose_window_sightlines(self):
        vault=self.belfry['Structure']
        # Sample the actual underside on either side of every rib and at the crowns.
        for z in (4.3,6.35,8.4,10.45,12.5,14.55,16.6,18.65,20.7,22.75):
            hits=vault.levels(.035,z)
            overhead=hits[hits>3]
            self.assertTrue(overhead.size)
            self.assertGreater(min(overhead),11.3,z)
        for x in (-1,0,1):
            for y in (4.6,6.57,8.37):
                hits=vault.crossings(2,x,y)
                self.assertTrue(hits.size)
                self.assertGreater(min(hits),24,(x,y))

    def test_statue_caps_and_trestle_feet(self):
        for side in ['West','East']:
            for row in ['Rear','Front']:
                cap=self.belfry['Seat_'+side+row];x,y,z=cap.origin
                for dx in (-.22,.22):
                    for dz in (-.21,.21):
                        levels=cap.levels(x+dx,z+dz)
                        self.assertAlmostEqual(max(levels),y,places=4)
                        self.assertLessEqual(min(levels),0)
        # Test the source scan's actual lowest vertices, including the asymmetric tips of its carved base.
        statue=model('gothic_statue',SETS.parent/'Props')['gothic_statue'].faces.reshape(-1,3)
        center=(statue.min(axis=0)+statue.max(axis=0))*.5
        foot=np.unique(statue[statue[:,1]<statue[:,1].min()+.025],axis=0)-center
        for label,sign in [('West',-1),('East',1)]:
            row,size,degrees='Front',1.98,24
            cap=self.belfry['Seat_'+label+row];x,h,z=cap.origin
            scale=size/np.ptp(statue[:,1]);yaw=math.radians(180-sign*degrees)
            for u,_,v in foot*scale:
                xx=x+u*math.cos(yaw)+v*math.sin(yaw);zz=z-u*math.sin(yaw)+v*math.cos(yaw)
                support=cap.levels(xx,zz)
                self.assertTrue(support.size,(row,xx,zz))
                self.assertAlmostEqual(max(support),h,places=4)
        for label in ('West','East'):
            cap=self.belfry['Seat_'+label+'Rear']
            x,h,z=cap.origin
            for angle in np.linspace(0,2*math.pi,24):
                self.assertAlmostEqual(max(cap.levels(x+.44*math.cos(angle),z+.44*math.sin(angle))),h,places=4)
        frame=self.belfry['BellTrestle']
        axis=self.belfry['BellCasting'].origin
        for sx in (-1,1):
            for sz in (-1,1):
                self.assertLessEqual(min(frame.levels(axis[0]+sx*.78,axis[2]+sz*.52)),0)
        for sx in (-1,1):
            px=axis[0]+sx*.78
            support=frame.levels(px,axis[2]);shaft=self.belfry['BellCasting'].levels(px,axis[2])
            self.assertLess(min(support),min(shaft))
            self.assertGreater(max(support),max(shaft))

    def test_every_pine_spray_remains_within_reach_of_a_trunk(self):
        from arena_dressing import PINES
        from mountain_foundations import height
        crown=model('SummitSanctum',material='needles')['Structure']
        points=crown.faces.reshape(-1,3)
        covered=np.zeros(len(points),dtype=bool)
        for x,z,h in PINES:
            dy=points[:,1]-height(x,z)+.19
            radius=np.hypot(points[:,0]-x,points[:,2]-z)
            near=(radius<h*.98+.22)&(dy>.05)&(dy<h+.67)
            self.assertTrue(np.any(near & (dy>.84*h)),(x,z))
            covered|=near
        self.assertTrue(covered.all(),points[~covered][:3])

    def test_instrument_bridge_and_poles_are_on_real_rock(self):
        rock=self.summit['ContinuousRidge']
        for name,rx,rz,sides in [('ObservatoryTerrace',1.73,1.59,12),('PavilionTerrace',1.66,1.51,10),('BridgeEastLanding',.59,.53,8),('BridgeWestLanding',.65,.54,8)]:
            part=self.summit[name];x,y,z=part.origin
            for i in range(sides):
                a=(i+.5)*2*math.pi/sides
                # The bottom vertices of each skirt lie below the triangle surface at both ends.
                px=x+1.06*rx*math.cos(a);pz=z+1.06*rz*math.sin(a)
                vertices=part.faces.reshape(-1,3)
                matches=vertices[np.hypot(vertices[:,0]-px,vertices[:,2]-pz)<.001,1]
                self.assertTrue(matches.size,name)
                self.assertLess(min(matches),max(rock.levels(px,pz))-.10,name)
        for name in ['PennantFootWest','PennantFootEast']:
            part=self.summit[name];x,y,z=part.origin
            self.assertLess(part.faces[:,:,1].min(),max(rock.levels(x,z)))
        base=self.summit['ArmillaryPlinth'];deck=self.summit['ObservatoryTerrace']
        x,_,z=base.origin
        for dx,dz in [(.41,.15),(-.35,.21)]:
            self.assertLess(min(base.levels(x+dx,z+dz)),max(deck.levels(x+dx,z+dz)))
        rotor=self.summit['ArmillaryRotor']
        x,y,z=rotor.origin
        for sx in (-1,1):
            axle=rotor.levels(x+sx*.94,z);bearing=base.levels(x+sx*.94,z)
            self.assertLess(min(bearing),min(axle));self.assertGreater(max(bearing),max(axle))

    def test_water_has_a_real_wave_mesh_at_each_stage_waterline(self):
        for scene,y in [(self.dohyo,-1.01),(self.quay,-.70)]:
            water=scene['WaterSurface'].faces
            self.assertGreater(len(water),4000)
            self.assertLess(np.max(np.abs(water[:,:,1]-y)),.00001)

if __name__=='__main__':unittest.main()

