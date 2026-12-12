#version 450
#extension GL_EXT_multiview : require
layout(push_constant) uniform Camera {
    vec4 lens[2];
    vec2 offset;
    int base;
} c;
layout(location=0) out vec3 color;
void main(){
    int eye=gl_ViewIndex+c.base;
    bool nearPiece=gl_VertexIndex<3;
    vec2 corners[3]=vec2[](vec2(-.08,-.05),vec2(.08,-.05),vec2(0,.06));
    float d=nearPiece?1:8;
    vec2 p=(corners[gl_VertexIndex%3]+vec2(0,nearPiece?.15:-.15))*d;
    p.x-=c.offset[eye];
    vec4 l=c.lens[eye];
    gl_Position=vec4(p*l.xy-d*l.zw,.5*d,d);
    color=nearPiece?vec3(1,0,0):vec3(0,1,0);
}
