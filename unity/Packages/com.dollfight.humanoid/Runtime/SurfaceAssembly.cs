using System;
using System.Collections.Generic;
using UnityEngine;
using static DollFight.FoyerArt;

namespace DollFight
{
    // Two simultaneous physical sections of the same geometry. The leading plane
    // exposes unpainted relief, the trailing plane restores the authored surfaces.
    // A separate layer lets the particles travel in front of both sections.
    internal sealed class SurfaceAssembly : IDisposable
    {
        internal const int FlightLayer = 28;
        const int MaxSamples = 56000;
        readonly Shader clay = Resources.Load<Shader>("DollFight/Shaders/StageClay");
        readonly AnimeParticleLayer sparks;
        readonly Fragments flakes;
        struct Sample
        {
            public Vector3 p,n;
            public float distance,seed,angle;
            public int tile;
        }
        readonly List<Sample> surface = new List<Sample>(MaxSamples);
        readonly List<Vector3> vertices = new List<Vector3>(48000);
        readonly List<int> triangles = new List<int>(100000);
        readonly Mesh baked = new Mesh { name = "Entrance skin sample" };
        readonly List<Renderer> air = new List<Renderer>();
        readonly List<Renderer> vista = new List<Renderer>();
        readonly Vector3 axis, origin,right,up,eye;
        readonly bool upright;
        readonly Color tint;
        readonly float low, high, farthestSkin;
        // For scenery the cut still travels along a single world-space axis.
        // Sample the first visible layer of each view tile to spend more time
        // where there is actual architecture, less in the gaps between sets.
        const int Columns=128, Rows=72, Bins=196;
        readonly float[] nearest, schedule;
        readonly float range;
        int seen;
        uint random = 1462913;
        float Unit()
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            return (random & 0xffffff) / 16777216f;
        }

