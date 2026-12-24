// GPU-backed, click-through overlay. All calls run on the editor's dispatcher.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <dcomp.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <new>
using Microsoft::WRL::ComPtr;
#define API extern "C" __declspec(dllexport)
#define CHECK(expr) do { HRESULT hr_=(expr); if(FAILED(hr_)) return hr_; } while(false)

struct Host {
    HWND window=nullptr;
    ComPtr<ID3D11Device> gpu;
    ComPtr<ID3D11DeviceContext> context;
    ComPtr<IDCompositionDevice> device;
    ComPtr<IDCompositionTarget> target;
    ComPtr<IDCompositionVisual> root;
    ~Host() {
        if(window) DestroyWindow(window);
    }
    HRESULT init() {
        CHECK(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr,0,D3D11_SDK_VERSION,&gpu,nullptr,&context));
        ComPtr<IDXGIDevice> dxgi;
        CHECK(gpu.As(&dxgi));
        CHECK(DCompositionCreateDevice(dxgi.Get(),IID_PPV_ARGS(&device)));
        window=CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP|WS_EX_LAYERED|WS_EX_TRANSPARENT|
            WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TOPMOST,L"STATIC",L"",WS_POPUP,
            0,0,GetSystemMetrics(SM_CXSCREEN),GetSystemMetrics(SM_CYSCREEN),nullptr,nullptr,nullptr,nullptr);
        if(!window || !SetLayeredWindowAttributes(window,0,255,LWA_ALPHA)) return E_FAIL;
        CHECK(device->CreateTargetForHwnd(window,TRUE,&target));
        CHECK(device->CreateVisual(&root));
        CHECK(target->SetRoot(root.Get()));
        return device->Commit();
    }
};
API Host* CreateOverlay() {
    auto h=new(std::nothrow) Host;
    if(h && FAILED(h->init())) {delete h;return nullptr;}
    return h;
}
API void DestroyOverlay(Host* h) {delete h;}
API HRESULT CommitOverlay(Host* h,int visible) {
    CHECK(h->gpu->GetDeviceRemovedReason());
    CHECK(h->device->Commit());
    if(visible && !IsWindowVisible(h->window)) {
        if(!SetWindowPos(h->window,HWND_TOPMOST,0,0,GetSystemMetrics(SM_CXSCREEN),
            GetSystemMetrics(SM_CYSCREEN),SWP_NOACTIVATE|SWP_SHOWWINDOW)) return E_FAIL;
    } else if(!visible && IsWindowVisible(h->window)) ShowWindow(h->window,SW_HIDE);
    return S_OK;
}
struct Sprite {
    ComPtr<IDCompositionVisual> visual;
    ComPtr<IDCompositionEffectGroup> effect;
};
API HRESULT AddSprite(Host* h,Sprite** result) {
    Sprite s;
    CHECK(h->device->CreateVisual(&s.visual));
    CHECK(h->device->CreateEffectGroup(&s.effect));
    CHECK(s.visual->SetEffect(s.effect.Get()));
    CHECK(s.visual->SetBitmapInterpolationMode(DCOMPOSITION_BITMAP_INTERPOLATION_MODE_LINEAR));
    CHECK(h->root->AddVisual(s.visual.Get(),TRUE,nullptr));
    *result=new(std::nothrow) Sprite(s);
    if(!*result) {h->root->RemoveVisual(s.visual.Get());return E_OUTOFMEMORY;}
    return S_OK;
}
API void RemoveSprite(Host* h,Sprite* s) {
    h->root->RemoveVisual(s->visual.Get());
    delete s;
}
API HRESULT Upload(Host* h,UINT width,UINT height,const BYTE* data,UINT bytes,IDCompositionSurface** result) {
    if(!data || !width || !height || width>4096 || height>4096 || bytes<width*height*4) return E_INVALIDARG;
    ComPtr<IDCompositionSurface> surface;
    CHECK(h->device->CreateSurface(width,height,DXGI_FORMAT_B8G8R8A8_UNORM,DXGI_ALPHA_MODE_PREMULTIPLIED,&surface));
    ComPtr<IDXGISurface> dx;
    POINT offset={};
    CHECK(surface->BeginDraw(nullptr,IID_PPV_ARGS(&dx),&offset));
    ComPtr<ID3D11Texture2D> texture;
    HRESULT hr=dx.As(&texture);
    if(SUCCEEDED(hr)) {
        UINT x=offset.x,y=offset.y;
        D3D11_BOX box={x,y,0,x+width,y+height,1};
        h->context->UpdateSubresource(texture.Get(),0,&box,data,width*4,0);
    }
    texture.Reset(); dx.Reset();
    CHECK(surface->EndDraw());
    CHECK(hr);
    *result=surface.Detach();
    return S_OK;
}
API void ReleaseSurface(IDCompositionSurface* s) {s->Release();}
API HRESULT PaintSprite(Sprite* s,IDCompositionSurface* frame,const D2D_MATRIX_3X2_F* matrix,float opacity) {
    if(frame) CHECK(s->visual->SetContent(frame));
    CHECK(s->visual->SetTransform(*matrix));
    return s->effect->SetOpacity(opacity);
}
