using System;
using UnityEngine;
using static UnityEngine.Object;

namespace DollFight
{
    // A second camera visits the real architecture without resetting an in-progress
    // match. Only the current set and the outgoing colour buffer are retained.
    internal sealed class StageVisit : IDisposable
    {
        const int Layer=29;
        readonly Camera camera;
        readonly RenderTexture[] views=new RenderTexture[2];
        RenderTexture defocus;
        DuelArenaScenery scene;
        int current=-1, slot;
        float elapsed;
        public Texture View => views[slot];
        public Texture Outgoing => views[1-slot];
        public Texture Defocus => defocus;
        public StageVisit(Transform parent)
        {
            var obj=new GameObject("Map scouting camera");
            obj.transform.SetParent(parent,false);
            camera=obj.AddComponent<Camera>();
            camera.enabled=false;
            camera.cameraType=CameraType.Preview;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.06f,.12f,.17f);
            camera.cullingMask=1<<Layer;
            camera.nearClipPlane=.075f;
            camera.farClipPlane=200;
            camera.aspect=16f/9;
            int w=Mathf.Clamp(Screen.width,1152,1920);
            for(int i=0;i<views.Length;i++)
                views[i]=new RenderTexture(w,w*9/16,24) {name="Scouting view "+i,antiAliasing=2};
            defocus=new RenderTexture(92,52,0) {filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
        }
        public void Paint(int index,float offset,float dt,bool behind)
        {
            if (current!=index)
            {
                if(scene!=null) Destroy(scene.gameObject);
                scene=new GameObject("Arena maquette"){layer=Layer}.AddComponent<DuelArenaScenery>();
                scene.transform.SetParent(camera.transform.parent,false);
                scene.Build(StageCatalog.All[index].id,false);
                foreach(var node in scene.GetComponentsInChildren<Transform>(true)) node.gameObject.layer=Layer;
                current=index; elapsed=0; slot=1-slot;
            }
            elapsed+=dt;
            // Quarter rate under shallow focus. The maquette never reaches a gameplay camera.
            if (behind && elapsed>.12f && Time.frameCount%4!=0 && defocus.IsCreated()) return;
            float t=Mathf.Sin(elapsed*.35f);
            float pan=offset*14+t*9;
            Vector3 aim; float radius,y;
            switch(index)
            {
                case 0: aim=new Vector3(0,1.24f,3.55f); radius=8.75f; y=2.42f; pan-=11; break;
                case 1: aim=new Vector3(0,1.74f,4.22f); radius=8.1f; y=2.27f; pan+=12; break;
                case 2: aim=new Vector3(0,.82f,1.88f); radius=8.7f; y=2.81f; pan-=13; break;
                // Look toward the village from inside the canopy, as in the match preview.
                case 3: aim=new Vector3(0,1.12f,0); radius=4.12f; y=1.5f; pan=180+offset*14+t*4; break;
                default: aim=new Vector3(.25f,2.64f,2.33f); radius=6.5f; y=2.15f; pan+=6; break;
            }
            radius+=.97f*(1-FoyerArt.Out(elapsed/2.2f));
            var look=scene.transform.rotation;
            var pos=aim+Quaternion.Euler(0,pan,0)*Vector3.back*radius;
            pos.y=y+.17f*t;
            camera.fieldOfView=45.5f+Mathf.Min(1,Mathf.Abs(offset))*5;
            camera.transform.SetPositionAndRotation(look*pos,look*Quaternion.LookRotation(aim-pos));
            scene.gameObject.SetActive(true);
            try
            {
                scene.SampleModel(elapsed);
                camera.targetTexture=views[slot];
                camera.Render();
                if(behind) Blur(views[slot]);
            }
            finally { camera.targetTexture=null; scene.gameObject.SetActive(false); }
        }
        void Blur(RenderTexture source)
        {
            var previous=RenderTexture.active;
            var a=RenderTexture.GetTemporary(736,416,0);
            var b=RenderTexture.GetTemporary(368,208,0);
            var c=RenderTexture.GetTemporary(184,104,0);
            try
            {
                Graphics.Blit(source,a); Graphics.Blit(a,b);
                Graphics.Blit(b,c); Graphics.Blit(c,defocus);
            }
            finally
            {
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(c); RenderTexture.ReleaseTemporary(b); RenderTexture.ReleaseTemporary(a);
            }
        }
        public void Dispose()
        {
            if (camera!=null) Destroy(camera.gameObject);
            if (scene!=null) Destroy(scene.gameObject);
            foreach(var view in views) { view.Release(); Destroy(view); }
            defocus.Release(); Destroy(defocus);
        }
    }
}
