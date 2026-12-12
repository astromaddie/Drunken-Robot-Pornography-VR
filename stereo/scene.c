// D3D11 plugin for the Unity 4 player. Only instrument the two COM instances
// that Unity hands this plugin. No binary, code page or system DLL edits.
#define COBJMACROS
#include <initguid.h>
#include <d3d11_4.h>
#include <stdio.h>
#include "instanced.h"
#define API __declspec(dllexport)
#define LOG(...) do { FILE *f=fopen("stereo.log","a"); if(f){fprintf(f,__VA_ARGS__);fclose(f);} } while(0)
static ID3D11Device *device;
static ID3D11DeviceContext *context;
static ID3D11DeviceVtbl *dev;
static ID3D11DeviceContextVtbl *ctx;
static ID3D11Device5Vtbl deviceTable;
static ID3D11DeviceContext4Vtbl contextTable;
static const GUID sourceKey={0x96e2260d,0x3810,0x4118,{0xa0,0xdf,0x19,2,0xa3,5,6,7}};
static const GUID variantKey={0xdcb8cc8f,0x3998,0x4ffc,{0x86,5,0xce,0xea,0xe6,6,7,8}};
static StereoLens lens;
static int created, active, draws, misses, pairs, compiled, warnings;
static volatile LONG status;
static ID3D11Texture2D *targets[3], *resolved;
typedef void (__cdecl *SubmitEvent)(int);
static SubmitEvent submit;

static HRESULT STDMETHODCALLTYPE createVS(ID3D11Device *d,const void *code,SIZE_T size,
        ID3D11ClassLinkage *link,ID3D11VertexShader **vs) {
    HRESULT hr=dev->CreateVertexShader(d,code,size,link,vs);
    if(!created++) LOG("First shader %lu bytes\n",size);
    if(SUCCEEDED(hr) && vs && *vs && !link && size<=1048576)
        ID3D11VertexShader_SetPrivateData(*vs,&sourceKey,size,code);
    return hr;
}

static ID3D11VertexShader *variant(ID3D11VertexShader *vs) {
    ID3D11VertexShader *alt=NULL;
    UINT n=sizeof(alt);
    if(SUCCEEDED(ID3D11VertexShader_GetPrivateData(vs,&variantKey,&n,&alt))) return alt;
    n=0;
    ID3D11VertexShader_GetPrivateData(vs,&sourceKey,&n,NULL);
    if(!n || n>1048576) {
        if(warnings++<5) LOG("No bytecode %p\n",vs);
        return NULL;
    }
    Word *code=malloc(n);
    if(!code) return NULL;
    Word *out=NULL;
    if(SUCCEEDED(ID3D11VertexShader_GetPrivateData(vs,&sourceKey,&n,code)))
        out=stereo_shader(code,n,&lens);
    HRESULT hr=out ? dev->CreateVertexShader(device,out,out[6],NULL,&alt) : E_INVALIDARG;
    if(SUCCEEDED(hr) && alt) {
        ID3D11VertexShader_SetPrivateDataInterface(vs,&variantKey,(IUnknown*)alt);
        ++compiled;
    } else if(warnings++<8) {
        LOG("Variant failed %lx source %u output %u\n",(long)hr,n,out?out[6]:0);
#ifdef DRP_TRACE
        FILE *f=fopen("unsupported.bin","wb");
        if(f){fwrite(code,1,n,f);fclose(f);}
#endif
    }
    free(out);
    free(code);
    return alt;
}

