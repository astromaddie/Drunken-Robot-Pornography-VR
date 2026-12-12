#if DRP_SINGLE_PASS
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;

public sealed partial class FrameVR
{
    [StructLayout(LayoutKind.Sequential)]
    struct StereoLens
    {
        public Vector4 left,right,moveLeft,moveRight;
    }

    [DllImport("DRPStereo", CallingConvention=C)]
    static extern int StereoTargets(IntPtr wide,IntPtr left,IntPtr right,ref StereoLens lens);
    [DllImport("DRPStereo", CallingConvention=C)]
    static extern int StereoStatus();

    Camera combined, effectSource;
    RenderTexture wide;
    readonly RenderTexture[] raw=new RenderTexture[2];
    bool stopped, boundStereo;
    int packedFrame=-1;
    delegate void Filter(RenderTexture source,RenderTexture destination);
    struct Effect
    {
        public MonoBehaviour script;
        public Filter render;
    }
    Effect[] filters;
    int filterCount;

    void ReadEffects(Camera source)
    {
        effectSource=source;
        MonoBehaviour[] scripts=source.GetComponents<MonoBehaviour>();
        filters=new Effect[scripts.Length];
        filterCount=0;
        foreach(var script in scripts)
        {
            if(!script) continue;
            var method=script.GetType().GetMethod("OnRenderImage",
                BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,
                new Type[]{typeof(RenderTexture),typeof(RenderTexture)},null);
            if(method==null) continue;
            Debug.Log("Stereo filter "+script.GetType()+" enabled="+script.enabled);
            filters[filterCount++]=new Effect {
                script=script, render=(Filter)Delegate.CreateDelegate(typeof(Filter),script,method)
            };
        }
    }

    // Split the packed geometry before the first filter. The bloom and AA
    // kernels must never sample across the eye boundary.
    void ApplyEffects(int eye)
    {
        int last=filterCount-1;
        while(last>=0 && (!filters[last].script || !filters[last].script.enabled)) --last;
        RenderTexture src=raw[eye];
        if(last<0) { Graphics.Blit(src,targets[eye]); return; }
        for(int i=0;i<=last;i++)
        {
            var effect=filters[i];
            if(!effect.script || !effect.script.enabled) continue;
            var dest=i==last ? targets[eye] : RenderTexture.GetTemporary(Size,Size,0,RenderTextureFormat.ARGB32);
            bool swap=eye==1 && effect.script==blur && history!=null;
            object saved=null;
            if(swap) {
                saved=history.GetValue(blur);
                history.SetValue(blur,rightHistory);
            }
            try { effect.render(src,dest); }
            catch {
                if(i!=last) RenderTexture.ReleaseTemporary(dest);
                throw;
            }
            finally {
                if(swap) {
                    rightHistory=(RenderTexture)history.GetValue(blur);
                    history.SetValue(blur,saved);
                }
                if(src!=raw[eye]) RenderTexture.ReleaseTemporary(src);
            }
            src=dest;
        }
    }

    // The centre camera's projection has zero lens shift. Convert its
    // homogeneous position into eye clip space, then pack into half the width.
    Vector4 ScaleBias(int i,Matrix4x4 p)
    {
        Matrix4x4 e=projections[i];
        return new Vector4(.5f*e.m00/p.m00,e.m11/p.m11,
                           .5f*((i==0?-1:1)-e.m02),e.m12);
    }
    Vector4 EyeOffset(int i,Vector3 center)
    {
        Vector3 delta=Quaternion.Inverse(eyes[0].rotation)*(eyes[i].position-center);
        return new Vector4(-.5f*projections[i].m00*delta.x,projections[i].m11*delta.y,i==0?-1:1,0);
    }

    bool DrawStereo(Camera world,Quaternion basis)
    {
        if(stopped || !playing) return false;
        try { return RenderCombined(world,basis); }
        catch(Exception e) {
            stopped=true;
            Debug.LogWarning("Stereo fallback to separate cameras: "+e.Message);
            return false;
        }
    }

    bool RenderCombined(Camera world,Quaternion basis)
    {
        // BindEyes has already drained the preceding submit. If the GPU
        // path rejected a draw, use the two original cameras from now on.
        if(boundStereo && (StereoStatus()<=0 || !wide.IsCreated() ||
                            !raw[0].IsCreated() || !raw[1].IsCreated())) {
            stopped=true;
            Debug.Log("Stereo fallback to separate cameras");
            return false;
        }
        if(!combined) {
            var root=new GameObject("Stereo scene");
            DontDestroyOnLoad(root);
            combined=root.AddComponent<Camera>();
            combined.enabled=false;
            wide=Target(2*Size,Size);
            raw[0]=Target(Size,Size);
            raw[1]=Target(Size,Size);
        }
        if(world!=effectSource) ReadEffects(world);
        var center=(eyes[0].position+eyes[1].position)*.5f;
        Matrix4x4 p=projections[0];
        p.m02=p.m12=0;
        p.m00=p.m11=.5f;
        if(!boundStereo)
        {
            var lens=new StereoLens { left=ScaleBias(0,p),right=ScaleBias(1,p),
                moveLeft=EyeOffset(0,center),moveRight=EyeOffset(1,center) };
            boundStereo=StereoTargets(wide.GetNativeTexturePtr(),raw[0].GetNativeTexturePtr(),
                                      raw[1].GetNativeTexturePtr(),ref lens)!=0;
            if(!boundStereo) { stopped=true; Debug.Log("Stereo unavailable"); return false; }
        }
        combined.CopyFrom(world);
        combined.enabled=false;
        combined.targetTexture=wide;
        combined.transform.position=world.transform.position+basis*center;
        combined.transform.rotation=basis*eyes[0].rotation;
        combined.ResetWorldToCameraMatrix();
        combined.projectionMatrix=p;
        wide.DiscardContents();
        GL.IssuePluginEvent(2401);
        try { combined.Render(); }
        finally { GL.IssuePluginEvent(2402); }
        var saved=RenderTexture.active;
        try { ApplyEffects(0); ApplyEffects(1); }
        finally { RenderTexture.active=saved; }
        packedFrame=frame;
        return true;
    }
}
#endif
