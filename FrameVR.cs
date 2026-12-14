using System;
using UnityEngine;
using System.Runtime.InteropServices;
using System.Collections;

public sealed partial class FrameVR : MonoBehaviour
{
    const string Lib = "DRPBridge";
    const CallingConvention C = CallingConvention.Cdecl;
    const int Size = 1728, Overlay = 31;
    const float Width = 2.8f, Height = Width * 9/16, Depth = 1.55f;
    [StructLayout(LayoutKind.Sequential)]
    struct Pose { public Quaternion rotation; public Vector3 position; }
    [DllImport(Lib, CallingConvention=C)] static extern void StartVR();
    [DllImport(Lib, CallingConvention=C)] static extern int Ready();
    [DllImport(Lib, CallingConvention=C)] static extern void ReadEye(int index, int i, out Pose pose, out Matrix4x4 projection, float near, float far);
    [DllImport(Lib, CallingConvention=C)] static extern int SetEye(int i, IntPtr texture, float scale);
    [DllImport(Lib, CallingConvention=C)] static extern void UnityRenderEvent(int id);
    [DllImport(Lib, CallingConvention=C)] static extern void Recenter();
    [DllImport(Lib, CallingConvention=C)] static extern int FrameRead(out float x,out float y,out float dx,out float dy,int menu);
    [DllImport(Lib, CallingConvention=C)] static extern int FrameAim(out Vector3 p,out Vector3 d,out Vector3 up);
    [DllImport(Lib, CallingConvention=C)] static extern int FrameQuitRequested();

    static FrameVR instance;
    static int mask, prior, frame = -1;
    static float x,y,dx,dy;
    static Vector2 uv = new Vector2(.5f,.5f);
    static Vector3 hand, direction, handUp;
    static bool laser, playing, turnReady = true;
    static float heading;
    static JetPlayerMovement body;
    static Quaternion aim;
    static Vector3 rest, restDir;
    static bool stick, pending;
    static readonly Pose[] eyes = new Pose[2];
    static readonly Matrix4x4[] projections = new Matrix4x4[2];
    RenderTexture[] targets = new RenderTexture[2];
    IntPtr[] bound = new IntPtr[2];
    RenderTexture ui;
    Material translucent, opaque, hud;
    Camera view;
    GameObject panel, dot, reticle;
    MeshFilter panelFilter;
    Mesh fullPanel, gauges;
    Material panelMaterial;
    LineRenderer beam;
    GameObject hover, down;
    const int Click = 1|32;

    public static void Boot()
    {
        if (instance) return;
#if DRP_SINGLE_PASS
        StereoStatus();
#endif
        StartVR();
        if (Ready()==0) return;
        var root = new GameObject("DRP VR");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<FrameVR>();
    }

