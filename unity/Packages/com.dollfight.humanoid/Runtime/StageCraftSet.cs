using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DollFight
{
    // Prefabs are imported native meshes. Each set owns its materials and moving fixtures.
    // Props share their imported mesh and PBR maps across all instances.
    sealed class StageCraftSet : IDisposable
    {
        const string Path = "DollFight/StageCraft/";
        readonly GameObject root;
        readonly Dictionary<string,Material> finishes = new Dictionary<string,Material>();
        readonly List<Fixture> fixtures = new List<Fixture>();
        readonly Dictionary<string,Bounds> propBounds = new Dictionary<string,Bounds>();
        readonly bool quake, stone, church, summit;
        readonly int layer;
        readonly Shader shader;
        readonly Vector4 key, sky;
        readonly Vector3 lightDirection;
        readonly Dictionary<string,Transform> seats = new Dictionary<string,Transform>();
        HarbourWater water;
        Material floor;
        Material carvedStone;
        Vector3 Seat(string name) => root.transform.InverseTransformPoint(seats["Seat_"+name].position);
        Vector3 strike;
        float eventAt=-8, impulse;
        public bool HasStructure { get; private set; }
        public Transform ModelRoot => root.transform;
        public bool Visible { set => root.SetActive(value); }
        enum Motion { Drum, Tassel, Pendulum, Wheel, Pinion, Hook, Armillary, Lantern, Hands, Cage, Bell, Boat, Meridian }
        readonly struct Fixture
        {
            public readonly Transform part;
            public readonly Quaternion bind;
            public readonly Vector3 scale, origin;
            public readonly Motion motion;
            public readonly float phase;
            public Fixture(Transform t, Motion type, int index)
            { part=t;origin=t.localPosition;bind=t.localRotation;scale=t.localScale;motion=type;phase=index*.81f; }
        }

        public StageCraftSet(Transform parent,string id,int renderLayer)
        {
            layer=renderLayer;quake=id=="QuakeDohyo";stone=id=="StoneOrrery";
            root=new GameObject(id+" | modelled set"){layer=layer};
            root.transform.SetParent(parent,false);
            shader=Resources.Load<Shader>("DollFight/Shaders/StageCraft");
            bool dock=id=="QuayMachinery";church=id=="BelfryVault";summit=id=="SummitSanctum";
            var sun = RenderSettings.sun;
            key = sun != null ? (Vector4)(sun.color.linear * sun.intensity) : new Vector4(1.2f,.8f,.55f,1);
            sky = RenderSettings.ambientSkyColor;
            lightDirection = sun != null ? -sun.transform.forward : Vector3.up;
            var structure=Resources.Load<GameObject>(Path+"Sets/"+id);
            if(structure==null || shader==null) { Debug.LogError("Missing authored stage "+id); return; }
            var model=Object.Instantiate(structure,root.transform,false);
            if(dock)
            {
                // Keep the inset glazing, mast, cabin and roof rigidly tied to the waterline.
                var parts=model.GetComponentsInChildren<Transform>(true);
                var hull=Array.Find(parts,t=>t.name=="Workboat");
                if(hull!=null)
                    foreach(var part in parts)
                        if(part.name=="Wheelhouse" || part.name=="WheelhouseRoof")
                            part.SetParent(hull,true);
            }
            long triangles=Prepare(model,true);
            HasStructure=triangles>0;
            if(quake)
            {
                triangles+=Prop("wooden_crate_01",new Vector3(-4.83f,-.581f,3.57f),.61f,19);
                triangles+=Prop("wooden_crate_01",new Vector3(-4.32f,-.581f,4.11f),.45f,-11);
                triangles+=Prop("barrel_03",new Vector3(4.21f,-.581f,3.88f),.79f,19);
                triangles+=Prop("wooden_crate_01",new Vector3(4.78f,-.581f,-3.52f),.56f,46);
                floor=Finish("earth");
            }
            else if(stone)
            {
                floor=Finish("basalt");
            }
            else if(dock)
            {
                triangles+=Prop("industrial_storage_cart",new Vector3(-2.83f,.017f,2.17f),1.13f,-24);
                triangles+=Prop("wooden_crate_01",new Vector3(-3.93f,.006f,1.78f),.53f,7);
                triangles+=Prop("wooden_crate_01",new Vector3(3.91f,.01f,2.32f),.63f,-19);
                triangles+=Prop("barrel_03",new Vector3(2.74f,.004f,2.71f),.77f,32);
                triangles+=Prop("barrel_03",new Vector3(4.35f,.006f,2.03f),.88f,-9);
                foreach(float x in new[]{-3.68f,-1.99f,1.08f,2.64f}) triangles+=Prop("old_tyre",new Vector3(x,-.24f,3.21f),.53f,4);
            }
            else if(church)
            {
                foreach(int sign in new[]{-1,1})
                {
                    triangles+=Prop("gothic_statue",Seat(sign<0?"WestFront":"EastFront")-Vector3.up*.021f,1.98f,180-sign*24);
                }
                triangles+=Prop("lantern_chandelier_01",Seat("LampFront"),1.06f,21,false,true);
                triangles+=Prop("lantern_chandelier_01",Seat("LampRear"),.97f,-24,false,true);
            }
            else
            {
                triangles+=Prop("brass_diya_lantern",Seat("SummitLamp"),.56f,6,false,true);
            }
            Debug.Log($"STAGE_CRAFT {id} triangles={triangles} articulated={fixtures.Count} model={HasStructure}");
        }

        long Prepare(GameObject group,bool authored)
        {
            long n=0;
            foreach(var t in group.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer=layer;
                if(!authored)continue;
                if(t.name.StartsWith("Seat_",StringComparison.Ordinal))seats.Add(t.name,t);
                Motion? motion=t.name.StartsWith("QuakeDrum")?Motion.Drum:t.name.StartsWith("QuakePendant")?Motion.Tassel:
                    t.name.StartsWith("StonePendulum")?Motion.Pendulum:t.name.StartsWith("ClockWheel")?Motion.Wheel:
                    t.name.StartsWith("FestivalLight")?Motion.Lantern:t.name.StartsWith("DialHands")?Motion.Hands:
                    t.name.StartsWith("PlanetCage")?Motion.Cage:t.name=="BellCasting"?Motion.Bell:
                    t.name=="Workboat"?Motion.Boat:t.name=="InnerMeridian"?Motion.Meridian:
                    t.name.StartsWith("ClockPinion")?Motion.Pinion:t.name=="CraneTackle"?Motion.Hook:t.name=="ArmillaryRotor"?Motion.Armillary:null;
                if(motion.HasValue)fixtures.Add(new Fixture(t,motion.Value,fixtures.Count));
            }
            foreach(var r in group.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mesh=r.GetComponent<MeshFilter>()?.sharedMesh;
                if(mesh==null)continue;
                for(int i=0;i<mesh.subMeshCount;i++) n+=mesh.GetIndexCount(i)/3;
                r.shadowCastingMode=ShadowCastingMode.On;r.receiveShadows=true;
                if(!authored)continue;
                var m=r.sharedMaterials;
                for(int i=0;i<m.Length;i++) if(m[i]!=null)m[i]=Finish(m[i].name);
                r.sharedMaterials=m;
                if(r.name=="WaterSurface"){r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;}
            }
            return n;
        }

        Material Finish(string name)
        {
            if(finishes.TryGetValue(name,out var material))return material;
            if(name=="water")
            {
                water=root.AddComponent<HarbourWater>();
                material=water.Initialize(quake);
                finishes.Add(name,material);
                return material;
            }
            if(name=="bedrock")
            {
                const string stone="DollFight/UltimateMaterials/crag-";
                material=new Material(Resources.Load<Shader>("DollFight/Shaders/SummitBedrock")){name="Summit weathered granite"};
                material.SetTexture("_Rock",Resources.Load<Texture2D>(stone+"color"));
                material.SetTexture("_Normal",Resources.Load<Texture2D>(stone+"normal"));
                material.SetVector("_KeyDir",lightDirection);
                finishes.Add(name,material);
                return material;
            }
            string tex=name;
            float scale=.82f,relief=.57f,rough=.73f,metal=0,glow=0;
            switch(name)
            {
                case "earth": scale=1.02f;relief=.68f;break;
                case "wood": scale=.94f;break;
                case "basalt": scale=.84f;relief=.59f;rough=.53f;break;
                case "iron": scale=.68f;rough=.62f;metal=.27f;break;
                case "weave": scale=2.1f;relief=.32f;break;
                case "hide": scale=1.7f;relief=.36f;break;
                case "brass": tex="iron";scale=1.32f;relief=.22f;rough=.33f;metal=.67f;break;
                case "glass": tex="basalt";scale=.53f;relief=.09f;rough=.22f;metal=.34f;glow=.38f;break;
                case "lamp": tex="weave";relief=.02f;glow=church?.64f:quake?.58f:stone?.82f:1.1f;break;
                case "needles": tex="weave";scale=.98f;relief=.39f;break;
                case "paper": tex="weave";scale=3;relief=.11f;glow=.79f;break;
                case "grisaille": tex="basalt";scale=.96f;relief=.08f;glow=church?.38f:.19f;rough=.49f;break;
                case "clerestory": tex="basalt";scale=.97f;relief=.08f;glow=.47f;rough=.54f;break;
                case "gilt": tex="iron";scale=1.3f;relief=.28f;metal=.69f;rough=.43f;break;
                case "signal": tex="iron";relief=.1f;glow=2.25f;break;
                case "masonry": scale=.65f;break;
            }
            string path=Path+"Surfaces/"+tex+"-";
            material=new Material(shader){name=name+" workshop finish",enableInstancing=true};
            var albedo=Resources.Load<Texture2D>(path+"color");
            if(albedo==null)Debug.LogWarning("Unknown stage finish "+name);
            material.SetTexture("_MainTex",albedo);
            material.SetTexture("_Relief",Resources.Load<Texture2D>(path+"normal"));
            material.SetTexture("_Packed",Resources.Load<Texture2D>(path+"orm"));
            material.SetVector("_Finish",new Vector4(relief,rough,metal,glow));
            material.SetFloat("_Tile",scale);material.SetVector("_KeyDir",lightDirection);
            material.SetVector("_KeyTint",key);material.SetVector("_SkyTint",sky);
            material.SetFloat("_Room",stone?1:0);
            material.SetFloat("_Nave",church?1:0);
            material.SetFloat("_Summit",summit?1:0);
            material.SetFloat("_Canopy",name=="needles"?1:0);
            material.SetFloat("_Signal",name=="signal"?1:0);
            material.SetFloat("_Festival",quake?1:0);
            material.SetFloat("_Floor",quake && name=="earth" || stone && name=="basalt"?1:0);
            finishes.Add(name,material);return material;
        }

        (GameObject item, Bounds bounds, long triangles) Model(string name)
        {
            var source=Resources.Load<GameObject>(Path+"Props/"+name);
            if(source==null)throw new InvalidOperationException("Missing stage model "+name);
            var item=Object.Instantiate(source,root.transform,false);
            if(!propBounds.TryGetValue(name,out var bounds))
            {
                bool first=true;Matrix4x4 local=item.transform.worldToLocalMatrix;
                foreach(var mesh in item.GetComponentsInChildren<MeshFilter>(true))
                {
                    if(mesh.sharedMesh==null)continue;
                    var b=mesh.sharedMesh.bounds;var m=local*mesh.transform.localToWorldMatrix;
                    for(int i=0;i<8;i++)
                    {
                        var p=m.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                        if(first){bounds=new Bounds(p,Vector3.zero);first=false;}else bounds.Encapsulate(p);
                    }
                }
                propBounds.Add(name,bounds);
            }
            return (item,bounds,Prepare(item,false));
        }
        static void Place(Transform t,Bounds b,Vector3 p,Vector3 scale,float yaw,bool top)
        {
            var rotation=Quaternion.Euler(0,yaw,0);
            Vector3 anchor=b.center;anchor.y=top?b.max.y:b.min.y;
            t.localScale=scale;t.localRotation=rotation;t.localPosition=p-rotation*Vector3.Scale(anchor,scale);
        }
        long Prop(string name,Vector3 p,float size,float yaw,bool longest=false,bool top=false)
        {
            var (item,b,count)=Model(name);Vector3 v=b.size;
            if(name=="gothic_statue")
            {
                // Preserve the scan's albedo and normal detail, soften the metallic highlights.
                foreach(var renderer in item.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if(carvedStone==null)
                    {
                        carvedStone=new Material(renderer.sharedMaterial) { name="Worn choir bronze" };
                        carvedStone.DisableKeyword("_METALLICGLOSSMAP");
                        carvedStone.SetFloat("_Metallic",.12f);
                        carvedStone.SetFloat("_Glossiness",.24f);
                        carvedStone.SetFloat("_GlossMapScale",.22f);
                        carvedStone.SetFloat("_BumpScale",.53f);
                        carvedStone.color=new Color(.78f,.68f,.57f,1);
                    }
                    renderer.sharedMaterial=carvedStone;
                }
            }
            float extent=longest?Mathf.Max(v.x,v.y,v.z):v.y;
            Place(item.transform,b,p,Vector3.one*(size/Mathf.Max(.001f,extent)),yaw,top);return count;
        }
        // A landing is local to the selected set, independent of the character or move.
        public void Impact(Vector3 world, float strength)
        {
            strike=world;
            impulse=Mathf.Clamp01(strength);
            eventAt=Time.time;
        }

        public void ResetCues()
        {
            eventAt=-8;
            impulse=0;
            if(floor!=null)floor.SetVector("_Strike", new Vector4(0,0,0,9));
        }

        public void Ambient(float age)
        {
            water?.SetTime(age);
            float t=age-eventAt;
            bool reacting=t>=0 && t<4 && impulse>0;
            float kick=reacting ? impulse*Mathf.Exp(-t*2.1f)*Mathf.Sin(t*8.3f) : 0;
            if(floor!=null && impulse>0)
            {
                floor.SetVector("_Strike",new Vector4(strike.x,0,strike.z,reacting?t:9));
                if(!reacting)impulse=0;
            }
            // Pair the 36 and 18 tooth gears at a fixed 2:1 ratio. The initial
            // pinion offset is baked into the mesh at half a tooth pitch.
            float angle=age*4.5f;
            foreach(var f in fixtures)
            {
                float sway=Mathf.Sin(1.86f*age+f.phase);
                Quaternion spin;
                switch(f.motion)
                {
                    case Motion.Drum:
                        float vibration=reacting ? impulse*.022f*Mathf.Exp(-8*t)*Mathf.Sin(48*t) : 0;
                        f.part.localScale=f.scale*(1+vibration);
                        continue;
                    case Motion.Tassel:
                        spin=Quaternion.Euler(5*sway+13*kick,0,6*Mathf.Sin(age*2.3f+f.phase)); break;
                    case Motion.Lantern:
                        spin=Quaternion.Euler(2*sway+6*kick,0,4*Mathf.Sin(age*1.67f+.5f*f.phase)); break;
                    case Motion.Wheel: spin=Quaternion.AngleAxis(angle,Vector3.forward); break;
                    case Motion.Pinion: spin=Quaternion.AngleAxis(-2*angle,Vector3.forward); break;
                    case Motion.Hands: spin=Quaternion.AngleAxis(-age*1.3f,Vector3.forward); break;
                    case Motion.Cage: spin=Quaternion.AngleAxis(age*14+f.phase*20,Vector3.up); break;
                    case Motion.Pendulum:
                        spin=Quaternion.AngleAxis(7*Mathf.Sin(2.44f*age)+7*kick,Vector3.forward); break;
                    case Motion.Bell:
                        spin=Quaternion.AngleAxis(4*Mathf.Sin(age*1.97f)+14*kick,Vector3.right); break;
                    case Motion.Armillary: spin=Quaternion.AngleAxis(age*5.5f,Vector3.right); break;
                    // Oscillate the elevation ring through a limited arc so the two bands
                    // cannot both disappear edge-on from the fighting camera.
                    case Motion.Meridian: spin=Quaternion.AngleAxis(34+39*Mathf.Sin(age*.33f),Vector3.right); break;
                    case Motion.Boat:
                        f.part.localPosition=f.origin+Vector3.up*(.041f*Mathf.Sin(age*1.21f)+.012f*Mathf.Sin(age*2.24f));
                        spin=Quaternion.Euler(1.16f*Mathf.Sin(age*1.45f),0,.46f*Mathf.Sin(age*1.08f)); break;
                    case Motion.Hook: spin=Quaternion.Euler(.94f*Mathf.Sin(age*.64f),0,1.7f*Mathf.Sin(age*.83f)+2*kick); break;
                    default:continue;
                }
                f.part.localRotation=f.bind*spin;
            }
        }
        public void Dispose()
        {
            Object.Destroy(root);
            foreach(var mat in finishes.Values)Object.Destroy(mat);
            finishes.Clear();
            if(carvedStone!=null)Object.Destroy(carvedStone);
        }
    }
}

