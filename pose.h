#pragma once
typedef struct { float x,y,z; } Vec;
typedef struct { float x,y,z,w; } Quat;
typedef struct { Quat q; Vec p; } Pose;
typedef struct { float m[3][4]; } Matrix;
typedef struct { Vec origin; float c,s; } Center;

static Vec transform(Matrix a, Vec p) {
    Vec v;
    float out[3];
    for(int i=0;i<3;i++)
        out[i]=a.m[i][0]*p.x+a.m[i][1]*p.y+a.m[i][2]*p.z+a.m[i][3];
    v=(Vec){out[0],out[1],out[2]};
    return v;
}

static Matrix compose(Matrix a, Matrix b) {
    Matrix r;
    for(int i=0;i<3;i++) for(int j=0;j<4;j++) {
        float x=j==3?a.m[i][3]:0;
        for(int k=0;k<3;k++) x+=a.m[i][k]*b.m[k][j];
        r.m[i][j]=x;
    }
    return r;
}

static int center_on(Center *center, Matrix h) {
    float x=h.m[0][2], z=h.m[2][2];
    float n=(float)sqrt(x*x+z*z);
    if(n<0.01f) return 0;
    *center=(Center){transform(h,(Vec){0}),z/n,x/n};
    return 1;
}

static Matrix relative(Center center, Matrix h) {
    float c=center.c,s=center.s;
    Vec p=center.origin;
    Matrix inv={{{c,0,-s,-c*p.x+s*p.z},{0,1,0,-p.y},{s,0,c,-s*p.x-c*p.z}}};
    return compose(inv,h);
}

// Choose the largest quaternion component first so a half turn stays well conditioned.
static Pose pose(Matrix a) {
    float (*m)[4]=a.m;
    float t=m[0][0]+m[1][1]+m[2][2];
    float q[4];
    if(t>0) {
        float d=2*(float)sqrt(1+t);
        q[3]=d/4;
        for(int i=0;i<3;i++) {
            int j=(i+1)%3,k=(i+2)%3;
            q[i]=(m[k][j]-m[j][k])/d;
        }
    } else {
        int i=m[0][0]>m[1][1]?0:1;
        if(m[2][2]>m[i][i]) i=2;
        int j=(i+1)%3,k=(i+2)%3;
        float d=2*(float)sqrt(1+m[i][i]-m[j][j]-m[k][k]);
        q[i]=d/4;
        q[j]=(m[i][j]+m[j][i])/d;
        q[k]=(m[i][k]+m[k][i])/d;
        q[3]=(m[k][j]-m[j][k])/d;
    }
    return (Pose){{q[0],q[1],q[2],q[3]},transform(a,(Vec){0})};
}