        public SurfaceAssembly(Transform parent, Camera lens, Transform model, Color accent)
        {
            upright = model != null;
            origin = upright ? Vector3.zero : lens.transform.position;
            axis = upright ? Vector3.up : lens.transform.forward;
            tint = accent;
            range=Mathf.Min(64,lens.farClipPlane);
            if(!upright)
            {
                nearest=new float[Columns*Rows];
                for(int i=0;i<nearest.Length;i++) nearest[i]=range;
                schedule=new float[Bins+1];
            }
            right=lens.transform.right; up=lens.transform.up; eye=lens.transform.position;
            var shader = Resources.Load<Shader>("DollFight/Shaders/AnimeParticle");
            if (shader && DuelParticleDirector.Enabled)
            {
                sparks = new AnimeParticleLayer("Condensing surface",parent,shader,24000,FlightLayer,true);
                var foil=Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if(foil!=null && foil.isSupported) flakes=new Fragments(parent,foil);
                Debug.Log("DOLLFIGHT_FACETS shader="+(foil ? foil.name : "none"));
            }
            low = float.MaxValue; high = float.MinValue;
            var viewDirection=lens.transform.forward;
            var planes = GeometryUtility.CalculateFrustumPlanes(lens);
            var objects = upright ? model.GetComponentsInChildren<Renderer>() :
                UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            foreach (var r in objects)
            {
                if (!r.enabled || (lens.cullingMask & (1 << r.gameObject.layer)) == 0 ||
                    (!upright && !GeometryUtility.TestPlanesAABB(planes,r.bounds))) continue;
                if (!upright && (r.name.Contains("horizon",StringComparison.OrdinalIgnoreCase) ||
                    (r.sharedMaterial && r.sharedMaterial.shader.name == "DollFight/ArenaVista")))
                { vista.Add(r); continue; }
                if (!upright && r.sharedMaterial && (r.sharedMaterial.renderQueue>=3000 ||
                    r.sharedMaterial.shader.name.Contains("LightCone"))) { air.Add(r); continue; }
                Mesh mesh;
                bool skinned=false;
                if (r is SkinnedMeshRenderer sk && sk.sharedMesh != null)
                {
                    mesh=sk.sharedMesh;
                    vertices.Clear();
                    if (mesh.isReadable) SelectionPortraits.AccumulateSkin(sk,vertices,float.NegativeInfinity);
                    skinned=mesh.vertexCount==vertices.Count;
                    if (!skinned) { baked.Clear(); sk.BakeMesh(baked); mesh=baked; }
                }
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
                    mf.sharedMesh.isReadable && r.sharedMaterial && r.sharedMaterial.renderQueue < 3000)
                    mesh = mf.sharedMesh;
                else continue;
                var world = r.transform.localToWorldMatrix;
                if (!skinned) mesh.GetVertices(vertices);
                for (int i=0; i<vertices.Count; ++i)
                {
                    Vector3 p = vertices[i] = skinned ? vertices[i] : world.MultiplyPoint3x4(vertices[i]);
                    if (upright)
                    {
                        low = Mathf.Min(low,p.y); high = Mathf.Max(high,p.y);
                        farthestSkin=Mathf.Max(farthestSkin,Vector3.Dot(p-eye,viewDirection));
                    }
                }
                if (sparks == null && upright) continue;
                for (int s=0; s<mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    mesh.GetTriangles(triangles,s);
                    for (int j=0; j+2<triangles.Count; j+=3)
                        Scatter(vertices[triangles[j]],vertices[triangles[j+1]],vertices[triangles[j+2]],lens);
                }
            }
            if (!upright)
            {
                BuildSchedule(lens);
                low=schedule[0];
                high=schedule[Bins];
            }
            else if (high-low < .1f) { low = 0; high = 2; }
            Debug.Log($"DOLLFIGHT_SCAN axis={axis} from={low:F2} to={high:F2} samples={surface.Count} sky={vista.Count} mid={(upright ? (low+high)*.5f : Section(.5f)):F2}");
        }

        void BuildSchedule(Camera lens)
        {
            // Interior surfaces must not send shards through a nearer facade.
            int kept=0;
            for(int i=0;i<surface.Count;i++)
            {
                var sample=surface[i];
                if(sample.distance<=nearest[sample.tile]*1.055f+.18f)
                    surface[kept++]=sample;
            }
            surface.RemoveRange(kept,surface.Count-kept);
            int occupied=0;
            for(int i=0;i<nearest.Length;i++)
                if(nearest[i]<range) nearest[occupied++]=nearest[i];
            if(occupied<64)
            {
                // E.g. a custom stage containing only non-readable meshes.
                for(int i=0;i<=Bins;i++) schedule[i]=Mathf.Lerp(lens.nearClipPlane,range,(float)i/Bins);
                return;
            }
            Array.Sort(nearest,0,occupied);
            float start=Mathf.Max(lens.nearClipPlane+.01f,nearest[occupied/300]-.14f);
            float end=Mathf.Min(range,Mathf.Max(start+1,nearest[occupied-1-occupied/400]+.27f));
            var weights=new float[Bins+1];
            for(int i=0;i<occupied;i++)
            {
                int k=Mathf.Clamp(Mathf.RoundToInt((nearest[i]-start)*Bins/(end-start)),0,Bins);
                // Smooth dense, flat walls across a small physical neighbourhood.
                for(int j=Mathf.Max(0,k-6);j<=Mathf.Min(k+6,Bins);j++)
                    weights[j]+=7-Mathf.Abs(j-k);
            }
            float sum=0;
            for(int i=0;i<=Bins;i++) sum+=weights[i];
            float mass=0;
            for(int i=0;i<=Bins;i++)
            {
                mass+=weights[i];
                weights[i]=Mathf.Lerp((float)i/Bins,mass/sum,.72f);
            }
            int cursor=1;
            for(int i=0;i<=Bins;i++)
            {
                float goal=(float)i/Bins;
                while(cursor<Bins && weights[cursor]<goal) cursor++;
                float blend=Mathf.InverseLerp(weights[cursor-1],weights[cursor],goal);
                schedule[i]=Mathf.Lerp(start,end,(cursor-1+blend)/Bins);
            }
        }

        float Section(float time)
        {
            float at=Mathf.Clamp01(time)*Bins;
            int i=Mathf.Min((int)at,Bins-1);
            return Mathf.Lerp(schedule[i],schedule[i+1],at-i);
        }

        void Scatter(Vector3 a,Vector3 b,Vector3 c,Camera lens)
        {
            Vector3 ab=b-a, ac=c-a;
            var cross=Vector3.Cross(ab,ac);
            float area=cross.magnitude*.5f;
            float density=upright ? 25000 : 96;
            if (!upright)
            {
                float depth=Vector3.Dot((a+b+c)/3-origin,axis);
                if (depth < -10 || depth > range+10) return;
                density *= Mathf.Clamp(76f/(1+depth*depth),.08f,4);
                if (Mathf.Abs(cross.y)>1.95f*area && Mathf.Abs(a.y)<.05f)
                    density*=1.15f;
            }
            int count = Mathf.Min(5000, Mathf.FloorToInt(area*density+Unit()));
            if (count==0) return;
            var normal=cross.normalized;
            if(Vector3.Dot(normal,eye-a)<0) normal=-normal;
            for(int j=0;j<count;j++)
            {
                float u=Unit(),v=Unit();
                if (u+v>1) { u=1-u; v=1-v; }
                var p=a+ab*u+ac*v;
                int tile=0;
                if (!upright)
                {
                    var uv=lens.WorldToViewportPoint(p);
                    if (uv.z<.25f || uv.z>=range || uv.x<-.04f || uv.x>1.04f || uv.y<-.04f || uv.y>1.04f) continue;
                    tile=Mathf.Clamp((int)(uv.y*Rows),0,Rows-1)*Columns+Mathf.Clamp((int)(uv.x*Columns),0,Columns-1);
                    nearest[tile]=Mathf.Min(uv.z,nearest[tile]);
                    if(sparks==null) continue;
                }
                // Reservoir sampling prevents dense costumes from starving the face.
                var point=new Sample {p=p,n=normal,tile=tile,distance=Vector3.Dot(p-origin,axis),seed=Unit(),angle=Unit()*6.28318f};
                if (++seen<=MaxSamples) surface.Add(point);
                else { int index=(int)(Unit()*seen); if (index<MaxSamples) surface[index]=point; }
            }
        }

        // The same sampled triangle supplies the destination and its tangent
        // plane. Each flake brings a tiny patch of the final material with it.
        // Its UVs stay anchored to the finished model throughout the flight.
        sealed class Fragments : IDisposable
        {
            const int Limit=15000;
            readonly List<Vector3> positions=new List<Vector3>(Limit*3);
            readonly List<Vector2> uv=new List<Vector2>(Limit*3);
            readonly List<Color32> colors=new List<Color32>(Limit*3);
            readonly int[] indices=new int[Limit*3];
            readonly GameObject host;
            readonly Mesh mesh;
            readonly Material material;
            RenderTexture atlas;
            Matrix4x4 vp;
            internal Fragments(Transform parent,Shader shader)
            {
                for(int i=0;i<indices.Length;i++) indices[i]=i;
                host=new GameObject("Material fragments"){layer=FlightLayer};
                host.transform.SetParent(parent,false);
                host.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                mesh=new Mesh{name="Surface flakes"};
                mesh.MarkDynamic();
                host.AddComponent<MeshFilter>().sharedMesh=mesh;
                material=new Material(shader){name="Incoming material",renderQueue=3020};
                var renderer=host.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=material;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows=false;
            }
            public void Begin(Camera lens)
            {
                if(atlas==null)
                {
                    var target=lens.targetTexture;
                    var active=RenderTexture.active;
                    atlas=new RenderTexture(960,540,24,RenderTextureFormat.ARGB32){
                        name="Reference material",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                    try
                    {
                        vp=lens.projectionMatrix*lens.worldToCameraMatrix;
                        lens.targetTexture=atlas;
                        lens.Render();
                        material.mainTexture=atlas;
                    }
                    finally { lens.targetTexture=target; RenderTexture.active=active; }
                }
                positions.Clear(); uv.Clear(); colors.Clear();
            }
            Vector2 Project(Vector3 p)
            {
                var q=vp.MultiplyPoint(p);
                return new Vector2(.5f+.5f*q.x,.5f+.5f*q.y);
            }
            public void Piece(Vector3 anchor,Vector3 center,Vector3 n,float size,float turn,float flight,float opacity,float finish)
            {
                if(positions.Count>=indices.Length || opacity<.02f) return;
                Vector3 basis=Vector3.Cross(n,Mathf.Abs(n.y)>.88f?Vector3.forward:Vector3.up).normalized;
                Vector3 bitangent=Vector3.Cross(n,basis);
                float sin=Mathf.Sin(turn),cos=Mathf.Cos(turn);
                Vector3 x=(basis*cos+bitangent*sin)*size;
                Vector3 y=(bitangent*cos-basis*sin)*size;
                Vector3 a=x*1.14f-y*.29f, b=y*.87f, c=-x*.85f-y*.67f;
                uv.Add(Project(anchor+a)); uv.Add(Project(anchor+b)); uv.Add(Project(anchor+c));
                // Fold about the local tangent, then land flush to the original face.
                Vector3 lift=n*(Mathf.Sin(flight*9+turn)*size*flight*1.2f);
                positions.Add(center+a+lift); positions.Add(center+b-lift); positions.Add(center+c);
                byte alpha=(byte)(Mathf.Clamp01(opacity)*255);
                // Keep the unlit side cool. Colour returns on contact.
                byte warm=(byte)(145+110*finish), green=(byte)(174+81*finish);
                colors.Add(new Color32(255,252,247,alpha));
                colors.Add(new Color32(warm,green,245,alpha));
                colors.Add(new Color32((byte)(warm*.61f),(byte)(green*.71f),213,alpha));
            }
            public void Upload()
            {
                mesh.Clear(false);
                if(positions.Count==0) return;
                mesh.SetVertices(positions); mesh.SetUVs(0,uv); mesh.SetColors(colors);
                mesh.SetIndices(indices,0,positions.Count,MeshTopology.Triangles,0,true);
            }
            public void Dispose()
            {
                host.SetActive(false);
                if(atlas!=null) { atlas.Release(); UnityEngine.Object.Destroy(atlas); }
                UnityEngine.Object.Destroy(host); UnityEngine.Object.Destroy(mesh); UnityEngine.Object.Destroy(material);
            }
        }

        Vector3 Path(Sample a,float phase,float lane,float progress)
        {
            float flow=progress*8.3f+lane*1.62f+phase*4.4f;
            float theta=a.angle+phase*3.5f;
            Vector3 current=upright ?
                right*(lane*.73f+Mathf.Cos(flow)*.49f) + up*(.26f+Mathf.Sin(flow)*.47f) :
                right*(lane*.49f+Mathf.Cos(flow)*.29f)+up*(.66f+Mathf.Sin(flow)*.41f)-axis*.64f;
            return current+(right*Mathf.Cos(theta)+up*Mathf.Sin(theta))*(.085f+.24f*a.seed)+a.n*.26f;
        }

        void Dust(Camera lens,float leading,float painted,float progress)
        {
            if(sparks==null) return;
            sparks.Clear();
            flakes?.Begin(lens);
            float span=high-low;
            float global=Ease(progress*14)*Ease((1-progress)*14);
            float ahead=upright ? span*.30f : Mathf.Clamp(Section(progress+.245f)-leading,.55f,Mathf.Max(1,leading*.62f));
            float seam=upright ? span*.015f : Mathf.Max(.06f,leading-painted);
            if(global>.001f)
            for(int i=0;i<surface.Count;i++)
            {
                Sample a=surface[i];
                float seed=a.seed;
                // Spread arrival times to leave a dense, stable shell at the
                // leading edge. The colouring front follows within a few frames.
                float lead=ahead*(.62f+.64f*seed);
                float v=(a.distance-leading)/lead;
                float edge=(a.distance-painted)*.015f/seam;
                if(v>1 || edge<-.008f) continue;
                float r=Mathf.Max(0,v);
                float phase=Mathf.Max(0,r-.075f);
                float flight=phase*phase;
                float body=1-Ease((r-.3f)/.66f);
                float contact=1-Ease(Mathf.Abs(edge)*67);
                float settle=Ease(1-r*3.95f);
                float finish=Ease(1-r*2.2f);
                // Paths share a moving tangent. Swarms peel away from the two
                // sides and fold inwards, with only a little individual drift.
                float lane=(i&2)==0 ? -1 : 1;
                float rayDistance=upright ? 1 : Mathf.Max(.3f,a.distance*.15f);
                float extent=upright ? 1.27f : 1.95f*rayDistance;
                Vector3 spread=Path(a,phase,lane,progress);
                Vector3 p=a.p+spread*(extent*flight);
                float length=(upright?.009f:.044f*rayDistance)*(.58f+.8f*seed);
                bool carry=i%17==0;
                if(v>-.016f && (i%2==0 || carry || !upright))
                {
                    float side=length*(.76f+1.18f*settle+1.35f*flight);
                    if(carry) side*=1+Ease(phase*3.8f)*(upright ? 2.25f : .98f);
                    else if(upright) side*=1.13f;
                    flakes?.Piece(a.p,p,a.n,side,a.angle+phase*2,phase,
                        body*global*(.71f+.29f*settle),finish);
                }
                // Reserve highlights for the leading and landing edges of a
                // flake. Hundreds of simultaneous crosses blow out the albedo.
                // A few glancing highlights follow the actual curved approach
                // of a larger fragment. Sample the path back in time so each
                // trail points inwards even while the current is turning.
                if(i%(upright ? 289 : 149)==0 && phase>.11f && phase<.81f)
                {
                    float light=global*body*Ease((phase-.11f)*4);
                    Vector3 from=p;
                    var gold=i%3==0 ? new Color(1,.66f,.28f) : tint;
                    for(int j=1;j<=4;j++)
                    {
                        float delta=.036f*j;
                        float old=phase+delta;
                        Vector3 tail=a.p+Path(a,old,lane,progress-delta*lead/(span*1.27f))*(extent*old*old);
                        float taper=1-.2f*j;
                        float width=length*(.19f+.33f*taper);
                        sparks.Emit(new AnimeParticle {
                            position=from,ribbonStart=tail,ribbonStartTangent=from-tail,
                            color=Alpha(gold,light*taper*.43f),life=1,size=width,endSize=width,
                            shape=AnimeParticleShape.Ribbon,age=.01f
                        });
                        from=tail;
                    }
                }
                bool comet=i%59==0 && phase>.14f;
                bool glint=i%(upright ? 359 : 241)==0;
                if(i%(upright ? 5 : 3)!=1 && !glint && !comet) continue;
                float weight=global*(upright?.57f:1.06f);
                float release=Ease((edge+.008f)/.015f);
                float energy=body*(.105f+.16f*seed-.073f*settle)*release + (upright ? .17f : .35f)*contact;
                float theta=a.angle+phase*3.5f;
                Color c=Color.Lerp(tint,new Color(.18f,.54f,1),.13f+.18f*Mathf.Sin(theta));
                if(i%7<2) c=Color.Lerp(new Color(1,.32f,.1f),Amber,seed);
                c=Color.Lerp(c,Ivory,contact*.24f);
                if(glint) c=Color.Lerp(Amber,Ivory,seed);
                float size=length*(glint ? 1.83f : comet ? .25f : i%4==0 ? .57f : .41f);
                sparks.Emit(new AnimeParticle {
                    position=p, velocity=comet ? -spread : Vector3.zero,stretch=comet ? length*(1+flight*7) : 0,
                    color=Alpha(c,energy*weight*(glint?2.71f : comet?1.73f:1)), life=1, size=size, endSize=size,
                    shape=comet ? AnimeParticleShape.Streak : glint ? AnimeParticleShape.SlashCross :
                        i%4==0 ? AnimeParticleShape.Shard : AnimeParticleShape.Glow,
                    rotation=theta,age=.01f
                });
            }
            sparks.Upload();
            flakes?.Upload();
        }

        // Keep x, y and w unchanged. z = +/- (w - k * (height - world.y)).
        // The GPU intersects every triangle with this horizontal world plane.
        // Changing the sign when the plane passes the eye keeps depth monotone.
        void Slice(Camera lens, float cut, float band=0)
        {
            lens.ResetProjectionMatrix();
            if (!upright)
            {
                lens.farClipPlane=Mathf.Max(lens.nearClipPlane+.01f,cut);
                return;
            }
            var projection=lens.projectionMatrix;
            var clip=lens.cameraToWorldMatrix.transpose*new Vector4(0,-1,0,cut);
            if (Mathf.Abs(clip.w)<.001f) clip.w=.001f;
            // Bound the back of the clay pass as well: the second clip plane
            // lies at cut - 2*viewDepth/slope. Otherwise colour cutouts in
            // transparent hair, sleeves and veils expose solid clay underneath.
            float slope=band>0 ? 2*(farthestSkin+.05f)/band : .52f;
            projection.SetRow(2,(projection.GetRow(3)-clip*slope)*Mathf.Sign(clip.w));
            lens.projectionMatrix=projection;
        }

        public void Render(Camera lens,float progress)
        {
            if (progress>=1) { lens.Render(); return; }
            int mask=lens.cullingMask;
            var clear=lens.clearFlags;
            float far=lens.farClipPlane;
            var projection=lens.projectionMatrix;
            float t=Mathf.Clamp01(progress);
            float front,ink;
            if(upright)
            {
                front=Mathf.LerpUnclamped(low,high,t*1.27f-.165f);
                ink=front-(high-low)*.017f;
            }
            else
            {
                float u=(t-.065f)/.82f;
                front=Section(u)-Mathf.Max(0,-u)*(high-low)*.72f;
                ink=front-Mathf.Clamp(.60f*(front-Section(u-.035f)),.045f,.22f);
                // Finish the back of the set before the distant panorama fades in.
                float horizon=Ease((t-.885f)/.09f);
                front=Mathf.Lerp(front,far,horizon);
                ink=Mathf.Lerp(ink,far,horizon);
            }
            try
            {
                Dust(lens,front,ink,t);
                foreach(var r in vista) if(r) r.enabled=false;
                foreach(var r in air) if(r) r.enabled=false;
                lens.cullingMask=mask & ~(1<<FlightLayer);
                lens.clearFlags=CameraClearFlags.SolidColor;
                if (clay!=null && clay.isSupported)
                {
                    Slice(lens,front,front-ink);
                    lens.RenderWithShader(clay,"");
                    lens.clearFlags=CameraClearFlags.Depth;
                }
                // Mist, rain and aerial lights arrive with the panorama. Their
                // transparent billboards have no physical cross-section.
                Slice(lens,ink);
                lens.Render();
                lens.ResetProjectionMatrix();
                lens.farClipPlane=far;
                if (sparks!=null)
                {
                    lens.projectionMatrix=projection;
                    lens.clearFlags=CameraClearFlags.Depth;
                    lens.cullingMask=1<<FlightLayer;
                    lens.Render();
                }
            }
            finally
            {
                foreach(var r in vista) if(r) r.enabled=true;
                foreach(var r in air) if(r) r.enabled=true;
                lens.ResetProjectionMatrix();
                lens.farClipPlane=far;
                lens.clearFlags=clear;
                lens.cullingMask=mask;
            }
        }

        public void Dispose()
        {
            flakes?.Dispose();
            sparks?.Dispose();
            UnityEngine.Object.Destroy(baked);
        }
    }
}