// Keep the original shader alive while its variant is bound. A Unity shader
// switch replaces the logical binding. Restore it before returning to Unity.
static ID3D11VertexShader *original,*bound;
static void forget(void) {
    if(original) {
        ID3D11VertexShader_Release(original);
        original=NULL;
    }
    if(bound) {
        ID3D11VertexShader_Release(bound);
        bound=NULL;
    }
}
static void restore(void) {
    if(original && bound) ctx->VSSetShader(context,original,NULL,0);
    forget();
}
static void STDMETHODCALLTYPE bindVS(ID3D11DeviceContext *c,ID3D11VertexShader *vs,
        ID3D11ClassInstance *const *classes,UINT count) {
    if(active && original) forget();
    ctx->VSSetShader(c,vs,classes,count);
}
static int instance(UINT vertices) {
    if(!active) return 0;
    // Unity's deferred lighting and final resolve read an already packed
    // fullscreen texture. Transforming either quad would pack the eyes twice.
    if(vertices==6) {
        ID3D11ShaderResourceView *view=NULL;
        ctx->PSGetShaderResources(context,0,1,&view);
        if(view) {
            ID3D11Resource *r=NULL;
            ID3D11ShaderResourceView_GetResource(view,&r);
            ID3D11ShaderResourceView_Release(view);
            D3D11_RESOURCE_DIMENSION dim;
            ID3D11Resource_GetType(r,&dim);
            D3D11_TEXTURE2D_DESC desc={0};
            if(dim==D3D11_RESOURCE_DIMENSION_TEXTURE2D)
                ID3D11Texture2D_GetDesc((ID3D11Texture2D*)r,&desc);
            if(desc.Width==3456 && desc.Height==1728) {
                ID3D11RenderTargetView *target=NULL;
                ID3D11Resource *resource=NULL;
                ctx->OMGetRenderTargets(context,1,&target,NULL);
                if(target) {
                    ID3D11RenderTargetView_GetResource(target,&resource);
                    ID3D11RenderTargetView_Release(target);
                }
                int final=resource==(ID3D11Resource*)targets[0];
                if(resource) ID3D11Resource_Release(resource);
                if(final && desc.Format==DXGI_FORMAT_R8G8B8A8_TYPELESS && desc.SampleDesc.Count==1 &&
                   !resolved) {
                    resolved=(ID3D11Texture2D*)r;
                    restore();
                    return -1;
                }
                ID3D11Resource_Release(r);
                restore();
                return 0;
            }
            ID3D11Resource_Release(r);
        }
    }
    if(resolved) ++misses;
    ++draws;
    if(!original) {
        ctx->VSGetShader(context,&original,NULL,NULL);
        if(original) bound=variant(original);
        if(bound) ctx->VSSetShader(context,bound,NULL,0);
    }
    if(!bound) ++misses;
    return bound!=NULL;
}
static void STDMETHODCALLTYPE draw(ID3D11DeviceContext *c,UINT n,UINT first) {
    int mode=instance(n);
    if(mode>0) ctx->DrawInstanced(c,n,2,first,0);
    else if(!mode) ctx->Draw(c,n,first);
}
static void STDMETHODCALLTYPE indexed(ID3D11DeviceContext *c,UINT n,UINT first,INT base) {
    int mode=instance(n);
    if(mode>0) ctx->DrawIndexedInstanced(c,n,2,first,base,0);
    else if(!mode) ctx->DrawIndexed(c,n,first,base);
}

static void releaseTargets(void) {
    if(resolved) {
        ID3D11Texture2D_Release(resolved);
        resolved=NULL;
    }
    for(int i=0;i<3;i++) if(targets[i]) {
        ID3D11Texture2D_Release(targets[i]);
        targets[i]=NULL;
    }
}
API int StereoTargets(IUnknown *wide,IUnknown *left,IUnknown *right,StereoLens *projection) {
    if(!context || !projection) return 0;
    HMODULE bridge=GetModuleHandleW(L"DRPBridge.dll");
    if(!bridge) return 0;
    submit=(SubmitEvent)(void*)GetProcAddress(bridge,"UnityRenderEvent");
    if(!submit) return 0;
    releaseTargets();
    IUnknown *src[]={wide,left,right};
    for(int i=0;i<3;i++) {
        if(!src[i] || FAILED(IUnknown_QueryInterface(src[i],&IID_ID3D11Texture2D,(void**)&targets[i]))) {
            ID3D11ShaderResourceView *v=NULL;
            if(!src[i] || FAILED(IUnknown_QueryInterface(src[i],&IID_ID3D11ShaderResourceView,(void**)&v))) {
                releaseTargets();
                return 0;
            }
            ID3D11ShaderResourceView_GetResource(v,(ID3D11Resource**)&targets[i]);
            ID3D11ShaderResourceView_Release(v);
        }
        D3D11_TEXTURE2D_DESC desc;
        ID3D11Texture2D_GetDesc(targets[i],&desc);
        LOG("Surface %d %u x %u format %u\n",i,desc.Width,desc.Height,desc.Format);
        if(desc.Width!=(i?1728:3456) || desc.Height!=1728 || desc.SampleDesc.Count!=1) {
            releaseTargets();
            return 0;
        }
    }
    lens=*projection;
    return 1;
}
API int StereoStatus(void) { return InterlockedCompareExchange(&status,0,0); }

