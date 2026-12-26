#include "Capture.h"
#include "Audio.h"
#include <iostream>
#include <sstream>

struct Encoder {
    AVCodecContext* ctx = nullptr;
    AVStream* stream = nullptr;
    bool openVideo(Device& device, bool gpu) {
        int width = gpu ? 1280 : 960, height = gpu ? 720 : 540, fps = gpu ? 30 : 24;
        const char* name = "libopenh264";
        if (gpu) {
            if (device.vendor == 0x10de) name = "h264_nvenc";
            else if (device.vendor == 0x1002) name = "h264_amf";
            else if (device.vendor == 0x8086) name = "h264_mf";
            else return false;
            if (!device.initPool(width,height)) return false;
        }
        auto codec = avcodec_find_encoder_by_name(name);
        if (!codec) return false;
        ctx = avcodec_alloc_context3(codec);
        require(ctx,"memory");
        ctx->flags |= AV_CODEC_FLAG_GLOBAL_HEADER;
        ctx->width = width; ctx->height = height;
        ctx->time_base = {1,fps}; ctx->framerate = {fps,1};
        ctx->bit_rate = gpu ? 1500000 : 1150000;
        ctx->rc_max_rate = gpu ? 1500000 : 1450000;
        ctx->rc_buffer_size = 1500000;
        ctx->gop_size = fps*2;
        ctx->max_b_frames = 0;
        ctx->pix_fmt = gpu ? AV_PIX_FMT_D3D11 : AV_PIX_FMT_YUV420P;
        ctx->colorspace = gpu ? AVCOL_SPC_BT709 : AVCOL_SPC_SMPTE170M;
        ctx->color_range = AVCOL_RANGE_MPEG;
        if (gpu) {
            ctx->hw_frames_ctx = av_buffer_ref(device.pool);
            if (device.vendor == 0x10de) {
                av_opt_set(ctx->priv_data,"preset","p3",0);
                av_opt_set(ctx->priv_data,"rc","cbr",0);
                av_opt_set(ctx->priv_data,"delay","2",0);
            } else if (device.vendor == 0x8086) {
                av_opt_set(ctx->priv_data,"hw_encoding","1",0);
                av_opt_set(ctx->priv_data,"rate_control","cbr",0);
            } else av_opt_set(ctx->priv_data,"rc","cbr",0);
        } else {
            ctx->thread_count = 2;
            av_opt_set(ctx->priv_data,"allow_skip_frames","1",0);
        }
        if (avcodec_open2(ctx,codec,nullptr) >= 0) return true;
        avcodec_free_context(&ctx);
        return false;
    }
    void openAudio() {
        auto codec = avcodec_find_encoder(AV_CODEC_ID_AAC);
        require(codec,"aac");
        ctx = avcodec_alloc_context3(codec);
        require(ctx,"memory");
        ctx->flags |= AV_CODEC_FLAG_GLOBAL_HEADER;
        ctx->sample_rate = 48000; ctx->sample_fmt = AV_SAMPLE_FMT_FLTP;
        av_channel_layout_default(&ctx->ch_layout,2);
        ctx->bit_rate = 128000;
        ctx->time_base = {1,48000};
        check(avcodec_open2(ctx,codec,nullptr),"aac");
    }
    void attach(AVFormatContext* out) {
        stream = avformat_new_stream(out,nullptr);
        require(stream,"memory");
        stream->time_base = ctx->time_base;
        if (ctx->codec_type == AVMEDIA_TYPE_VIDEO) stream->avg_frame_rate = ctx->framerate;
        check(avcodec_parameters_from_context(stream->codecpar,ctx),"mux");
    }
    ~Encoder() { avcodec_free_context(&ctx); }
};

struct Output {
    AVFormatContext* out = nullptr;
    AVPacket* packet = av_packet_alloc();
    int packets = 0;
    void connect(std::string url, Encoder& video, Encoder& audio) {
        require(packet,"memory");
        check(avformat_alloc_output_context2(&out,nullptr,"flv",url.c_str()),"mux");
        video.attach(out); audio.attach(out);
        out->flags |= AVFMT_FLAG_FLUSH_PACKETS;
        out->max_interleave_delta = 150000;
        av_opt_set(out->priv_data,"flvflags","no_duration_filesize",0);
        AVDictionary* opts = nullptr;
        av_dict_set(&opts,"rw_timeout","5000000",0);
        av_dict_set(&opts,"tcp_nodelay","1",0);
        int rc = avio_open2(&out->pb,url.c_str(),AVIO_FLAG_WRITE,nullptr,&opts);
        av_dict_free(&opts);
        check(rc,"connect");
        check(avformat_write_header(out,nullptr),"connect");
    }
    void encode(Encoder& enc, AVFrame* frame) {
        check(avcodec_send_frame(enc.ctx,frame),"encode");
        for (;;) {
            int rc = avcodec_receive_packet(enc.ctx,packet);
            if (rc == AVERROR(EAGAIN) || rc == AVERROR_EOF) return;
            check(rc,"encode");
            av_packet_rescale_ts(packet,enc.ctx->time_base,enc.stream->time_base);
            packet->stream_index = enc.stream->index;
            check(av_interleaved_write_frame(out,packet),"network");
            if (out->pb->error) throw "network";
            if (enc.ctx->codec_type == AVMEDIA_TYPE_VIDEO) ++packets;
        }
    }
    ~Output() {
        av_packet_free(&packet);
        if (out) { avio_closep(&out->pb); avformat_free_context(out); }
    }
};

