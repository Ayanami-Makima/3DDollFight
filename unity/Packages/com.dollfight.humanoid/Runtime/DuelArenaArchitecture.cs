using UnityEngine;
using Finish = DollFight.ArenaMesh.Finish;

namespace DollFight
{
    sealed partial class DuelArenaScenery
    {
        static Vector3 ArcPoint(float radius,float angle,float y) => P(radius*Mathf.Cos(angle),y,radius*Mathf.Sin(angle));
        const int CableSegments = 12;
        static Vector3 CablePoint(Vector3 a,Vector3 b,float sag,float u) =>
            Vector3.Lerp(a,b,u)+Vector3.down*(4*u*(1-u)*sag);

        static void Cable(ArenaMesh g,Vector3 a,Vector3 b,float sag,float wire,Color color)
        {
            Vector3 prev=a;
            for(int i=1;i<=CableSegments;i++)
            {
                Vector3 next=CablePoint(a,b,sag,i/(float)CableSegments);
                g.Tube(prev,next,wire,wire,color,Finish.Iron,6);prev=next;
            }
        }
        static void Pennants(ArenaMesh g,Vector3 a,Vector3 b,float sag,int count,bool longFlags)
        {
            Cable(g,a,b,sag,.011f,Iron);
            Color[] dyes={C(132,66,48),C(174,144,87),C(75,98,116),C(165,157,128),C(76,109,98)};
            for(int i=0;i<count;i++)
            {
                float length=(longFlags?.371f:.24f)*(.82f+.46f*Hash(130+i));
                const int folds=7, rows=5;
                Vector3 Cloth(int k,float drop)
                {
                    float u=k/(float)folds;
                    // Pin every stitch to the actual piecewise straight wire, including the steep ends.
                    float at=(i+.5f+.68f*(u-.5f))/count*CableSegments;
                    int segment=Mathf.FloorToInt(at);
                    Vector3 start=CablePoint(a,b,sag,segment/(float)CableSegments);
                    Vector3 end=CablePoint(a,b,sag,(segment+1)/(float)CableSegments);
                    float pleat=Mathf.Sin(2.7f*Mathf.PI*u+.85f*i+.6f*drop);
                    return Vector3.Lerp(start,end,at-segment)+
                        P(.12f,-.96f-.04f*Mathf.Sin(4*u+i),.2f+.095f*pleat)*(drop*length);
                }
                for(int fold=0;fold<folds;fold++)
                for(int v=0;v<rows;v++)
                {
                    float upper=v/(float)rows,lower=(v+1)/(float)rows;
                    float wind=longFlags?1:.44f;
                    g.Quad(Cloth(fold,upper),Cloth(fold+1,upper),Cloth(fold+1,lower),Cloth(fold,lower),
                        dyes[i%dyes.Length],Finish.Cloth,upper*wind,upper*wind,lower*wind,lower*wind);
                }
            }
        }

        static void Port(ArenaMesh g)
        {
            Color dark=C(41,52,61);
            g.Box(P(0,-.27f,-.15f),P(13,.50f,7.40f),dark,Finish.Iron);
            for(int x=-4;x<=4;x++) for(int z=-3;z<=2;z++)
            {
                float xx=x*1.5f+(z%2)*.13f, zz=z*1.19f+.35f;
                g.Box(P(xx,-.04f,zz),P(1.494f,.08f,1.182f),Patina(C(88,94,103),x*23+z+112,.10f),Finish.Deck);
                for(int corner=0;corner<4;corner++)
                {
                    Vector3 bolt=P(xx+((corner&1)==0?-.69f:.69f),.002f,zz+(corner<2?-.52f:.52f));
                    g.Tube(bolt,bolt+Vector3.up*.004f,.022f,.019f,C(66,69,70),Finish.Iron,6);
                }
            }
            // Quayside paint wears into the deck material and shares its puddles and seams.
            // Recessed drain across the quay; zinc teeth and cast-iron bollards break the silhouette.
            g.Box(P(0,.004f,1.73f),P(11.8f,.009f,.19f),dark,Finish.Iron);
            for(int i=-44;i<=44;i++) g.Bar(P(i*.131f,.013f,1.65f),P(i*.131f+.021f,.013f,1.81f),.027f,.025f,Steel,Finish.Iron);
            for(int i=-3;i<=3;i++)
            {
                float x=i*2.06f;
                var p=P(x,0,2.80f);
                g.Lathe(p,new[]{new Vector2(.155f,.005f),new Vector2(.16f,.08f),new Vector2(.092f,.10f),new Vector2(.085f,.26f),new Vector2(.145f,.28f),new Vector2(.148f,.34f),new Vector2(0,.35f)},Iron,Finish.Iron);
                if(i<3)Cable(g,p+P(0,.28f,0),p+P(2.06f,.28f,0),.16f,.022f,Brass);
            }
            for(int bank=0;bank<2;bank++)
            {
                int side=bank==0?-1:1;
                Vector3 basePost=P(side*3.92f,0,3.05f),top=basePost+Vector3.up*2.52f;
                g.Tube(basePost,top,.061f,.036f,Steel,Finish.Iron);
                Vector3 hood=top+P(-side*.36f,-.02f,0);
                g.Tube(top,hood,.038f,.038f,Steel,Finish.Iron);
                g.Box(hood-Vector3.up*.07f,P(.43f,.14f,.25f),Iron,Finish.Iron);
                g.Box(hood-Vector3.up*.15f,P(.37f,.025f,.19f),C(255,207,128),Finish.Lamp);
            }
            // Small signal flags on the workboat's mast spreader.
            Pennants(g,P(-2.61f,2.23f,8.04f),P(-1.03f,2.23f,8.04f),.035f,6,false);
        }

