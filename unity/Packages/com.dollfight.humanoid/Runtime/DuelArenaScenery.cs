using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Finish = DollFight.ArenaMesh.Finish;

namespace DollFight
{
    // World geometry is built once on scene entry. Each material spans the whole set.
    sealed partial class DuelArenaScenery : MonoBehaviour
    {
        readonly List<Object> owned = new List<Object>(9);
        Material surfaces;
        Mesh entranceMesh;
        StageCraftSet modeledSet;
        static readonly Color Iron=C(53,65,74), Steel=C(105,121,127), Brass=C(177,127,65);
        static readonly Color Basalt=C(85,101,104);
        static Color C(byte r,byte g,byte b) => new Color32(r,g,b,255);
        static Vector3 P(float x,float y,float z) => new Vector3(x,y,z);
        static float Hash(int n) { uint x=(uint)n*747796405u+2891336453u; x=((x>>((int)(x>>28)+4))^x)*277803737u; return ((x>>22)^x)/4294967295f; }
        static Color Patina(Color a,int seed,float range=.16f) => Color.Lerp(a*.80f,a*1.20f,.50f+(Hash(seed)-.5f)*(range/.20f));

        T Keep<T>(T obj) where T:Object { owned.Add(obj); return obj; }

        Renderer Mount(string label,Mesh mesh,Material material,Transform parent=null)
        {
            var host=parent!=null?parent:transform;
            var child=new GameObject(label){layer=host.gameObject.layer};child.transform.SetParent(host,false);
            child.AddComponent<MeshFilter>().sharedMesh=Keep(mesh);
            var view=child.AddComponent<MeshRenderer>();view.sharedMaterial=material;
            view.shadowCastingMode=ShadowCastingMode.Off;view.receiveShadows=false;
            return view;
        }

        public void Build(string stage,bool hasScan)
        {
            if (stage == "dohyo" || stage == "orrery")
            {
                bool dohyo = stage == "dohyo";
                modeledSet = new StageCraftSet(transform, dohyo ? "QuakeDohyo" : "StoneOrrery", gameObject.layer);
                // The shared harbour camera looks towards -Z. Face the open pier and the village
                // into that sightline, preserving the panoramic sky and the combat coordinate frame.
                if (dohyo) modeledSet.ModelRoot.localRotation = Quaternion.Euler(0,180,0);
                var vista = Resources.Load<Texture2D>("DollFight/StageCraft/Horizon/" + (dohyo ? "harbor-dusk" : "vault-night"));
                if (vista != null)
                {
                    var material = Keep(new Material(Resources.Load<Shader>("DollFight/Shaders/ArenaVista")));
                    material.SetTexture("_MainTex", vista);
                    Mount("Arena horizon", Horizon(), material);
                }
                BuildAir(dohyo?3:4);
                Debug.Log($"ARENA_SCENERY {stage} model={modeledSet.HasStructure}");
                return;
            }
            bool port=stage=="underground", belfry=stage=="saint-maurice";
            transform.localRotation=port?Quaternion.Euler(0,180,0):Quaternion.identity;
            string art=port?"port":belfry?"belfry":"peak";
            var panorama=Resources.Load<Texture2D>("DollFight/StageSets/"+art);
            surfaces=Keep(new Material(Resources.Load<Shader>("DollFight/Shaders/ArenaSurface")){name=art+" surfaces"});
            surfaces.SetTexture("_StoneMap",Resources.Load<Texture2D>("DollFight/UltimateMaterials/paving-color"));
            surfaces.SetTexture("_GrainMap",Resources.Load<Texture2D>("DollFight/Textures/concrete_floor_worn_001_diff_1k"));
            surfaces.SetTexture("_Crag",Resources.Load<Texture2D>("DollFight/UltimateMaterials/crag-color"));
            surfaces.SetTexture("_CragNormal",Resources.Load<Texture2D>("DollFight/UltimateMaterials/crag-normal"));
            surfaces.SetTexture("_StoneNormal",Resources.Load<Texture2D>("DollFight/UltimateMaterials/paving-normal"));
            surfaces.SetFloat("_Theme",port?0:belfry?1:2);
            var architecture=new ArenaMesh();
            if(port) Port(architecture);
            else if(belfry) Belfry(architecture,hasScan);
            else Summit(architecture,hasScan);
            // The entry shot samples the actual floor, rails and architecture.
            // Release the CPU copy as soon as that sequence finishes.
            bool sampling=DuelSceneTransition.IsActive && DuelParticleDirector.Enabled;
            var mesh=architecture.Bake(art+" architecture",sampling);
            var structure=Mount(art+" architecture",mesh,surfaces);
            if(sampling) entranceMesh=mesh;
            structure.shadowCastingMode=ShadowCastingMode.On;
            structure.receiveShadows=true;
            // The full nave runs to the horizon. Sample from the fighting lane, not its bounds centre.
            structure.probeAnchor=transform;
            structure.reflectionProbeUsage=ReflectionProbeUsage.Simple;
            modeledSet=new StageCraftSet(transform,port?"QuayMachinery":belfry?"BelfryVault":"SummitSanctum",gameObject.layer);
            if(panorama!=null)
            {
                var material=Keep(new Material(Resources.Load<Shader>("DollFight/Shaders/ArenaVista")){name=art+" horizon"});
                material.SetTexture("_MainTex",panorama);
                Mount(art+" horizon",Horizon(),material);
            }
            BuildAir(port?0:belfry?1:2);
            Debug.Log($"ARENA_SCENERY {stage} triangles={architecture.Faces} vista={panorama!=null} scan={hasScan}");
        }

