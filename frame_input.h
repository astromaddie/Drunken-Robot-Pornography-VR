// The first two actions are vectors. Button bits match FrameVR.cs.
#define ACTION(name) "/actions/game/in/" #name
static char *const paths[] = {
    ACTION(move), ACTION(cursor), ACTION(select), ACTION(cancel), ACTION(extra),
    ACTION(aux), ACTION(jump), ACTION(fire), ACTION(center),
    ACTION(start), ACTION(back), ACTION(play)
};
#undef ACTION
enum { Actions = sizeof(paths)/sizeof(paths[0]) };
static struct VR_IVRInput_FnTable *input;
static VRActiveActionSet_t gameSet;
static VRActionHandle_t handles[Actions];
static VRActionHandle_t aim;
static int canAim, usingStick, stickOverride;
static unsigned armed, polls, lastActive, seen;
IMPORT char *_fullpath(char *,const char *,unsigned);

static void initControls(void) {
    EVRInitError err=0;
    char manifest[1024];
    input=VR_GetGenericInterface("FnTable:IVRInput_010",&err);
    aim=canAim=usingStick=stickOverride=0;
    armed=polls=lastActive=seen=0;
    if(!input || !_fullpath(manifest,"drp_actions.json",sizeof(manifest))) {
        LOG("Frame input unavailable %d\n",err);
        input=0;
        return;
    }
    int rc=input->SetActionManifestPath(manifest);
    if(!rc) rc=input->GetActionSetHandle("/actions/game",&gameSet.ulActionSet);
    for(unsigned i=0;i<Actions && !rc;i++)
        rc=input->GetActionHandle(paths[i],&handles[i]);
    LOG("Frame actions %s result %d\n",manifest,rc);
    if(rc) input=0;
    else if(input->GetActionHandle("/actions/game/in/aim",&aim)) aim=0;
}

static float axis(float v) {
    if(v>0.18f) return (v-0.18f)/0.82f;
    if(v< -0.18f) return (v+0.18f)/0.82f;
    return 0;
}

API int FrameRead(float *x,float *y,float *dx,float *dy,int menu) {
    canAim=usingStick=0; stickOverride=menu;
    *x=*y=*dx=*dy=0;
    if(!compositor || !input) return 0;
    unsigned active=0,pressed=0;
    int rc=input->UpdateActionState(&gameSet,sizeof(gameSet),1);
    int focus=systemVR->IsInputAvailable();
    polls++;
    if(!rc && focus) {
        canAim=aim!=0;
        for(unsigned i=0;i<Actions;i++) {
            unsigned bit=1u<<i;
            if(i<2) {
                InputAnalogActionData_t a={0};
                int e=input->GetAnalogActionData(handles[i],&a,sizeof(a),0);
                if(e || !a.bActive) continue;
                active|=bit;
                float u=axis(a.x),v=axis(a.y);
                if(!u && !v) armed|=bit;
                if(!(armed&bit) || (!u && !v)) continue;
                if(!i) { *x=u; *y=v; }
                else { usingStick=1; *dx=u; *dy=v; }
            } else {
                InputDigitalActionData_t d={0};
                int e=input->GetDigitalActionData(handles[i],&d,sizeof(d),0);
                if(e || !d.bActive) continue;
                active|=bit;
                if(!d.bState) armed|=bit;
                if(!d.bState || !(armed&bit)) continue;
                pressed|=1u<<(i-2);
            }
            if(!(seen&bit)) {
                LOG("Frame received %s\n",paths[i]);
                seen|=bit;
            }
        }
    }
    armed&=active;
    if(polls==1 || polls==300 || lastActive!=active) {
        LOG("Frame poll %u update %d focus %d active %03x\n",polls,rc,focus,active);
        lastActive=active;
    }
    if(polls==300) {
        for(unsigned i=0;i<Actions;i++) {
            InputBindingInfo_t info={0};
            uint32_t count=0;
            int e=input->GetActionBindingInfo(handles[i],&info,sizeof(info),1,&count);
            LOG("binding %s %d count %u %s %s\n",paths[i],e,count,
                info.rchDevicePathName,info.rchInputPathName);
        }
    }
    // Right bumper duplicates jump.
    if(pressed&512) pressed|=16;

    return pressed&511;
}

// Read the hand in the same space as this frame’s HMD.
// Return 2 for a deliberate stick override, 0 for unavailable tracking.
API int FrameAim(Vec *origin,Vec *direction,Vec *up) {
    if(usingStick && stickOverride) return 2;
    if(!canAim || !input || !valid || recenter) return 0;
    InputPoseActionData_t data={0};
    int err=input->GetPoseActionDataForNextFrame(aim,ETrackingUniverseOrigin_TrackingUniverseSeated,
                                                &data,sizeof(data),0);
    int ok=!err && data.bActive && data.pose.bPoseIsValid && data.pose.bDeviceIsConnected;
    if(polls==1 || polls==300)
        LOG("Frame aim error %d active %d valid %d\n",err,data.bActive,ok);
    if(!ok) return 0;
    Matrix hand=relative(center,matrix(data.pose.mDeviceToAbsoluteTracking));
    // SteamVR points down -Z. Unity reflects the tracking space across XY.
    *origin=(Vec){hand.m[0][3],hand.m[1][3],-hand.m[2][3]};
    *up=(Vec){hand.m[0][1],hand.m[1][1],-hand.m[2][1]};
    *direction=(Vec){-hand.m[0][2],-hand.m[1][2],hand.m[2][2]};
    return 1;
}

// SteamVR requests shutdown through the scene event queue, independently
// of game input focus. Unity owns the normal save and teardown sequence.
API int FrameQuitRequested(void) {
    if(!compositor || !systemVR) return 0;
    struct VREvent_t event;
    while(systemVR->PollNextEvent(&event,sizeof(event))) {
        if(event.eventType==EVREventType_VREvent_Quit) {
            LOG("SteamVR requested exit\n");
            systemVR->AcknowledgeQuit_Exiting();
            return 1;
        }
    }
    return 0;
}
