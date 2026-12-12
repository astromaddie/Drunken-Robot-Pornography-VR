using System;
using UnityEngine;
using System.Runtime.InteropServices;
using System.Collections;

public sealed class FrameVR : MonoBehaviour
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
    LineRenderer beam;
    GameObject hover, down;
    const int Click = 1|32;

    public static void Boot()
    {
        if (instance) return;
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

    // Split the original 1280 x 720 HUD without another camera or texture.
    // Only the centre sight moves with the hand. The four surrounding
    // rectangles share edges with it when looking along the aim ray.
    static Mesh HudMesh(bool sight)
    {
        const float x=26f/1280, y=26f/720;
        Rect[] regions=sight ? new[]{new Rect(.5f-x,.5f-y,2*x,2*y)} : new[]{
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
        gauges=HudMesh(false);
        reticle=Quad("Sight",hud,panel.transform.localScale);
        reticle.GetComponent<MeshFilter>().sharedMesh=HudMesh(true);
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

    static void Poll()
    {
        if(!instance || frame==Time.frameCount) return;
        frame=Time.frameCount;
        if(FrameQuitRequested()!=0) { Application.Quit(); return; }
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
        instance.poseWait=Time.realtimeSinceStartup-beforePose;
        var player=JetPlayerMovement.Singleton;
        playing=player && PlayerCamera.Singleton && PlayerCamera.Singleton.inputEnabled && Time.timeScale>0;
        if(player && player!=body) { body=player; heading=body.curRot; }
        prior=mask;
        mask=FrameRead(out x,out y,out dx,out dy,playing?0:1);
        if((mask & ~prior & 64)!=0) Recenter();
        int status=FrameAim(out hand,out direction,out handUp);
        laser=status==1;
        if(playing)
        {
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

    // A long, thin capsule disappears when viewed along its axis. Give
    // the visible shot a small round head and a short, depth-tested tail.
    // Only the original game object participates in collision detection.
    sealed class Trace
    {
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
        int slot=nextTrace;
        nextTrace=(nextTrace+1)%traces.Length;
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
        t.head.gameObject.SetActive(true);
    }

    void UpdateTraces(Vector3 viewer)
    {
        foreach(var t in traces)
        {
            if(t==null || !t.head.gameObject.activeSelf) continue;
            if(!t.shot || !t.shot.gameObject.activeInHierarchy)
            {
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
        return Input.GetKeyDown(key) || (key==KeyCode.Escape && (mask & ~prior & (2|128|256))!=0);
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

    void DrawScene(Camera world)
    {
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
        try
        {
            world.rect=new Rect(0,0,1,1);
            world.cullingMask=mask & ~(1<<Overlay);
            for(int i=0;i<2;i++)
            {
                Pose p=eyes[i];
                transform.position=rig.position+basis*p.position;
                transform.rotation=basis*p.rotation;
                view.ResetWorldToCameraMatrix();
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
    void LateUpdate()
    {
        Poll();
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
            savedFlags=firstUI.clearFlags;
            savedColor=firstUI.backgroundColor;
            firstUI.clearFlags=CameraClearFlags.Color;
            firstUI.backgroundColor=Color.clear;
        }
    }

    void Render()
    {
        Poll();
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
        panel.renderer.sharedMaterial=playing && world?hud:(world?translucent:opaque);
        bool split=playing && world && firstUI;
        panelFilter.sharedMesh=split?gauges:fullPanel;
        reticle.SetActive(split);
        Quaternion facing=split?eyes[0].rotation:Quaternion.identity;
        Vector3 center=split?(eyes[0].position+eyes[1].position)*.5f:Vector3.zero;
        panel.transform.rotation=facing;
        panel.transform.position=center+facing*Vector3.forward*Depth;
        if(split)
        {
            Vector3 target=hand+direction*15;
            Quaternion sight=laser?Quaternion.LookRotation(target-center):facing;
            reticle.transform.rotation=sight;
            reticle.transform.position=center+sight*Vector3.forward*Depth;
        }
        dot.SetActive(!playing);
        dot.transform.position=new Vector3((uv.x-.5f)*Width,(uv.y-.5f)*Height,Depth-.012f);
        beam.enabled=laser;
        if(laser) { beam.SetPosition(0,hand); beam.SetPosition(1,dot.transform.position); }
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
        Submit();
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

    void Submit()
    {
        // Unity recreates the D3D resources when the game applies its
        // saved screen mode after the startup scene.
        for(int i=0;i<2;i++)
        {
            IntPtr next=targets[i].GetNativeTexturePtr();
            if(next==bound[i] && next!=IntPtr.Zero) continue;
            if(next==IntPtr.Zero || SetEye(i,next,1)==0) return;
            bound[i]=next;
        }
        UnityRenderEvent(1);
    }

    void OnApplicationQuit() { ClearHistory(); UnityRenderEvent(3); }
}
