// Diagnostic only. The caller must run on Unity's D3D11 render thread.
// COM indices from ID3D11Texture2D, ID3D11Device and ID3D11DeviceContext.
typedef struct {
    unsigned width,height,mips,layers,format,samples,quality,usage,bind,cpu,misc;
} TextureDesc;
typedef struct { unsigned char *data; unsigned pitch,depthPitch; } Mapped;
IMPORT unsigned fwrite(const void*,unsigned,unsigned,void*);
IMPORT int remove(const char*);
#define METHOD(obj,index,result,...) ((result (__stdcall *)(Object*,__VA_ARGS__))((void**)((obj)->vt))[index])
static void capture(Object *tex,const char *path,VRTextureBounds_t bounds) {
    Object *dev=0,*ctx=0,*stage=0;
    TextureDesc d;
    METHOD(tex,10,void,TextureDesc*)(tex,&d);
    LOG("capture %s %u x %u format %u samples %u\n",path,d.width,d.height,d.format,d.samples);
    if(d.samples!=1 || !d.width || !d.height ||
       !((d.format>=27 && d.format<=29) || d.format==87 || d.format==90 || d.format==91)) return;
    METHOD(tex,3,void,Object**)(tex,&dev);
    METHOD(dev,40,void,Object**)(dev,&ctx);
    d.usage=3; d.bind=d.misc=0; d.cpu=0x20000;
    int status=METHOD(dev,5,int,TextureDesc*,void*,Object**)(dev,&d,0,&stage);
    if(status>=0) {
        METHOD(ctx,47,void,Object*,Object*)(ctx,stage,tex);
        Mapped map;
        status=METHOD(ctx,14,int,Object*,unsigned,unsigned,unsigned,Mapped*)(ctx,stage,0,1,0,&map);
        if(status>=0) {
            void *f=fopen(path,"wb");
            if(f) {
                // Sample exactly the source bounds passed to IVRCompositor.
                unsigned w=(unsigned)(__builtin_fabsf(bounds.uMax-bounds.uMin)*d.width);
                unsigned h=(unsigned)(__builtin_fabsf(bounds.vMax-bounds.vMin)*d.height);
                static unsigned char row[3*2048];
                if(w>2048) w=2048;
                fprintf(f,"P6\n%u %u\n255\n",w,h);
                int r=d.format>=87?2:0;
                for(unsigned y=0;y<h;y++) {
                    float v=bounds.vMin+(bounds.vMax-bounds.vMin)*(y+.5f)/h;
                    unsigned sy=(unsigned)(v*d.height);
                    if(sy>=d.height) sy=d.height-1;
                    unsigned char *p=map.data+sy*map.pitch;
                    unsigned n=0;
                    for(unsigned x=0;x<w;x++) {
                        float u=bounds.uMin+(bounds.uMax-bounds.uMin)*(x+.5f)/w;
                        unsigned sx=(unsigned)(u*d.width);
                        if(sx>=d.width) sx=d.width-1;
                        row[n++]=p[4*sx+r]; row[n++]=p[4*sx+1]; row[n++]=p[4*sx+2-r];
                    }
                    fwrite(row,1,n,f);
                }
                fclose(f);
            }
            METHOD(ctx,15,void,Object*,unsigned)(ctx,stage,0);
        }
        stage->vt->release(stage);
    }
    if(status<0) LOG("capture error %x\n",status);
    ctx->vt->release(ctx);
    dev->vt->release(dev);
}
#undef METHOD