    static RenderTexture Target(int w,int h)
    {
        var rt = new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);
        rt.Create();
        return rt;
    }

    GameObject Quad(string label, Material mat, Vector3 size)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
        obj.name = label;
        DontDestroyOnLoad(obj);
        obj.layer = Overlay;
        obj.collider.enabled = false;
        obj.renderer.sharedMaterial = mat;
        obj.transform.localScale = size;
        return obj;
    }

    // Keep the gauges but omit the 52 px square containing the flat sight.
    static Mesh HudMesh()
    {
        const float x=26f/1280, y=26f/720;
        Rect[] regions={
            new Rect(0,0,1,.5f-y), new Rect(0,.5f+y,1,.5f-y),
            new Rect(0,.5f-y,.5f-x,2*y), new Rect(.5f+x,.5f-y,.5f-x,2*y)};
        var points=new Vector3[4*regions.Length];
        var uv=new Vector2[points.Length];
        var colors=new Color[points.Length];
        var indices=new int[6*regions.Length];
        for(int i=0;i<regions.Length;i++)
        {
            Rect r=regions[i];
            int j=4*i;
            uv[j]=new Vector2(r.xMin,r.yMin);
            uv[j+1]=new Vector2(r.xMin,r.yMax);
            uv[j+2]=new Vector2(r.xMax,r.yMax);
            uv[j+3]=new Vector2(r.xMax,r.yMin);
            for(int k=j;k<j+4;k++)
            {
                points[k]=new Vector3(uv[k].x-.5f,uv[k].y-.5f,0);
                colors[k]=Color.white;
            }
            int n=6*i;
            indices[n]=indices[n+3]=j;
            indices[n+1]=j+1;
            indices[n+2]=indices[n+4]=j+2;
            indices[n+5]=j+3;
        }
        return new Mesh {vertices=points,uv=uv,colors=colors,triangles=indices};
    }

    IEnumerator Start()
    {
        QualitySettings.SetQualityLevel(0);
        QualitySettings.masterTextureLimit = 0;
        QualitySettings.pixelLightCount = 0;
        QualitySettings.shadowDistance = 0;
        QualitySettings.antiAliasing = 0;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        for(int i=0;i<2;i++)
        {
            targets[i]=Target(Size,Size);

        }
        ui=Target(1280,720);
        var surface=translucent=new Material(Shader.Find("Unlit/Transparent"));
        // Some DRP HUD shaders only write RGB. The UI target already
        // contains their blended colour, including pixels with zero alpha.
        hud=new Material(Shader.Find("Particles/Alpha Blended Premultiply"));
        hud.mainTexture=ui;
        var fill=Shader.Find("Unlit/Texture");
        opaque=fill ? new Material(fill) : surface;
        opaque.mainTexture=ui;
        surface.mainTexture=ui;
        panel=Quad("Menu",surface,new Vector3(Width,Height,1));
        panelFilter=panel.GetComponent<MeshFilter>();
        fullPanel=panelFilter.mesh;
        gauges=HudMesh();
        var ring=new Material(Shader.Find("Sprites/Default"));
        ring.mainTexture=SightTexture();
        ring.renderQueue=3998;
        reticle=Quad("Sight",ring,Vector3.one);
        reticle.SetActive(false);
        fullPanel.colors=new Color[]{Color.white,Color.white,Color.white,Color.white};
        panel.transform.position=Vector3.forward*Depth;
        var ink=new Material(Shader.Find("Sprites/Default"));
        ink.color=new Color(.05f,.95f,1);
        ink.renderQueue=3999;
        dot=Quad("Pointer",ink,Vector3.one*.022f);
        beam=dot.AddComponent<LineRenderer>();
        beam.sharedMaterial=ink;
        beam.SetVertexCount(2);
        beam.SetWidth(.002f,.003f);
        beam.useWorldSpace=true;
        view=gameObject.AddComponent<Camera>();
        view.enabled=false;
        Debug.Log("DRPVR ready "+surface.shader+" "+ink.shader);
        var wait=new WaitForEndOfFrame();
        while(true)
        {
            yield return wait;
            Render();
        }
    }

    int poseFrame=-1;
    bool submitted, boundBeforeDraw;

    void FinishSubmit()
    {
        if(!submitted) return;
        // Unity 4 synchronizes its graphics queue on a native texture query.
        targets[0].GetNativeTexturePtr();
        submitted=false;
    }

    void ReadPose()
    {
        if(poseFrame==frame) return;
        FinishSubmit();
        poseFrame=frame;
        float beforePose=Time.realtimeSinceStartup;
        for(int i=0;i<2;i++)
        {
            Pose p;
            Matrix4x4 projection;
            ReadEye(frame,i,out p,out projection,.035f,3000);
            p.position.z=-p.position.z;
            p.rotation.x=-p.rotation.x;
            p.rotation.y=-p.rotation.y;
            eyes[i]=p;
            projections[i]=projection.transpose;
        }
        poseWait=Time.realtimeSinceStartup-beforePose;
    }

    static void Poll()
    {
        if(!instance || frame==Time.frameCount) return;
        frame=Time.frameCount;
        if(FrameQuitRequested()!=0) { Application.Quit(); return; }
        var player=JetPlayerMovement.Singleton;
        playing=player && PlayerCamera.Singleton && PlayerCamera.Singleton.inputEnabled && Time.timeScale>0;
        // During tracked play the simulation can run while the graphics
        // thread submits the previous pair. Head aim needs the pose now.
        if(!playing || player!=body) instance.ReadPose();
        if(player && player!=body) { body=player; heading=body.curRot; }
        prior=mask;
        mask=FrameRead(out x,out y,out dx,out dy,playing?0:1);
        if((mask & ~prior & 64)!=0) { Recenter(); instance.ReadPose(); }
        int status=FrameAim(out hand,out direction,out handUp);
        laser=status==1;
        if(playing)
        {
            if(!laser) instance.ReadPose();
            if(Mathf.Abs(dx)<.3f) turnReady=true;
            if(turnReady && Mathf.Abs(dx)>.7f) { heading+=Mathf.Sign(dx)*30; turnReady=false; }
            aim=Quaternion.Euler(0,heading,0)*(laser ? Quaternion.LookRotation(direction,handUp) : eyes[0].rotation);
            return;
        }
        if(status==2) stick=pending=true;
        if(laser && pending) { rest=hand; restDir=direction; pending=false; }
        if(laser && stick)
        {
            if(Vector3.Dot(restDir,direction)>.9945f && (rest-hand).sqrMagnitude<.0064f) laser=false;
            else stick=false;
        }
        if(laser && direction.z>.01f && hand.z<Depth-.03f)
        {
            Vector3 hit=hand+direction*((Depth-hand.z)/direction.z);
            Vector2 pos=new Vector2(.5f+hit.x/Width,.5f+hit.y/Height);
            if(pos.x>=0 && pos.x<=1 && pos.y>=0 && pos.y<=1) { uv=pos; return; }
        }
        if(status==1 && !stick) mask&=~32;
        laser=false;
        uv+=new Vector2(dx,dy*16/9)*Mathf.Min(.05f,Time.unscaledDeltaTime)*.6f;
        uv.x=Mathf.Clamp01(uv.x);
        uv.y=Mathf.Clamp01(uv.y);
    }

    // The game uses the player camera forward vector for aiming. The VR
    // cameras below use the headset independently of this transform.
    public static void AimPlayer()
    {
        Poll();
        if(!playing || !body) return;
        body.curRot=aim.eulerAngles.y;
        body.transform.rotation=Quaternion.Euler(0,body.curRot,0);
        var camera=JetPlayerCamera.Singleton;
        if(camera)
        {
            camera.curRot=new Vector3(Mathf.DeltaAngle(0,aim.eulerAngles.x),0,0);
            camera.transform.rotation=aim;
        }
    }

    // DRP's gunStartPoint is camera-relative even when the model moves.
    // Anchor the tip to the same point used at spawn. The original model
    // measures about 32 cm from the controller pivot to the tip.
    const float GripToTip=.32f;
    static bool TrackedTip(out Vector3 tip)
    {
        tip=Vector3.zero;
        var camera=JetPlayerCamera.Singleton;
        if(!playing || !laser || !camera) return false;
        tip=camera.transform.position+Quaternion.Euler(0,heading,0)*hand+
            aim*Vector3.forward*GripToTip;
        return true;
    }

    static bool PlaceGun(out Transform root,out Vector3 pos,out Quaternion rot)
    {
        root=null;
        pos=Vector3.zero;
        rot=Quaternion.identity;
        Vector3 tip;
        var gun=JetPlayerGunMovement.Singleton;
        var player=JetPlayer.Singleton;
        if(!TrackedTip(out tip) || !gun || !player || !player.gunTip) return false;
        root=gun.transform;
        if(!player.gunTip.IsChildOf(root)) return false;
        pos=root.localPosition;
        rot=root.localRotation;
        root.rotation=aim;
        root.position+=tip-player.gunTip.position;
        return true;
    }

    public static void SpawnEffect(GameObject effect)
    {
        // Older patched game assemblies call this hook. Keep the original effect.
    }

    public static Vector3 ShotOrigin(Transform tip)
    {
        Vector3 tracked;
        return TrackedTip(out tracked) ? tracked : tip.position;
    }

    public static Vector3 PhoenixOrigin(Camera camera,Vector3 viewport)
    {
        var player=JetPlayer.Singleton;
        return playing && laser && player && player.gunTip ? ShotOrigin(player.gunTip) : camera.ViewportToWorldPoint(viewport);
    }

    static Texture2D SightTexture()
    {
        // An outlined ring keeps the centre clear on bright and dark targets.
        var tex=new Texture2D(64,64,TextureFormat.RGBA32,true);
        tex.wrapMode=TextureWrapMode.Clamp;
        tex.filterMode=FilterMode.Trilinear;
        for(int y=0;y<64;y++)
        for(int x=0;x<64;x++)
        {
            float edge=Mathf.Abs(new Vector2(x-31.5f,y-31.5f).magnitude-21);
            Color c=Color.Lerp(Color.white,new Color(.06f,.035f,.1f),edge-3);
            c.a=Mathf.Clamp01(8-edge);
            tex.SetPixel(x,y,c);
        }
        tex.Apply(true,true);
        return tex;
    }

    // PlayerBulletBase.HandleCollision also stops on plain scenery
    // colliders, where it spawns sparks instead of applying damage.
    static bool StopsShot(Collider c)
    {
        return c && !c.CompareTag("Player") && !c.GetComponent<PlayerBulletIgnoreHit>();
    }

    static readonly System.Reflection.FieldInfo shieldStatus=typeof(JetPlayer).GetField(
        "shieldStatus",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
    int shotLayer=-1, shotMask;
    float SightDistance(Ray ray,JetPlayer player)
    {
        const float limit=500;
        RaycastHit hit;
        // Phoenix uses an unfiltered ray instead of projectile collisions.
        if(player && shieldStatus!=null && (int)shieldStatus.GetValue(player)==3)
            return Physics.Raycast(ray,out hit,limit)?hit.distance:limit;
        int layer=player && player.bulletPrefab?player.bulletPrefab.gameObject.layer:0;
        if(layer!=shotLayer)
        {
            shotLayer=layer;
            shotMask=0;
            for(int i=0;i<32;i++)
                if(!Physics.GetIgnoreLayerCollision(layer,i)) shotMask|=1<<i;
        }
        if(!Physics.Raycast(ray,out hit,limit,shotMask)) return limit;
        if(StopsShot(hit.collider)) return hit.distance;
        // Unity 4 only supplies RaycastNonAlloc for 2D. Use the array
        // query only if something transparent to shots blocks the first hit.
        float nearest=limit;
        foreach(var h in Physics.RaycastAll(ray,limit,shotMask))
            if(h.distance<nearest && StopsShot(h.collider)) nearest=h.distance;
        return nearest;
    }

    void PlaceSight(Camera world,Vector3 center)
    {
        var player=JetPlayer.Singleton;
        Vector3 origin;
        if(!TrackedTip(out origin))
            origin=player && player.gunTip?player.gunTip.position:world.transform.position;
        Ray ray=new Ray(origin,aim*Vector3.forward);
        Vector3 hit=ray.GetPoint(SightDistance(ray,player));
        // The final stereo cameras operate in tracking space. Keep the
        // hit's full 3D position through both asymmetric projections.
        Vector3 local=Quaternion.Inverse(Quaternion.Euler(0,heading,0))*(hit-world.transform.position);
        Vector3 delta=local-center;
        float distance=delta.magnitude;
        if(distance<.001f) { reticle.SetActive(false); return; }
        reticle.transform.position=local;
        reticle.transform.rotation=Quaternion.LookRotation(delta);
        float angle=Mathf.Clamp(.10f/distance+.009f,.009f,.032f);
        reticle.transform.localScale=Vector3.one*(angle*distance);
    }

    // A long, thin capsule disappears when viewed along its axis. Give
    // the visible shot a small round head and a short, depth-tested tail.
    // Only the original game object participates in collision detection.
    sealed class Trace
    {
        public bool active;
        public Transform head, shot;
        public LineRenderer tail;
        public Vector3 origin, forward;
    }
    readonly Trace[] traces=new Trace[48];
    int nextTrace;
    Material tracerInk, tracerHead;

    // A dark edge keeps the bright core visible against the white hit flash.
    static Texture2D ShotDisc()
    {
        var disc=new Texture2D(32,32,TextureFormat.RGBA32,true);
        disc.wrapMode=TextureWrapMode.Clamp;
        for(int y=0;y<32;y++)
        for(int x=0;x<32;x++)
        {
            float r=new Vector2(x-15.5f,y-15.5f).magnitude;
            Color c=Color.Lerp(new Color(1,1,.86f),new Color(1,.65f,.02f),r/9);
            c=Color.Lerp(c,new Color(.18f,.045f,.01f),r-10);
            c.a=Mathf.Clamp01(15-r);
            disc.SetPixel(x,y,c);
        }
        disc.Apply(true,true);
        return disc;
    }

    public static void ShowShot(PlayerBulletBase bullet)
    {
        if(instance && playing) instance.StartTrace(bullet);
    }

    void StartTrace(PlayerBulletBase bullet)
    {
        // Reuse an idle tracer before allocating another Unity renderer.
        int slot=0;
        while(slot<traces.Length && traces[slot]!=null && traces[slot].active) slot++;
        if(slot==traces.Length) slot=nextTrace;
        nextTrace=(slot+1)%traces.Length;
        Trace t=traces[slot];
        if(t==null)
        {
            if(!tracerInk)
            {
                tracerInk=new Material(Shader.Find("Sprites/Default"));
                tracerInk.color=new Color(1,.85f,.32f,1);
                tracerHead=new Material(tracerInk.shader);
                tracerHead.mainTexture=ShotDisc();
            }
            var o=GameObject.CreatePrimitive(PrimitiveType.Quad);
            o.name="VR shot";
            o.collider.enabled=false;
            Destroy(o.collider);
            DontDestroyOnLoad(o);
            o.renderer.sharedMaterial=tracerHead;
            t=traces[slot]=new Trace();
            t.head=o.transform;
            t.tail=o.AddComponent<LineRenderer>();
            t.tail.sharedMaterial=tracerInk;
            t.tail.useWorldSpace=true;
            t.tail.SetVertexCount(2);
            t.tail.SetColors(new Color(1,.45f,.1f,0),Color.white);
        }
        t.shot=bullet.transform;
        t.origin=t.shot.position;
        t.forward=bullet.direction.normalized;
        t.active=true;
        t.head.gameObject.SetActive(true);
    }

    void UpdateTraces(Vector3 viewer)
    {
        foreach(var t in traces)
        {
            if(t==null || !t.active) continue;
            if(!t.shot || !t.shot.gameObject.activeInHierarchy)
            {
                t.active=false;
                t.head.gameObject.SetActive(false);
                continue;
            }
            Vector3 at=t.shot.position;
            Vector3 offset=at-viewer;
            float width=Mathf.Clamp(offset.magnitude*.012f,.05f,.64f);
            if(offset.sqrMagnitude>.00001f) t.head.rotation=Quaternion.LookRotation(offset);
            t.head.position=at;
            t.head.localScale=Vector3.one*width;
            float length=Mathf.Min(3.2f,Vector3.Distance(at,t.origin));
            t.tail.enabled=length>.001f;
            t.tail.SetWidth(width*.15f,width*.75f);
            t.tail.SetPosition(0,at-length*t.forward);
            t.tail.SetPosition(1,at);
        }
    }

    public static void Controls(GameInput input)
    {
        Poll();
        if(!instance) return;
        Vector3 move=Quaternion.Euler(0,heading+eyes[0].rotation.eulerAngles.y-aim.eulerAngles.y,0)*new Vector3(x,0,y);
        input.horizontalAxis=playing?move.x:x;
        input.verticalAxis=playing?move.z:y;
        input.firePressed=(mask&32)!=0;
        input.jumpPressed=(mask&17)!=0;
    }

    public static Vector3 get_mousePosition()
    {
        Poll();
        return instance ? new Vector3(uv.x*Screen.width,uv.y*Screen.height,0) : Input.mousePosition;
    }
    public static bool ActionDown(string action)
    {
        Poll();
        return cInput.GetKeyDown(action) ||
            (action=="Deploy Powerup" && (mask & ~prior & 4)!=0) ||
            (action=="Gargle" && (mask & ~prior & 8)!=0);
    }

    public static bool GetKeyDown(KeyCode key)
    {
        Poll();
        int pressed=mask & ~prior;
        return Input.GetKeyDown(key) ||
            (key==KeyCode.Joystick1Button7 && (pressed&128)!=0) ||
            (key==KeyCode.Joystick1Button6 && playing && (pressed&256)!=0) ||
            (key==KeyCode.Escape && !playing && (pressed&(2|256))!=0);
    }
    public static bool GetMouseButtonDown(int i) { Poll(); return Input.GetMouseButtonDown(i) || (i==0 && (mask&Click)!=0 && (prior&Click)==0); }
    public static bool GetMouseButtonUp(int i) { Poll(); return Input.GetMouseButtonUp(i) || (i==0 && (mask&Click)==0 && (prior&Click)!=0); }
    public static bool GetMouseButton(int i) { Poll(); return Input.GetMouseButton(i) || (i==0 && (mask&Click)!=0); }

    void Update() { Poll(); }

    void Pointer(Camera[] cameras)
    {
        GameObject hit=null;
        float depth=float.MinValue;
        foreach(Camera c in cameras)
        {
            if(!c || c.targetTexture || c.depth<depth || !c.orthographic) continue;
            RaycastHit h;
            Ray ray=c.ViewportPointToRay(new Vector3(uv.x,uv.y,0));
            if(Physics.Raycast(ray,out h,c.farClipPlane-c.nearClipPlane,c.cullingMask))
            {
                hit=h.collider.gameObject;
                var button=hit.GetComponentInParent<TitleScreenButton>();
                if(button) hit=button.gameObject;
                depth=c.depth;
            }
        }
        if(hit!=hover)
        {
            if(hover) hover.SendMessage("OnMouseExit",SendMessageOptions.DontRequireReceiver);
            hover=hit;
            if(hit) hit.SendMessage("OnMouseEnter",SendMessageOptions.DontRequireReceiver);
        }
        if(GetMouseButtonDown(0))
        {
            down=hit;
            Debug.Log("DRPVR click "+uv+" "+hit);
            if(hit) hit.SendMessage("OnMouseDown",SendMessageOptions.DontRequireReceiver);
        }
        if(GetMouseButtonUp(0) && down)
        {
            down.SendMessage("OnMouseUp",SendMessageOptions.DontRequireReceiver);
            if(down && down==hit) down.SendMessage("OnMouseUpAsButton",SendMessageOptions.DontRequireReceiver);
            down=null;
        }
    }

    // Unity's Camera.CopyFrom doesn't include OnRenderImage components.
    // Render the scene through its own camera, with a per-eye view matrix
    // so the camera's children (including the gun) stay in world space.
    static readonly System.Reflection.FieldInfo history=typeof(MotionBlur).GetField(
        "accumTexture",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
    MotionBlur blur;
    RenderTexture rightHistory;
    Camera sceneCamera;
    void ClearHistory()
    {
        if(rightHistory) Destroy(rightHistory);
        rightHistory=null;
    }

    // The camera updates damageAmount even with the vignette disabled.
    // Avoid two full-resolution blits while the overlay is transparent.
    Vignette sleepingOverlay;
    void UpdateDamageOverlay(Camera world)
    {
        var camera=JetPlayerCamera.Singleton;
        var overlay=camera && camera.gameObject==world.gameObject?camera.damageOverlay:null;
        if(sleepingOverlay && (sleepingOverlay!=overlay || sleepingOverlay.intensity!=0))
        {
            sleepingOverlay.enabled=true;
            sleepingOverlay=null;
        }
        if(overlay && overlay.enabled && overlay.intensity==0)
        {
            overlay.enabled=false;
            sleepingOverlay=overlay;
        }
    }

    void DrawScene(Camera world)
    {
        UpdateDamageOverlay(world);
        if(sceneCamera!=world)
        {
            ClearHistory();
            sceneCamera=world;
            blur=world.GetComponent<MotionBlur>();
        }
        if(!blur || !blur.enabled) ClearHistory();
        Transform rig=world.transform;
        Quaternion basis=body?Quaternion.Euler(0,heading,0):rig.rotation;
        var rect=world.rect;
        int mask=world.cullingMask;
        bool redraw=world.clearFlags==CameraClearFlags.Color || world.clearFlags==CameraClearFlags.Skybox;
        try
        {
            world.rect=new Rect(0,0,1,1);
            world.cullingMask=mask & ~(1<<Overlay);
#if DRP_SINGLE_PASS
            if(DrawStereo(world,basis)) return;
#endif
            for(int i=0;i<2;i++)
            {
                Pose p=eyes[i];
                transform.position=rig.position+basis*p.position;
                transform.rotation=basis*p.rotation;
                view.ResetWorldToCameraMatrix();
                if(redraw) targets[i].DiscardContents();
                world.targetTexture=targets[i];
                world.worldToCameraMatrix=view.worldToCameraMatrix;
                world.projectionMatrix=projections[i];
                // The boost effect accumulates previous frames. Keeping one
                // history for both eyes would mix their parallax.
                if(i==1 && blur && blur.enabled && history!=null)
                {
                    var left=history.GetValue(blur);
                    history.SetValue(blur,rightHistory);
                    try { world.Render(); }
                    finally
                    {
                        rightHistory=(RenderTexture)history.GetValue(blur);
                        history.SetValue(blur,left);
                    }
                }
                else world.Render();
            }
        }
        finally
        {
            world.targetTexture=null;
            world.rect=rect;
            world.cullingMask=mask;
            world.ResetWorldToCameraMatrix();
            world.ResetProjectionMatrix();
        }
    }

    Camera[] sources;
    Camera firstUI;
    CameraClearFlags savedFlags;
    Color savedColor;
    JetPlayerMovement checkedArena;
    void CheckExplosionRings()
    {
        if(!playing || !body || checkedArena==body) return;
        checkedArena=body;
        // On the Frame the BASE pass fails and the fallback renders the
        // entire distortion mesh as a dark sheet. Filter the prefab and
        // loaded instances once per arena, leaving the visible rings alone.
        foreach(Renderer r in Resources.FindObjectsOfTypeAll(typeof(Renderer)))
        {
            if(r.name!="DistortionRing") continue;
            Material m=r.sharedMaterial;
            if(m && m.shader && m.shader.name=="Custom/Distortion_VertexFade")
                r.enabled=false;
        }
    }

    void LateUpdate()
    {
        Poll();
        // Querying the first eye also drains the previous plugin event.
        // Do this before Unity starts the HUD pass, not after drawing both eyes.
        if(playing) boundBeforeDraw=BindEyes();
        CheckExplosionRings();
        int count=Camera.allCamerasCount;
        if(sources==null || sources.Length!=count) sources=new Camera[count];
        Camera.GetAllCameras(sources);
        if(!playing) Pointer(sources);
        firstUI=null;
        foreach(Camera c in sources)
        {
            if(c.targetTexture) continue;
            if(!c.orthographic) { c.enabled=false; continue; }
            if(!firstUI || c.depth<firstUI.depth) firstUI=c;
            c.targetTexture=ui;
        }
        if(firstUI)
        {
            ui.DiscardContents();
            savedFlags=firstUI.clearFlags;
            savedColor=firstUI.backgroundColor;
            firstUI.clearFlags=CameraClearFlags.Color;
            firstUI.backgroundColor=Color.clear;
        }
    }

    void Render()
    {
        Poll();
        ReadPose();
        Camera[] cameras=sources ?? Camera.allCameras;
        Camera world=null;
        if(firstUI)
        {
            firstUI.clearFlags=savedFlags;
            firstUI.backgroundColor=savedColor;
        }
        foreach(Camera c in cameras)
        {
            if(!c) continue;
            if(c.targetTexture==ui) c.targetTexture=null;
            if(c.targetTexture) continue;
            if(frame%300==0) Debug.Log("DRPVR "+frame+" "+Application.loadedLevelName+" "+playing+" "+c.name+" "+c.orthographic+" "+c.depth+" "+c.cullingMask+" "+c.transform.position+" "+c.transform.eulerAngles);
            if(c.orthographic) continue;
            c.enabled=true;
            if(!world || c.depth<world.depth) world=c;
        }
        panel.SetActive(firstUI!=null);
        bool split=playing && world;
        Material nextMaterial=split?hud:(world?translucent:opaque);
        if(nextMaterial!=panelMaterial)
        {
            panelMaterial=nextMaterial;
            panel.renderer.sharedMaterial=nextMaterial;
            panelFilter.sharedMesh=split?gauges:fullPanel;
        }
        Quaternion facing=split?eyes[0].rotation:Quaternion.identity;
        Vector3 center=split?(eyes[0].position+eyes[1].position)*.5f:Vector3.zero;
        panel.transform.rotation=facing;
        panel.transform.position=center+facing*Vector3.forward*Depth;
        reticle.SetActive(split);
        if(split) PlaceSight(world,center);
        dot.SetActive(!playing);
        if(!playing)
        {
            dot.transform.position=new Vector3((uv.x-.5f)*Width,(uv.y-.5f)*Height,Depth-.012f);
            beam.enabled=laser;
            if(laser) { beam.SetPosition(0,hand); beam.SetPosition(1,dot.transform.position); }
        }
        if(world) UpdateTraces(world.transform.position);
        Transform root;
        Vector3 savedPosition;
        Quaternion savedRotation;
        bool held=PlaceGun(out root,out savedPosition,out savedRotation);
        // When the game returns control to the menu it also reattaches
        // the animated gun to its camera. Hide it only for the stereo pass.
        var gun=JetPlayerGunMovement.Singleton;
        try
        {
            if(!playing && gun) HideGun(gun);
            DrawEyes(world);
        }
        finally
        {
            for(int i=0;i<hiddenCount;i++)
                if(hidden[i]) hidden[i].enabled=true;
            hiddenCount=0;
            if(held && root)
            {
                root.localPosition=savedPosition;
                root.localRotation=savedRotation;
            }
        }
        float overlayEnd=Time.realtimeSinceStartup;
        if(playing ? boundBeforeDraw : BindEyes()) Submit();
        RecordTiming(overlayEnd,held);
    }

    JetPlayerGunMovement cachedGun;
    Renderer[] gunParts, hidden;
    int hiddenCount;
    void HideGun(JetPlayerGunMovement gun)
    {
        if(cachedGun!=gun)
        {
            cachedGun=gun;
            gunParts=gun.GetComponentsInChildren<Renderer>(true);
            hidden=new Renderer[gunParts.Length];
        }
        foreach(var part in gunParts)
        {
            if(!part || !part.enabled) continue;
            hidden[hiddenCount++]=part;
            part.enabled=false;
        }
    }

    void DrawEyes(Camera world)
    {
        drawStart=Time.realtimeSinceStartup;
        if(world) DrawScene(world);
        drawEnd=Time.realtimeSinceStartup;
        if(world && !firstUI) return;
        for(int i=0;i<2;i++)
        {
            Pose p=eyes[i];
            view.targetTexture=targets[i];
            view.cullingMask=1<<Overlay;
            view.clearFlags=world?CameraClearFlags.Depth:CameraClearFlags.Color;
            view.backgroundColor=Color.black;
            transform.position=p.position;
            transform.rotation=p.rotation;
            view.ResetWorldToCameraMatrix();
            view.projectionMatrix=projections[i];
            view.Render();
        }
    }

    // Wall time on the Unity thread. A graphics driver stall may land
    // in any of these calls, so these aren't GPU timestamps.
    float previous, poseWait, drawStart, drawEnd, total, wait, scene, overlay, submit, worst;
    int samples, late, slow, trackedGun;
    bool wasPlaying;
    void RecordTiming(float overlayEnd,bool held)
    {
        float now=Time.realtimeSinceStartup;
        if(previous==0) { previous=now; return; }
        float dt=now-previous;
        previous=now;
        if(samples>0 && wasPlaying!=playing) ReportTiming();
        wasPlaying=playing;
        total+=dt;
        wait+=poseWait;
        scene+=drawEnd-drawStart;
        overlay+=overlayEnd-drawEnd;
        submit+=now-overlayEnd;
        worst=Mathf.Max(worst,dt);
        if(dt>1f/72) late++;
        if(dt>1f/40) slow++;
        if(held) trackedGun++;
        if(++samples==120) ReportTiming();
    }

    void ReportTiming()
    {
        float ms=1000f/samples;
        Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "DRPtime frame={0} arena={1} n={2} ms={3:F2} max={4:F2} over13.9={5} over25={6} pose={7:F2} world={8:F2} hud={9:F2} submit={10:F2} held={11}",
            frame,wasPlaying,samples,total*ms,worst*1000,late,slow,wait*ms,scene*ms,overlay*ms,submit*ms,trackedGun));
        samples=late=slow=trackedGun=0;
        total=wait=scene=overlay=submit=worst=0;
    }

    bool BindEyes()
    {
        // Applying a saved screen mode can recreate the D3D resources.
        for(int i=0;i<2;i++)
        {
            IntPtr next=targets[i].GetNativeTexturePtr();
            submitted=false;
            if(next==IntPtr.Zero) return false;
            if(next==bound[i]) continue;
            if(SetEye(i,next,1)==0) return false;
            bound[i]=next;
        }
        return true;
    }

    void Submit()
    {
#if DRP_SINGLE_PASS
        // Route packed frames through a render-thread validity check. Ordinary
        // renders and menus continue to submit directly to the bridge.
        GL.IssuePluginEvent(packedFrame==frame ? 2403 : 1);
#else
        GL.IssuePluginEvent(1);
#endif
        submitted=true;
        if(!playing) FinishSubmit();
    }

    void OnApplicationQuit()
    {
        StopAllCoroutines();
        FinishSubmit();
        if(view) view.targetTexture=null;
        RenderTexture.active=null;
        ClearHistory();
        UnityRenderEvent(3);
    }
}