static const char* stage = "capture";
static void run(uintptr_t handle, DWORD pid, int sound, bool software, const std::string& url) {
    Device gpu;
    Encoder video, audio;
    Output output;
    Audio desktop;
    Frame image, pcm;
    stage = "audio";
#ifdef SCREEN_TEST
    if (sound == 2) desktop.tone = true;
    if (sound == 3) { desktop.open(); return; } // test endpoint negotiation, no Start()
#else
    require(sound == 0 || sound == 1,"audio");
#endif
    if (sound == 1) desktop.open();
    stage = "capture";
    bool accelerated = !software && video.openVideo(gpu,true);
    require(accelerated || video.openVideo(gpu,false),"encoder");
    int fps = video.ctx->framerate.num;
    Source source(gpu,handle,pid,fps);
    int width = video.ctx->width, height = video.ctx->height;
    Scaler scaler(gpu,width,height,fps);
    stage = accelerated ? "gpu" : "scale";
    if (accelerated) scaler.setupGPU();
    else {
        image.p->format = AV_PIX_FMT_YUV420P;
        image.p->width = width; image.p->height = height;
        check(av_frame_get_buffer(image.p,32),"memory");
    }
    audio.openAudio();
    pcm.p->sample_rate = 48000; pcm.p->format = AV_SAMPLE_FMT_FLTP;
    pcm.p->nb_samples = audio.ctx->frame_size;
    av_channel_layout_default(&pcm.p->ch_layout,2);
    check(av_frame_get_buffer(pcm.p,0),"memory");

    // Validate a real frame and scaling before opening the relay.
    auto deadline = Clock::now()+5s;
    for (;;) {
        if (auto frame = source.latest()) {
            scaler.scale(frame,accelerated ? nullptr : image.p);
            break;
        }
        require(Clock::now() < deadline,"noframe");
        std::this_thread::sleep_for(10ms);
    }
    source.validate();
    output.connect(url,video,audio);
    stage = "audio";
    desktop.start();
    long long tick=0, sample=0;
    auto start = Clock::now(), report = start;
    int lastCount = 0;
    for (;;) {
        auto now = Clock::now();
        auto elapsed = std::chrono::duration_cast<std::chrono::microseconds>(now-start).count();
        stage = "audio";
        desktop.collect();
        stage = accelerated ? "gpu" : "capture";
        source.validate();
        // Never send an unbounded burst after a blocked network write.
        require(elapsed - tick*1000000/fps < 2000000,"slow");
        if (tick*1000000/fps <= elapsed) {
            tick = std::max(tick,static_cast<long long>(elapsed)*fps/1000000);
            if (auto frame = source.latest()) scaler.scale(frame,accelerated ? nullptr : image.p);
            if (accelerated) {
                av_frame_unref(image.p);
                check(av_hwframe_get_buffer(gpu.pool,image.p,0),"gpu");
                gpu.context->CopyResource((ID3D11Texture2D*)image.p->data[0],scaler.texture.get());
            }
            image.p->pts = tick++;
            output.encode(video,image.p);
        }
        while (sample*1000000/48000 <= elapsed) {
            pcm.p->pts = sample;
            desktop.fill(pcm.p);
            output.encode(audio,pcm.p);
            sample += pcm.p->nb_samples;
        }
        if (output.packets != lastCount && (lastCount == 0 || now-report >= 1s)) {
            lastCount = output.packets; report = now;
            printf("live %s %d\n", video.ctx->codec->name, lastCount);
            fflush(stdout);
        }
#ifdef SCREEN_TEST
        if (elapsed >= 5000000) {
            output.encode(video,nullptr); output.encode(audio,nullptr);
            check(av_write_trailer(output.out),"network");
            return;
        }
#endif
        auto next = std::min(tick*1000000/fps,sample*1000000/48000);
        std::this_thread::sleep_until(start+std::chrono::microseconds(next));
    }
}

int main() {
    try {
        init_apartment(apartment_type::multi_threaded);
        av_log_set_level(AV_LOG_QUIET);
        std::string line, key;
        // The controller assigns the kill-on-close job before sending this one line.
        require(bool(std::getline(std::cin,line)),"input");
        std::istringstream args(line);
        uintptr_t handle; DWORD pid; int audio; bool software;
        require(bool(args >> handle >> pid >> audio >> software >> key),"input");
#ifdef SCREEN_TEST
        require(key == "test","input");
        run(handle,pid,audio,software,"rtmp://127.0.0.1:19463/live/test");
#else
        require(key.size()==35 && key.substr(0,3)=="vrc" && key.find_first_not_of("0123456789abcdef",3)==std::string::npos,"input");
        run(handle,pid,audio,software,"rtmp://topaz.chat/live/"+key);
#endif
        return 0;
    } catch(const char* code) { stage = code; }
    catch(const hresult_error& error) {
        (void)error;
#ifdef SCREEN_TEST
        fprintf(stderr,"HRESULT %08x\n",unsigned(error.code().value));
#endif
    }
    catch(...) { stage = "capture"; }
    printf("error %s\n",stage);
    return 1;
}