        static void Candles(ArenaMesh g,Vector3 p,int stems)
        {
            Color patinated=C(102,82,64);
            g.Lathe(p,new[]{new Vector2(.195f,0),new Vector2(.217f,.024f),new Vector2(.214f,.064f),
                new Vector2(.157f,.082f),new Vector2(.151f,.110f),new Vector2(.104f,.137f),
                new Vector2(.058f,.236f),new Vector2(.068f,.27f),new Vector2(.043f,.31f),
                new Vector2(.034f,.68f),new Vector2(.079f,.743f),new Vector2(.058f,.806f),
                new Vector2(.057f,.87f),new Vector2(.015f,.975f),new Vector2(.001f,1.024f)},patinated,Finish.Brass,16);
            foreach(float y in new[]{.28f,.69f,.80f})
                g.Ring(p+Vector3.up*y,Vector3.right,Vector3.forward,.062f,.009f,Brass,Finish.Brass,14);
            for(int i=0;i<stems;i++)
            {
                float angle=2*Mathf.PI*i/stems;Vector3 off=ArcPoint(.255f,angle,0);
                Vector3 wick=p+off+Vector3.up*(1.03f+.11f*Hash(i+33));
                Vector3 elbow=p+off*.77f+Vector3.up*.797f;
                g.Tube(p+Vector3.up*.71f,elbow,.019f,.016f,patinated,Finish.Brass,7);
                g.Tube(elbow,wick-Vector3.up*.093f,.016f,.013f,patinated,Finish.Brass,7);
                g.Tube(wick-Vector3.up*.121f,wick-Vector3.up*.09f,.025f,.071f,patinated,Finish.Brass,10);
                g.Tube(wick-Vector3.up*.11f,wick+Vector3.up*.05f,.038f,.036f,C(223,190,141),Finish.Stone,8);
                g.Ring(wick-Vector3.up*.088f,Vector3.right,Vector3.forward,.056f,.012f,Brass,Finish.Brass,10);
                g.Tube(wick+P(.031f,.046f,0),wick+P(.047f,-.048f,0),.014f,.009f,C(248,206,148),Finish.Stone,6);
                g.Tube(wick+Vector3.up*.045f,wick+Vector3.up*.066f,.008f,.006f,Iron,Finish.Iron,6);
                g.Lathe(wick,new[]{new Vector2(.007f,.059f),new Vector2(.016f,.079f),new Vector2(.012f,.103f),
                    new Vector2(.001f,.144f+.021f*Hash(78+i))},C(255,181,60),Finish.Lamp,8);
            }
        }