        static Mesh Horizon()
        {
            const int sides=64;
            int bottomPole = 2 * (sides + 1), topPole = bottomPole + 1;
            var vertices = new Vector3[topPole + 1];
            var uv = new Vector2[vertices.Length];
            var indices = new int[sides * 12];
            vertices[bottomPole] = Vector3.down * 28;
            vertices[topPole] = Vector3.up * 33;
            uv[bottomPole] = new Vector2(.5f, -1);
            uv[topPole] = new Vector2(.5f, 2);
            for(int i=0;i<=sides;i++)
            {
                float a=(i/(float)sides-.5f)*2*Mathf.PI;
                Vector3 dir=P(Mathf.Sin(a),0,Mathf.Cos(a))*28;
                vertices[2*i]=dir+Vector3.down*13.3f; vertices[2*i+1]=dir+Vector3.up*18.4f;
                // The front 145 degrees use the original plate. Fold the unobserved reverse hemisphere continuously.
                float u=.5f+.5f*Mathf.Clamp(a/1.27f,-1,1);
                if(Mathf.Abs(a)>1.27f) u=Mathf.Lerp(u,.5f,(Mathf.Abs(a)-1.27f)/(Mathf.PI-1.27f));
                uv[2*i]=new Vector2(u,0);uv[2*i+1]=new Vector2(u,1);
                if(i==sides)continue;
                int v = 2 * i, k = 12 * i;
                indices[k] = v; indices[k+1] = v+1; indices[k+2] = v+2;
                indices[k+3] = v+2; indices[k+4] = v+1; indices[k+5] = v+3;
                indices[k+6] = v+1; indices[k+7] = topPole; indices[k+8] = v+3;
                indices[k+9] = v+2; indices[k+10] = bottomPole; indices[k+11] = v;
            }
            var mesh=new Mesh{name="Stage panorama shell",vertices=vertices,uv=uv,triangles=indices};
            mesh.RecalculateBounds();mesh.UploadMeshData(true);return mesh;
        }

