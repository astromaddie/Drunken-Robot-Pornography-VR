// Unity 4, SM4/5 DXBC under DXVK. Add an instance ID, one clip distance
// and an epilogue to the existing vertex shader. Keep the game's varyings.
#pragma once
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include "checksum.h"

typedef uint32_t Word;
typedef struct {
    float scaleBias[2][4]; // xy scale, zw bias multiplied by clip w
    float offset[2][4];    // xy translation, z sign of inner clip plane
} StereoLens;

enum {
    ISGN = 0x4e475349, OSGN = 0x4e47534f, SHDR = 0x52444853, SHEX = 0x58454853,
    DXBC = 0x43425844,
    Mov = 54, MovC = 55, Mad = 50, Mul = 56, Ret = 62,
    InputSGV = 96, OutputSIV = 103, Temps = 104,
    Position = 1, ClipDistance = 2, InstanceID = 8,
    Temp = 0x100000, Input = 0x101000, Output = 0x102000,
    X = 0x12, XY = 0x32, XYZW = 0xf2, Swizzle = 0xe46,
    XXXX = 6, ZWZW = 0xee6, WWWW = 0xff6, ZZZZ = 0xaa6, Literal = 0x4002
};

// Legacy signature records contain six DWORDs and offsets relative to
// the start of the signature payload. Extend the table ahead of the strings.
static size_t signature(Word *dst, const Word *src, size_t words, int input,
                        Word *reg, Word *position) {
    if (words < 2 || src[0] >= 128 || src[1] != 8) return 0;
    size_t end = 2 + 6 * src[0];
    if (end > words) return 0;
    dst[0] = src[0] + 1;
    dst[1] = 8;
    *reg = 0;
    for (size_t i = 2; i < end; i += 6) {
        if (src[i] < 4 * end || src[i] >= 4 * words || src[i+4] >= 31) return 0;
        if (src[i+2] == (input ? InstanceID : ClipDistance)) return 0;
        if (!input && src[i+2] == Position) *position = src[i+4];
        if (src[i+4] >= *reg) *reg = src[i+4] + 1;
        memcpy(dst+i, src+i, 24);
        dst[i] += 24;
    }
    memcpy(dst+end+6, src+end, (words-end)*4);
    const char *name = input ? "SV_InstanceID" : "SV_ClipDistance";
    Word item[] = { (Word)(words+6)*4, 0, input ? InstanceID : ClipDistance,
                    input ? 1u : 3u, *reg, input ? 0x101u : 0xe01u };
    memcpy(dst+end, item, sizeof(item));
    memcpy(dst+words+6, name, strlen(name)+1);
    return words+10;
}

