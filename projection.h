#pragma once
typedef struct { float up,down,left,right; } Fov;
typedef struct { float m[4][4]; } Projection;

// OpenVR's third output is the signed lower tangent, its fourth the upper.
static Fov eyeFov(float left,float right,float lower,float upper) {
    return (Fov){upper,-lower,-left,right};
}

// Row-major Ovr.Matrix4f_Raw. Unity applies its D3D depth conversion later.
static Projection perspective(Fov f,float nearZ,float farZ) {
    float w=f.left+f.right, h=f.up+f.down, d=farZ-nearZ;
    return (Projection){{
        {2/w,0,(f.right-f.left)/w,0},
        {0,2/h,(f.up-f.down)/h,0},
        {0,0,-(farZ+nearZ)/d,-2*nearZ*farZ/d},
        {0,0,-1,0}
    }};
}