        static void Belfry(ArenaMesh g,bool scan)
        {
            // A continuous foundation intersects the 28 m horizon shell in every direction.
            // The centre of the scan has its own paving. Keep mortar underneath it.
            const float radiusFloor=29.35f;
            for(int i=0;i<96;i++)
            {
                float a=i*Mathf.PI/48,b=(i+1)*Mathf.PI/48;
                g.Triangle(P(0,-.038f,0),ArcPoint(radiusFloor,b,-.038f),ArcPoint(radiusFloor,a,-.038f),C(69,62,64),Finish.Stone);
            }
            for(int z=-7;z<=29;z++)for(int x=-12;x<=12;x++)
            {
                float xx=x*1.43f+((z&1)==1?.715f:0),zz=z*1.03f;
                if(scan && Mathf.Abs(xx)<2.3f && Mathf.Abs(zz)<2.45f)continue;
                g.Box(P(xx,-.040f,zz),P(1.422f,.08f,1.022f),Patina(C(128,110,106),x*43+z+352,.13f),Finish.Marble);
            }
            foreach(float x in new[]{-3.77f,3.77f})
                g.Box(P(x,.002f,15.2f),P(.048f,.004f,27.98f),C(147,124,90),Finish.Brass);
            // The limestone floor carries a pair of flush bronze fillets in its material.
            // The full-height nave, gallery, glass and organ share one authored grid.
            foreach(int sign in new[]{-1,1})
            {
                Candles(g,P(sign*3.37f,0,1.47f),5);
                Candles(g,P(sign*2.81f,.725f,21.54f),7);
            }
        }

        void Summit(ArenaMesh g,bool scan)
        {
            if(!scan)
            {
                // A carved round rim. The edge in X coincides with the ring-out rule.
                const int sides=40;float radius=LiveArena.HalfWidth;
                for(int i=0;i<sides;i++)
                {
                    float a=i*Mathf.PI*2/sides,b=(i+1)*Mathf.PI*2/sides;
                    Vector3 pos(float angle,float factor,float y)=>P(radius*Mathf.Cos(angle)*factor,y,1.77f*Mathf.Sin(angle)*factor);
                    Color top=Patina(C(91,97,102),61+i/5,.043f);
                    g.Triangle(pos(a,0,-.001f),pos(b,.72f,-.001f),pos(a,.72f,-.001f),top,Finish.Slate);
                    g.Quad(pos(a,.72f,-.001f),pos(b,.72f,-.001f),pos(b,.994f,-.001f),pos(a,.994f,-.001f),top,Finish.Slate);
                    g.Quad(pos(a,1,-.024f),pos(a,.994f,0),pos(b,.994f,0),pos(b,1,-.024f),Brass,Finish.Brass);
                    g.Quad(pos(a,.97f,-.31f),pos(a,1,-.024f),pos(b,1,-.024f),pos(b,.97f,-.31f),Patina(Basalt,i),Finish.Stone);
                    g.Quad(pos(a,.78f,-.78f-.28f*Hash(i)),pos(a,.97f,-.31f),pos(b,.97f,-.31f),pos(b,.78f,-.78f-.28f*Hash((i+1)%sides)),C(74,77,81),Finish.Slate);
                }
                foreach(float radiusDial in new[]{.42f,1.09f,1.53f})
                    g.Ring(P(0,.001f,0),Vector3.right,Vector3.forward,radiusDial,.007f,Brass*.83f,Finish.Brass,72);
                for(int i=0;i<32;i++)
                {
                    float a=i*Mathf.PI/16;
                    if(i%4==0)
                    {
                        Vector3 side=P(-Mathf.Sin(a),0,Mathf.Cos(a))*.052f;
                        Vector3 p=ArcPoint(.97f,a,.003f);
                        g.Triangle(ArcPoint(.66f,a,.003f),p+side,ArcPoint(1.06f,a,.003f),Brass,Finish.Brass);
                        g.Triangle(ArcPoint(.66f,a,.003f),p-side,ArcPoint(1.06f,a,.003f),C(92,56,35),Finish.Brass);
                    }
                    g.Bar(ArcPoint(1.20f,a,.002f),ArcPoint(i%4==0?1.47f:1.31f,a,.002f),i%4==0?.022f:.013f,.005f,Brass*.85f,Finish.Brass);
                }
            }
            for(int i=0;i<2;i++)
            {
                Vector3 p=i==0?P(-5.39f,-.049f,6.03f):P(4.02f,.195f,5.04f);
                float h=i==0?3.59f:3.48f;
                g.Lathe(p,new[]{new Vector2(.21f,0),new Vector2(.22f,.14f),new Vector2(.13f,.20f),new Vector2(.09f,h-.22f),
                    new Vector2(.15f,h-.17f),new Vector2(.10f,h-.08f),new Vector2(.023f,h+.13f)},C(110,103,79),Finish.Brass,12);
            }
            Pennants(g,P(-5.39f,3.39f,6.03f),P(4.02f,3.53f,5.04f),.40f,23,true);
        }
    }
}
