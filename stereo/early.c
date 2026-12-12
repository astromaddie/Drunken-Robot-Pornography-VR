// Forward the player's D3D11 device creation to Proton's normal system DLL.
// Unity creates some built-in vertex shaders before the first managed script.
#define COBJMACROS
#include <d3d11.h>
#include <wchar.h>

static FARPROC systemEntry(const char *name) {
    static HMODULE runtime;
    if(!runtime) {
        WCHAR path[MAX_PATH];
        UINT n=GetSystemDirectoryW(path,MAX_PATH);
        if(!n || n>=MAX_PATH-12) return NULL;
        wcscpy(path+n,L"\\d3d11.dll");
        runtime=LoadLibraryW(path);
    }
    return runtime ? GetProcAddress(runtime,name) : NULL;
}

static void remember(ID3D11Device **d) {
    if(!d || !*d) return;
    WCHAR path[MAX_PATH];
    DWORD n=GetModuleFileNameW(NULL,path,MAX_PATH);
    if(!n || n>=MAX_PATH) return;
    WCHAR *tail=wcsrchr(path,L'\\');
    if(!tail || tail-path+40>=MAX_PATH) return;
    wcscpy(tail,L"\\DRP_Data\\Plugins\\DRPStereo.dll");
    HMODULE plugin=LoadLibraryW(path);
    if(!plugin) return;
    typedef void (__cdecl *Observe)(ID3D11Device*);
    Observe observe=(Observe)(void*)GetProcAddress(plugin,"StereoObserve");
    if(observe) observe(*d);
}
#define ARGS IDXGIAdapter *adapter,D3D_DRIVER_TYPE type,HMODULE software,UINT flags, \
    const D3D_FEATURE_LEVEL *levels,UINT count,UINT version
#define OUTARGS ID3D11Device **d,D3D_FEATURE_LEVEL *level,ID3D11DeviceContext **c
#define PASS adapter,type,software,flags,levels,count,version
__declspec(dllexport) HRESULT WINAPI D3D11CreateDevice(ARGS,OUTARGS) {
    typedef HRESULT (WINAPI *Fn)(ARGS,OUTARGS);
    Fn create=(Fn)(void*)systemEntry("D3D11CreateDevice");
    if(!create || create==D3D11CreateDevice) return E_FAIL;
    HRESULT hr=create(PASS,d,level,c);
    if(SUCCEEDED(hr)) remember(d);
    return hr;
}
__declspec(dllexport) HRESULT WINAPI D3D11CreateDeviceAndSwapChain(ARGS,
        const DXGI_SWAP_CHAIN_DESC *desc,IDXGISwapChain **chain,OUTARGS) {
    typedef HRESULT (WINAPI *Fn)(ARGS,const DXGI_SWAP_CHAIN_DESC*,IDXGISwapChain**,OUTARGS);
    Fn create=(Fn)(void*)systemEntry("D3D11CreateDeviceAndSwapChain");
    if(!create || create==D3D11CreateDeviceAndSwapChain) return E_FAIL;
    HRESULT hr=create(PASS,desc,chain,d,level,c);
    if(SUCCEEDED(hr)) remember(d);
    return hr;
}