#define OP(code,n) ((code) | ((n)<<24))
static size_t program(Word *dst, const Word *src, size_t words, Word instance,
                      Word clip, Word pos, const StereoLens *lens) {
    if (words < 3 || src[1] != words || src[0] >> 16 != 1 ||
        (src[0] & 0xffff) > 0x50 || src[words-1] != OP(Ret,1)) return 0;
    dst[0] = src[0];
    size_t out = 2, insert = 0;
    Word shared = ~0u;
    Word temp = 0, mask = 0;
    int declared = 0;
    for (size_t i=2; i<words-1;) {
        Word code = src[i] & 0x7ff, n = (src[i] >> 24) & 127;
        // Reject custom data, early exits and extended opcodes.
        if (!n || n > words-1-i || code == 53 || code == Ret || code == 63 ||
            (src[i] & 0x80000000)) return 0;
        int declaration = (code >= 88 && code <= 106) || (code >= 143 && code <= 162);
        if (!declared && (!declaration || code == Temps)) {
            if (code == Temps) {
                if (n != 2 || src[i+1] > 4093) return 0;
                temp = src[i+1];
            }
            Word decl[] = { OP(InputSGV,4), Input|X, instance, InstanceID,
                            OP(OutputSIV,4), Output|X, clip, ClipDistance,
                            OP(Temps,2), temp+3 };
            memcpy(dst+out, decl, sizeof(decl));
            out += sizeof(decl)/4;
            declared = 1;
            if (code == Temps) { i+=n; continue; }
        } else if (code == Temps) return 0;
        memcpy(dst+out, src+i, n*4);
        // The retail shaders write oPos via ordinary, single-destination
        // instructions. Capture all partial writes before packing the eyes.
        if (!declaration && n >= 3 && (src[i+1] & ~0xf0u) == (Output|2) &&
            src[i+2] == pos) {
            if(code == Mov && n == 5 && src[i+1] == (Output|XYZW) &&
               src[i+3] == (Temp|Swizzle) && src[i+4]<temp) {
                shared=src[i+4];
                insert=out+n;
            }
            mask |= src[i+1] & 0xf0;
            dst[out+1] = Temp | (src[i+1] & 0xff);
            dst[out+2] = temp;
        }
        i+=n;
        out+=n;
    }
    if (!declared || mask != 0xf0) return 0;
    // Unity's light pre-pass derives projected texture coordinates from
    // the very same temporary as SV_Position. Update that temporary before
    // ComputeScreenPos runs so lighting follows the packed eye, too.
    size_t rest=0;
    if(insert) {
        rest=out-insert;
        // Two selects (30 words), transform and clip (30), writeback (5).
        memmove(dst+insert+65,dst+insert,rest*4);
        out=insert;
    }
    for (int k=0; k<2; ++k) {
        const float (*values)[4] = k ? lens->offset : lens->scaleBias;
        Word select[] = { OP(MovC,15), Temp|XYZW,temp+1+k,Input|XXXX,instance,
                          Literal,0,0,0,0,Literal,0,0,0,0 };
        memcpy(select+6, values[1], 16);
        memcpy(select+11, values[0], 16);
        memcpy(dst+out, select, sizeof(select));
        out += sizeof(select)/4;
    }
    Word tail[] = {
        OP(Mad,9),Temp|XY,temp,Temp|Swizzle,temp,Temp|Swizzle,temp+1,Temp|Swizzle,temp+2,
        OP(Mad,9),Temp|XY,temp,Temp|WWWW,temp,Temp|ZWZW,temp+1,Temp|Swizzle,temp,
        OP(Mul,7),Output|X,clip,Temp|XXXX,temp,Temp|ZZZZ,temp+2,
        OP(Mov,5),Output|XYZW,pos,Temp|Swizzle,temp
    };
    memcpy(dst+out, tail, sizeof(tail));
    out+=sizeof(tail)/4;
    if(insert) {
        Word update[]={ OP(Mov,5),Temp|XYZW,shared,Temp|Swizzle,temp };
        memcpy(dst+out,update,sizeof(update));
        out+=sizeof(update)/4+rest;
    }
    dst[out++]=OP(Ret,1);
    return dst[1]=(Word)out;
}
#undef OP

// DXVK consumes the executable and signatures directly. Drop stale debug,
// reflection, statistics and hash chunks rather than publishing a new DXBC file.
static Word *stereo_shader(const Word *src, size_t bytes, const StereoLens *lens) {
    if (bytes < 44 || bytes > 1048576 || bytes%4 || src[0]!=DXBC ||
        src[6]!=bytes || src[7]>32 || 8+src[7]>bytes/4) return NULL;
    Word *dst = calloc(1,bytes+512);
    if (!dst) return NULL;
    dst[0]=DXBC; dst[5]=1; dst[7]=3;
    size_t out=11;
    Word instance=0, clip=0, pos=~0u;
    for (unsigned j=0; j<3; ++j) {
        const Word *p=NULL;
        for (unsigned i=0; i<src[7]; ++i) {
            unsigned offset=src[8+i];
            if (offset%4 || offset>bytes-8) goto fail;
            const Word *a=src+offset/4;
            if (j==0 ? a[0]==ISGN : j==1 ? a[0]==OSGN : a[0]==SHDR || a[0]==SHEX)
                p=a;
        }
        if (!p || p[1]%4 || p[1]>bytes-4*(p-src)-8 ||
            (out+2)*4+p[1]+(j==2 ? 320 : 40)>bytes+512) goto fail;
        dst[8+j]=(Word)out*4;
        dst[out]=p[0];
        size_t len=j==2 ? program(dst+out+2,p+2,p[1]/4,instance,clip,pos,lens) :
            signature(dst+out+2,p+2,p[1]/4,!j,j ? &clip : &instance,&pos);
        if (!len) goto fail;
        dst[out+1]=(Word)len*4;
        out+=2+len;
    }
    dst[6]=(Word)out*4;
    checksum(dst);
    return dst;
fail:
    free(dst);
    return NULL;
}
