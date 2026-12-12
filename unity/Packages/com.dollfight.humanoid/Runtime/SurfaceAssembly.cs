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
        const int FlightLayer = 28;
        const int MaxSamples = 56000;
        readonly Shader clay = Resources.Load<Shader>("DollFight/Shaders/StageClay");
        readonly AnimeParticleLayer sparks;
        readonly List<Vector3> surface = new List<Vector3>(MaxSamples);
        readonly List<Vector3> vertices = new List<Vector3>(48000);
        readonly List<int> triangles = new List<int>(100000);
        readonly Mesh baked = new Mesh { name = "Entrance skin sample" };
        readonly List<Renderer> air = new List<Renderer>();
        readonly List<Renderer> vista = new List<Renderer>();
        readonly Vector3 axis, origin;
        readonly bool upright;
        readonly Color tint;
        readonly float low, high;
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
            tint = upright ? accent : new Color(.27f,.76f,1f);
            var shader = Resources.Load<Shader>("DollFight/Shaders/AnimeParticle");
            if (shader && DuelParticleDirector.Enabled)
                sparks = new AnimeParticleLayer("Condensing surface",parent,shader,22000,FlightLayer,true);
            low = float.MaxValue; high = float.MinValue;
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
                    if (upright) { low = Mathf.Min(low,p.y); high = Mathf.Max(high,p.y); }
                }
                if (sparks == null) continue;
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
                // Keep a constant, near-to-far axis during the lens push-in.
                low = .4f;
                high = Mathf.Clamp(Vector3.Distance(lens.transform.position,Vector3.zero) + 9f,10,25);
            }
            else if (high-low < .1f) { low = 0; high = 2; }
            Debug.Log($"DOLLFIGHT_SCAN axis={axis} from={low:F2} to={high:F2} samples={surface.Count} sky={vista.Count}");
        }

        void Scatter(Vector3 a,Vector3 b,Vector3 c,Camera lens)
        {
            Vector3 ab=b-a, ac=c-a;
            float area=Vector3.Cross(ab,ac).magnitude*.5f;
            float density=upright ? 25000 : 96;
            if (!upright)
            {
                float depth=Vector3.Dot((a+b+c)/3-origin,axis);
                if (depth < -10 || depth > 55) return;
                density *= Mathf.Clamp(55f/(1+depth*depth),.18f,4);
            }
            int count = Mathf.Min(5000, Mathf.FloorToInt(area*density+Unit()));
            for(int j=0;j<count;j++)
            {
                float u=Unit(),v=Unit();
                if (u+v>1) { u=1-u; v=1-v; }
                var p=a+ab*u+ac*v;
                if (!upright)
                {
                    var uv=lens.WorldToViewportPoint(p);
                    if (uv.z<.25f || uv.z>25 || uv.x<-.12f || uv.x>1.12f || uv.y<-.12f || uv.y>1.12f) continue;
                }
                // Reservoir sampling prevents dense costumes from starving the face.
                if (++seen<=MaxSamples) surface.Add(p);
                else { int index=(int)(Unit()*seen); if (index<MaxSamples) surface[index]=p; }
            }
        }

        void Dust(float leading,float painted,float progress)
        {
            if (sparks==null) return;
            sparks.Clear();
            float span=high-low, tail=span*.19f;
            float global=Ease(progress*13)*Ease((1-progress)*14);
            for(int i=0;i<surface.Count;i++)
            {
                var p=surface[i];
                float depth=Vector3.Dot(p-origin,axis);
                float u=(depth-leading)/tail;
                float seam=Mathf.Abs(depth-painted)/span;
                if ((u>1.5f || u<-.09f) && seam>.014f) continue;
                float seed=Noise(i+21);
                if (u>.34f+seed*1.16f) continue;
                float flight=Mathf.Max(0,u-.12f); flight*=flight;
                float glow=Mathf.Exp(-Mathf.Abs(u)*23);
                bool edge=seam<.014f;
                float a=edge ? .54f*(1-seam/.014f) : Mathf.Clamp01(1-u)*(.38f+.43f*glow);
                if (upright) a *= edge ? .32f : .58f;
                float size=(upright ? .0075f : Mathf.Max(.011f,depth*.0029f))*(.51f+.96f*seed);
                if (i%17==0) size*=2.6f;
                float angle=Noise(i+867)*Mathf.PI*2+flight*1.8f;
                p+=tail*flight*(new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),Noise(i+441)-.5f)+axis*.76f);
                Color c=edge ? Amber : Color.Lerp(tint,Ivory,glow*.82f);
                if (!sparks.Emit(new AnimeParticle {
                    position=p, color=Alpha(c,a*global), life=1, size=size, endSize=size,
                    shape=i%17==0 ? AnimeParticleShape.SlashCross : AnimeParticleShape.Glow,
                    rotation=angle,age=.01f
                })) break;
            }
            sparks.Upload();
        }

        // Keep x, y and w unchanged. z = +/- (w - k * (height - world.y)).
        // The GPU intersects every triangle with this horizontal world plane.
        // Changing the sign when the plane passes the eye keeps depth monotone.
        void Slice(Camera lens, float cut)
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
            projection.SetRow(2,(projection.GetRow(3)-clip*.52f)*Mathf.Sign(clip.w));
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
            float front=Mathf.LerpUnclamped(low,high,t*1.36f-.09f);
            float ink=front-(high-low)*.235f;
            if (!upright)
            {
                front=Mathf.Lerp(front,far,Ease((t-.84f)/.16f));
                ink=Mathf.Lerp(ink,far,Ease((t-.86f)/.14f));
            }
            Dust(front,ink,t);
            try
            {
                foreach(var r in vista) if(r) r.enabled=false;
                foreach(var r in air) if(r) r.enabled=false;
                lens.cullingMask=mask & ~(1<<FlightLayer);
                lens.clearFlags=CameraClearFlags.SolidColor;
                if (clay!=null && clay.isSupported)
                {
                    Slice(lens,front);
                    lens.RenderWithShader(clay,"");
                    lens.clearFlags=CameraClearFlags.Depth;
                }
                foreach(var r in air) if(r) r.enabled=true;
                if (t>.90f) foreach(var r in vista) if(r) r.enabled=true;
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
            sparks?.Dispose();
            UnityEngine.Object.Destroy(baked);
        }
    }
}
