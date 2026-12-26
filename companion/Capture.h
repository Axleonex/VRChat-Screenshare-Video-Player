#pragma once
#define NOMINMAX
#include <windows.h>
#include <d3d11_4.h>
#include <dxgi1_2.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <atomic>
#include <chrono>
#include <thread>
#include <algorithm>
#include <memory>
#include <string>
#include <cstdio>
extern "C" {
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libavutil/opt.h>
#include <libavutil/hwcontext_d3d11va.h>
#include <libswscale/swscale.h>
}

using namespace winrt;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using Clock = std::chrono::steady_clock;
using namespace std::chrono_literals;
inline void require(bool ok, const char* message) { if (!ok) throw message; }
inline void check(int rc, const char* message) {
    if (rc < 0) {
#ifdef SCREEN_TEST
        char desc[200]{};
        av_strerror(rc, desc, sizeof(desc));
        fprintf(stderr,"%s %s\n", message, desc);
#endif
        throw message;
    }
}
struct Frame {
    AVFrame* p = av_frame_alloc();
    ~Frame() { av_frame_free(&p); }
    Frame() { require(p, "memory"); }
    Frame(const Frame&) = delete;
    Frame& operator=(const Frame&) = delete;
};

struct Device {
    com_ptr<ID3D11Device> device;
    com_ptr<ID3D11DeviceContext> context;
    AVBufferRef* hardware = nullptr;
    AVBufferRef* pool = nullptr;
    unsigned vendor = 0;
    Device() {
        check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, device.put(), nullptr, context.put()));
        context.as<ID3D11Multithread>()->SetMultithreadProtected(TRUE);
        com_ptr<IDXGIAdapter> adapter;
        check_hresult(device.as<IDXGIDevice>()->GetAdapter(adapter.put()));
        DXGI_ADAPTER_DESC desc{};
        check_hresult(adapter->GetDesc(&desc));
        vendor = desc.VendorId;
    }
    bool initPool(int w, int h) {
        hardware = av_hwdevice_ctx_alloc(AV_HWDEVICE_TYPE_D3D11VA);
        if (!hardware) return false;
        auto hw = (AVD3D11VADeviceContext*)((AVHWDeviceContext*)hardware->data)->hwctx;
        device.copy_to(&hw->device);
        if (av_hwdevice_ctx_init(hardware) < 0) return false;
        pool = av_hwframe_ctx_alloc(hardware);
        if (!pool) return false;
        auto ctx = (AVHWFramesContext*)pool->data;
        ctx->format = AV_PIX_FMT_D3D11;
        ctx->sw_format = AV_PIX_FMT_NV12;
        ctx->width = w;
        ctx->height = h;
        ((AVD3D11VAFramesContext*)ctx->hwctx)->BindFlags = D3D11_BIND_RENDER_TARGET;
        return av_hwframe_ctx_init(pool) >= 0;
    }
    ~Device() { av_buffer_unref(&pool); av_buffer_unref(&hardware); }
};

