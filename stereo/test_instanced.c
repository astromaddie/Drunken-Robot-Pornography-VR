// Self-contained SM4 fixture. No game shaders needed.
#include <assert.h>
#include <math.h>
#include <stdio.h>
#include "instanced.h"

static size_t sample(Word *data) {
    // dcl_input v0, dcl_output_siv o0,position, mov o0,v0, ret.
    Word code[] = {0x10040,15, 0x0300005f,0x1010f2,0,
                   0x04000067,0x1020f2,0,1, 0x05000036,0x1020f2,0,0x101e46,0, 0x0100003e};
    data[0]=DXBC;
    data[5]=1;
    data[7]=3;
    size_t at=11;
    for(int j=0;j<2;j++) {
        data[8+j]=at*4;
        Word chunk[]={j?OSGN:ISGN,44,1,8,32,0,j?Position:0,3,0,j?15:0xf0f,0,0,0};
        memcpy(chunk+10,j?"SV_POSITION":"POSITION",j?12:9);
        memcpy(data+at,chunk,sizeof(chunk));
        at+=sizeof(chunk)/4;
    }
    data[10]=at*4;
    data[at++]=SHDR;
    data[at++]=sizeof(code);
    memcpy(data+at,code,sizeof(code));
    data[6]=at*4+sizeof(code);
    checksum(data);
    return data[6];
}

static void check(const Word *shader, int eye, float w) {
    const Word *c=shader+shader[10]/4+2;
    assert(c[0]==0x10040 && c[1]==85);
    assert(c[9]==0x04000060 && c[11]==1 && c[12]==InstanceID);
    assert(c[13]==0x04000067 && c[15]==1 && c[16]==ClipDistance);
    assert(c[17]==0x02000068 && c[18]==3);
    assert(c[19]==0x05000036 && c[20]==(Temp|XYZW) && c[21]==0);
    assert(c[24]==0x0f000037 && c[39]==0x0f000037);
    float coeff[4], offset[4];
    memcpy(coeff,c+24+(eye?6:11),16);
    memcpy(offset,c+39+(eye?6:11),16);
    float x=(offset[0]+coeff[2]*w)/w;
    float sign=eye?1.f:-1.f;
    assert(fabsf(x*2-sign+sign*.034f/w)<1e-6f);
    assert(x*offset[2]>0);
    assert((x-sign*coeff[0]*2)*offset[2]<0);
    assert(c[54]==0x09000032 && c[63]==0x09000032);
    assert(c[72]==0x07000038 && c[74]==1);
    assert(c[80]==(Output|XYZW) && c[81]==0 && c[84]==0x0100003e);
}

static void projected_uv(const StereoLens *lens) {
    // A deferred material also uses its position temporary for the lighting UV.
    Word src[]={0x10040,22, 0x0300005f,0x1010f2,0,
                0x04000067,0x1020f2,0,1, 0x02000068,1,
                0x05000036,0x1020f2,0,0x100e46,0,
                0x05000036,0x1020f2,1,0x100e46,0, 0x0100003e};
    src[1]=sizeof(src)/4;
    Word dst[128];
    size_t n=program(dst,src,src[1],1,2,0,lens);
    assert(n==src[1]+73);
    assert(!memcmp(dst+n-6,src+src[1]-6,24));
    assert(dst[n-11]==0x05000036 && dst[n-10]==(Temp|XYZW));
    assert(dst[n-9]==0 && dst[n-7]==1);
}

int main(void) {
    StereoLens lens={{{.5f,1,-.5f,0},{.5f,1,.5f,0}},
                     {{.017f,0,-1,0},{-.017f,0,1,0}}};
    projected_uv(&lens);
    Word data[128]={0};
    size_t size=sample(data);
    Word *result=stereo_shader(data,size,&lens);
    assert(result);
    for(int i=0;i<2;i++) {
        const Word *sig=result+result[8+i]/4+2;
        assert(sig[0]==2 && sig[2]==56 && sig[12]==1);
        assert(!strcmp((const char*)sig+sig[8],i?"SV_ClipDistance":"SV_InstanceID"));
        check(result,i,1); check(result,i,8);
    }
    assert(!stereo_shader(result,result[6],&lens));
    free(result);
    for(size_t n=0;n<size;n++) assert(!stereo_shader(data,n,&lens));
    data[size/4-1]=0;
    assert(!stereo_shader(data,size,&lens));
    data[8]=0xfffffffc;
    assert(!stereo_shader(data,size,&lens));
    puts("Stereo vertex rewrite passed");
}
