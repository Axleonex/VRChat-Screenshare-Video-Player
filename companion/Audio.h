#pragma once
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <array>
#include <cmath>

// Shared-mode loopback on the default render endpoint. No microphone interfaces.
class Audio {
    com_ptr<IAudioClient> client;
    com_ptr<IAudioCaptureClient> input;
    static constexpr int capacity = 4800;  // discard backlog over 100 ms
    std::array<float, 2*capacity> samples{};
    int read = 0, count = 0;
public:
    void open() {
        auto devices = create_instance<IMMDeviceEnumerator>(__uuidof(MMDeviceEnumerator));
        com_ptr<IMMDevice> render;
        check_hresult(devices->GetDefaultAudioEndpoint(eRender,eConsole,render.put()));
        check_hresult(render->Activate(__uuidof(IAudioClient),CLSCTX_ALL,nullptr,client.put_void()));
        WAVEFORMATEX fmt{WAVE_FORMAT_IEEE_FLOAT,2,48000,48000*8,8,32,0};
        check_hresult(client->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK |
            AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY,
            1000000,0,&fmt,nullptr));
        check_hresult(client->GetService(__uuidof(IAudioCaptureClient),input.put_void()));
    }
    void start() { if (client) check_hresult(client->Start()); }
    void collect() {
        if (!input) return;
        UINT32 n;
        for (;;) {
            check_hresult(input->GetNextPacketSize(&n));
            if (!n) break;
            BYTE* bytes = nullptr;
            DWORD flags;
            check_hresult(input->GetBuffer(&bytes,&n,&flags,nullptr,nullptr));
            auto data = reinterpret_cast<const float*>(bytes);
            for (UINT32 i=0;i<n;i++) {
                if (count == capacity) { read = (read+1)%capacity; --count; }
                int slot = (read+count++)%capacity;
                for(int c=0;c<2;c++)
                    samples[2*slot+c] = flags & AUDCLNT_BUFFERFLAGS_SILENT ? 0.f : data[2*i+c];
            }
            check_hresult(input->ReleaseBuffer(n));
        }
    }
    void fill(AVFrame* frame) {
        check(av_frame_make_writable(frame),"memory");
        for (int i=0;i<frame->nb_samples;i++) {
            for (int c=0;c<2;c++) {
                float value = count ? samples[2*read+c] : 0.f;
#ifdef SCREEN_TEST
                if (tone) value = .1f * sinf((float)((frame->pts+i)%48000)*0.057595865f);
#endif
                reinterpret_cast<float*>(frame->data[c])[i] = std::clamp(value,-1.f,1.f);
            }
            if (count) { read = (read+1)%capacity; --count; }
        }
    }
#ifdef SCREEN_TEST
    bool tone = false;
#endif
    ~Audio() { if (client) client->Stop(); }
};