// One selected item per session. Never search by window title or switch to a desktop.
class Source {
    GraphicsCaptureItem item{nullptr};
    Direct3D11CaptureFramePool pool{nullptr};
    GraphicsCaptureSession session{nullptr};
    Direct3D11::IDirect3DDevice runtimeDevice{nullptr};
    winrt::Windows::Graphics::SizeInt32 size{};
    std::shared_ptr<std::atomic<bool>> closed = std::make_shared<std::atomic<bool>>(false);
    HWND window = nullptr;
    DWORD pid = 0;
    bool sameWindow() const {
        DWORD current = 0;
        return GetWindowThreadProcessId(window, &current) && current == pid && IsWindowVisible(window);
    }
public:
    Source(Device& gpu, uintptr_t handle, DWORD process, int rate) : pid(process) {
        require(handle && GraphicsCaptureSession::IsSupported(), "unsupported");
        auto factory = get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        if (pid) {
            window = (HWND)handle;
            require(sameWindow() && !IsIconic(window), "closed");
            check_hresult(factory->CreateForWindow(window, guid_of<GraphicsCaptureItem>(), put_abi(item)));
        } else {
            check_hresult(factory->CreateForMonitor((HMONITOR)handle, guid_of<GraphicsCaptureItem>(), put_abi(item)));
        }
        item.Closed([flag = closed](auto const&, auto const&) { flag->store(true); });
        com_ptr<IInspectable> dev;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(gpu.device.as<IDXGIDevice>().get(), dev.put()));
        runtimeDevice = dev.as<Direct3D11::IDirect3DDevice>();
        size = item.Size();
        pool = Direct3D11CaptureFramePool::CreateFreeThreaded(runtimeDevice, DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, size);
        session = pool.CreateCaptureSession(item);
        // On newer Windows versions avoid collecting 120+ Hz surfaces for a 30 fps stream.
        if (auto pacing = session.try_as<IGraphicsCaptureSession5>()) {
            pacing.MinUpdateInterval(winrt::Windows::Foundation::TimeSpan{10000000 / rate});
        }
        session.StartCapture();
    }
    void validate() const {
        require(!closed->load() && (!window || (sameWindow() && !IsIconic(window))), "closed");
    }
    Direct3D11CaptureFrame latest() {
        validate();
        auto frame = pool.TryGetNextFrame();
        if (!frame) return nullptr;
        if (auto newer = pool.TryGetNextFrame()) frame = newer;
        auto next = frame.ContentSize();
        if (next.Width != size.Width || next.Height != size.Height) {
            require(next.Width > 0 && next.Height > 0, "closed");
            frame.Close();
            size = next;
            pool.Recreate(runtimeDevice, DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, size);
            return nullptr;
        }
        return frame;
    }
    ~Source() { try { session.Close(); pool.Close(); } catch (...) {} }
};

inline RECT fit(int w, int h, int outW, int outH) {
    double scale = std::min((double)outW/w, (double)outH/h);
    int dw = std::max(2, int(w*scale)&~1), dh = std::max(2, int(h*scale)&~1);
    int x = ((outW-dw)/2)&~1, y = ((outH-dh)/2)&~1;
    return {x, y, x+dw, y+dh};
}

// D3D11 video processing scales and converts the selected surface on the GPU.
class Scaler {
    Device& gpu;
    int width, height, fps;
    int inW = 0, inH = 0;
    com_ptr<ID3D11VideoDevice> video;
    com_ptr<ID3D11VideoContext> context;
    com_ptr<ID3D11VideoProcessorEnumerator> formats;
    com_ptr<ID3D11VideoProcessor> processor;
    com_ptr<ID3D11VideoProcessorOutputView> target;
    com_ptr<ID3D11Texture2D> staging;
    SwsContext* sw = nullptr;