API void UnityRenderEvent(int event) {
    if(!context || !targets[0]) return;
    if(event==2403) {
        // Never send an incomplete pair. The following frame will see the
        // failure after BindEyes and use the original renderer.
        if(submit && StereoStatus()>0) submit(1);
        else LOG("Held incomplete pair %d\n",pairs);
    } else if(event==2401) {
        active=1;
        draws=misses=0;
        InterlockedExchange(&status,0);
    } else if(event==2402 && active) {
        restore();
        active=0;
        for(unsigned i=0;i<2;i++) {
            D3D11_BOX box={i*1728,0,0,(i+1)*1728,1728,1};
            ctx->CopySubresourceRegion(context,(ID3D11Resource*)targets[i+1],0,0,0,0,
                (ID3D11Resource*)(resolved ? resolved : targets[0]),0,&box);
        }
        if(resolved) {
            ID3D11Texture2D_Release(resolved);
            resolved=NULL;
        }
        ++pairs;
        if(pairs<=4 || pairs%120==0 || (misses && pairs%30==0))
            LOG("Pair %d draws %d missed %d variants %d of %d\n",pairs,draws,misses,compiled,created);
        InterlockedExchange(&status,misses ? -misses : draws);
    }
}

API void UnitySetGraphicsDevice(void *ptr,int renderer,int event) {
    LOG("Device %p renderer %d event %d\n",ptr,renderer,event);
    if((event==1 || event==2) && device) {
        restore();
        active=0;
        releaseTargets();
        context->lpVtbl=ctx;
        device->lpVtbl=dev;
        ID3D11DeviceContext_Release(context);
        context=NULL;
        device=NULL;
    }
    if((event!=0 && event!=3) || renderer!=2 || !ptr || device) return;
    // Only shadow the full interface when the object implements every
    // entry we copy. An older or wrapped interface uses the normal path.
    ID3D11Device5 *latest=NULL;
    ID3D11DeviceContext4 *immediate=NULL;
    if(FAILED(ID3D11Device_QueryInterface((ID3D11Device*)ptr,&IID_ID3D11Device5,(void**)&latest))) return;
    ID3D11Device5_Release(latest);
    if((void*)latest!=ptr) return;
    device=ptr;
    dev=device->lpVtbl;
    dev->GetImmediateContext(device,&context);
    if(SUCCEEDED(ID3D11DeviceContext_QueryInterface(context,&IID_ID3D11DeviceContext4,(void**)&immediate)))
        ID3D11DeviceContext4_Release(immediate);
    if((void*)immediate!=(void*)context) {
        ID3D11DeviceContext_Release(context);
        context=NULL;
        device=NULL;
        return;
    }
    ctx=context->lpVtbl;
    memcpy(&deviceTable,dev,sizeof(deviceTable));
    memcpy(&contextTable,ctx,sizeof(contextTable));
    ID3D11DeviceVtbl *dt=(void*)&deviceTable;
    ID3D11DeviceContextVtbl *ct=(void*)&contextTable;
    dt->CreateVertexShader=createVS;
    ct->VSSetShader=bindVS;
    ct->Draw=draw;
    ct->DrawIndexed=indexed;
    device->lpVtbl=dt;
    context->lpVtbl=ct;
}

API void StereoObserve(ID3D11Device *d) {
    LOG("Early device %p\n",d);
    UnitySetGraphicsDevice(d,2,0);
}