        // Each entry is an existing lamp in the stage's local coordinates plus its halo radius.
        static Vector4[] Lights(int theme)
        {
            switch(theme)
            {
                case 0: return new[] { new Vector4(-3.56f,2.35f,2.94f,.51f),new Vector4(3.56f,2.35f,2.94f,.51f),
                    new Vector4(-1.82f,2.65f,7.99f,.28f) };
                case 1: return new[] { new Vector4(-3.13f,1.20f,1.32f,.47f),new Vector4(3.13f,1.20f,1.32f,.47f),
                    new Vector4(-3.42f,1.20f,5.29f,.52f),new Vector4(3.42f,1.20f,5.29f,.52f) };
                case 2: return new[] { new Vector4(-4.4f,1.10f,5.47f,.54f) };
                default: return System.Array.Empty<Vector4>();
            }
        }

        void BuildAir(int theme)
        {
            // The last two sets face -Z. Keep mist beyond the fighters on every stage.
            bool reverse=theme>=3;
            int specks=theme==0?92:theme==1?47:theme==2?20:0;
            int wisps=theme==2?14:8;
            Vector4[] lights=Lights(theme);
            int count=specks+wisps+lights.Length;
            var vert=new Vector3[count*4];var uv=new Vector2[count*4];var data=new Vector2[count*4];var tri=new int[count*6];
            for(int n=0;n<count;n++)
            {
                float seed=Hash(n+87), r=Hash(n+11);
                Vector3 pos;
                float w,h,kind;
                if(n<wisps)
                {
                    float depth=theme==3?5.8f+seed*6f:3.5f+seed*3.4f;
                    float y=theme==2?-.64f+r*1.19f:theme==0?.45f+r*1.26f:.18f+r*.49f;
                    pos=P(((n+Hash(n+315))/wisps-.5f)*(theme==2?18:13),y,reverse?-depth:depth);
                    w=1.48f+1.53f*r;h=.22f+.27f*seed;kind=1;
                }
                else if(n<wisps+lights.Length)
                {
                    Vector4 lamp=lights[n-wisps];
                    pos=P(lamp.x,lamp.y,lamp.z);w=h=lamp.w;kind=2;
                }
                else
                {
                    pos=P((Hash(n+315)-.5f)*16,.18f+r*4.75f,2.4f+seed*6.9f);
                    w=theme==0?.005f:theme==1?.008f+.012f*seed:.017f;
                    h=theme==0?.095f+seed*.07f:w*1.3f;kind=0;
                }
                for(int j=0;j<4;j++)
                {
                    int index=4*n+j;float x=j==0||j==3?0:1, y=j<2?0:1;
                    vert[index]=pos+P((2*x-1)*w+(theme==0&&kind==0?y*.04f:0),(2*y-1)*h,0);
                    uv[index]=new Vector2(x,y);data[index]=new Vector2(seed,kind);
                }
                int v=4*n,k=6*n;tri[k]=v;tri[k+1]=v+1;tri[k+2]=v+2;tri[k+3]=v+2;tri[k+4]=v+3;tri[k+5]=v;
            }
            var mesh=new Mesh{name="Atmosphere patches",vertices=vert,uv=uv,uv2=data,triangles=tri};
            mesh.bounds=new Bounds(P(0,2,reverse?-6:6),P(35,14,24));mesh.UploadMeshData(true);
            var mat=Keep(new Material(Resources.Load<Shader>("DollFight/Shaders/ArenaAir")){name="Local atmosphere"});
            mat.SetFloat("_Theme",theme); Mount("Stage air",mesh,mat);
        }

        Vector4 dockGlow;
        public void SetTeamGlow(int player, float intensity)
        {
            dockGlow[player]=intensity;
            if (surfaces != null) surfaces.SetVector("_SideGlow",dockGlow);
        }

        internal void Impact(Vector3 world,float strength) => modeledSet?.Impact(world,strength);
        internal void ResetCues() => modeledSet?.ResetCues();
        internal void SampleModel(float seconds) => modeledSet?.Ambient(seconds);
        void Update()
        {
            if(entranceMesh!=null && !DuelSceneTransition.IsActive)
            {
                entranceMesh.UploadMeshData(true);
                entranceMesh=null;
            }
            SampleModel(Time.time);
        }

        void OnDestroy() { modeledSet?.Dispose();foreach(var item in owned) if(item!=null)Destroy(item); }
    }
}