    void configure(int w, int h) {
        target = nullptr;
        processor = nullptr;
        formats = nullptr;
        D3D11_VIDEO_PROCESSOR_CONTENT_DESC desc{};
        desc.InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE;
        desc.InputFrameRate = desc.OutputFrameRate = {(UINT)fps, 1};
        desc.InputWidth = w; desc.InputHeight = h;
        desc.OutputWidth = width; desc.OutputHeight = height;
        desc.Usage = D3D11_VIDEO_USAGE_PLAYBACK_NORMAL;
        check_hresult(video->CreateVideoProcessorEnumerator(&desc,formats.put()));
        check_hresult(video->CreateVideoProcessor(formats.get(), 0, processor.put()));
        D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC out{};
        out.ViewDimension = D3D11_VPOV_DIMENSION_TEXTURE2D;
        check_hresult(video->CreateVideoProcessorOutputView(texture.get(),formats.get(),&out,target.put()));
        RECT dest = fit(w,h,width,height);
        context->VideoProcessorSetStreamDestRect(processor.get(),0,TRUE,&dest);
        context->VideoProcessorSetStreamAutoProcessingMode(processor.get(),0,FALSE);
        D3D11_VIDEO_COLOR black{};
        black.RGBA.A = 1;
        context->VideoProcessorSetOutputBackgroundColor(processor.get(),FALSE,&black);
        D3D11_VIDEO_PROCESSOR_COLOR_SPACE space{};
        space.YCbCr_Matrix = 1;
        space.Nominal_Range = 1;
        context->VideoProcessorSetOutputColorSpace(processor.get(),&space);
        inW = w; inH = h;
    }
public:
    com_ptr<ID3D11Texture2D> texture;
    Scaler(Device& d, int w, int h, int rate) : gpu(d), width(w), height(h), fps(rate) {}
    void setupGPU() {
        video = gpu.device.as<ID3D11VideoDevice>();
        context = gpu.context.as<ID3D11VideoContext>();
        D3D11_TEXTURE2D_DESC out{};
        out.Width = width; out.Height = height;
        out.Format = DXGI_FORMAT_NV12;
        out.ArraySize = out.MipLevels = out.SampleDesc.Count = 1;
        out.BindFlags = D3D11_BIND_RENDER_TARGET;
        check_hresult(gpu.device->CreateTexture2D(&out,nullptr,texture.put()));
    }
    void scale(Direct3D11CaptureFrame const& frame, AVFrame* cpu) {
        com_ptr<ID3D11Texture2D> src;
        auto access = frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
        check_hresult(access->GetInterface(__uuidof(ID3D11Texture2D),src.put_void()));
        D3D11_TEXTURE2D_DESC desc{};
        src->GetDesc(&desc);
        int w = frame.ContentSize().Width, h = frame.ContentSize().Height;
        require(w > 0 && h > 0 && w <= int(desc.Width) && h <= int(desc.Height), "size");
        if (!cpu) {
            if (w != inW || h != inH) configure(w,h);
            com_ptr<ID3D11VideoProcessorInputView> input;
            D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC view{};
            view.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
            check_hresult(video->CreateVideoProcessorInputView(src.get(),formats.get(),&view,input.put()));
            D3D11_VIDEO_PROCESSOR_STREAM stream{};
            stream.Enable = TRUE; stream.pInputSurface = input.get();
            check_hresult(context->VideoProcessorBlt(processor.get(),target.get(),0,1,&stream));
            return;
        }
        if (!staging || w != inW || h != inH) {
            staging = nullptr;
            desc.BindFlags = desc.MiscFlags = 0;
            desc.Usage = D3D11_USAGE_STAGING;
            desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
            check_hresult(gpu.device->CreateTexture2D(&desc,nullptr,staging.put()));
            inW = w; inH = h;
        }
        check(av_frame_make_writable(cpu), "memory");
        for (int i=0;i<3;i++) memset(cpu->data[i],i?128:16,cpu->linesize[i]*(i?height/2:height));
        RECT r = fit(w,h,width,height);
        sw = sws_getCachedContext(sw,w,h,AV_PIX_FMT_BGRA,r.right-r.left,r.bottom-r.top,
            AV_PIX_FMT_YUV420P,SWS_FAST_BILINEAR,nullptr,nullptr,nullptr);
        require(sw,"scale");
        gpu.context->CopyResource(staging.get(),src.get());
        D3D11_MAPPED_SUBRESOURCE mapped{};
        check_hresult(gpu.context->Map(staging.get(),0,D3D11_MAP_READ,0,&mapped));
        const uint8_t* rgb[] = {(uint8_t*)mapped.pData};
        int stride[] = {(int)mapped.RowPitch};
        uint8_t* dest[4]{};
        for (int i=0;i<3;i++) dest[i] = cpu->data[i] + (r.top*cpu->linesize[i]+r.left)/(i?2:1);
        int rc = sws_scale(sw,rgb,stride,0,h,dest,cpu->linesize);
        gpu.context->Unmap(staging.get(),0);
        check(rc, "scale");
    }
    ~Scaler() { sws_free_context(&sw); }
};
