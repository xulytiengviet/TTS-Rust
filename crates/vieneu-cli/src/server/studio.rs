//! Browser-first local Studio. Existing VieNeu model/worker/API, no WebView bundle.
use super::*;
use axum::response::Html;
use std::{io::Write, sync::Mutex};
use tokio::sync::Notify;
use vieneu_tts::{
    DownloadOptions, OrtDownloadFlavor, download_models_with_options,
    default_base_checkpoint_dir, default_codec_dir, load_preset_voice_infos_from_file,
    resolve_onnxruntime_lib, resolve_preset_voices_json, resolve_sea_g2p_dict,
};

pub(super) struct StudioState {
    host: String,
    origin: String,
    ready: AtomicBool,
    downloading: AtomicBool,
    message: Mutex<String>,
    last_seen: Mutex<Instant>,
    shutdown: Notify,
}
const BASE_FILES: &[&str] = &[
    "config.json","denoiser.onnx","speaker_encoder.onnx","onnx_update/config.json",
    "onnx_update/tokenizer.json","onnx_update/vieneu_acoustic_cached.onnx",
    "onnx_update/vieneu_backbone_shared.data","onnx_update/vieneu_decode_step.onnx",
    "onnx_update/vieneu_prefill.onnx","onnx_update/vieneu_v3_heads.npz",
];
const CODEC_FILES: &[&str] = &[
    "codec_browser_onnx_meta.json","moss_audio_tokenizer_decode_full.onnx",
    "moss_audio_tokenizer_decode_shared.data","moss_audio_tokenizer_decode_step.onnx",
    "moss_audio_tokenizer_encode.data","moss_audio_tokenizer_encode.onnx",
];
fn nonempty(p: &Path) -> bool {
    p.metadata().map(|m| m.is_file() && m.len() > 0).unwrap_or(false)
}
fn file_progress(home: &Path) -> (usize,usize) {
    let base = default_base_checkpoint_dir(home);
    let codec = default_codec_dir(home);
    let done = BASE_FILES.iter().filter(|f| nonempty(&base.join(**f))).count()
        + CODEC_FILES.iter().filter(|f| nonempty(&codec.join(**f))).count()
        + (resolve_onnxruntime_lib(home).is_some() as usize)
        + (resolve_sea_g2p_dict(home).is_some() as usize);
    (done, BASE_FILES.len()+CODEC_FILES.len()+2)
}
fn ready(home: &Path) -> bool {
    let (done,total) = file_progress(home);
    done == total && resolve_preset_voices_json(home).is_some()
        && home.join("models/manifest.json").is_file()
}
fn view(state: &ApiState) -> Value {
    let studio = state.studio.as_ref().expect("studio state");
    let (done,total) = file_progress(&state.home);
    json!({
        "ready": studio.ready.load(Ordering::Acquire),
        "downloading": studio.downloading.load(Ordering::Acquire),
        "files_ready": done, "files_total": total,
        "message": studio.message.lock().unwrap_or_else(|e|e.into_inner()).clone(),
        "model_loaded": state.meta.model_loaded.load(Ordering::Acquire),
        "sample_rate": VOICE_SAMPLE_RATE,
    })
}
fn no_cache(mut resp: Response) -> Response {
    let h = resp.headers_mut();
    h.insert(header::CACHE_CONTROL, HeaderValue::from_static("no-store"));
    h.insert(header::X_CONTENT_TYPE_OPTIONS, HeaderValue::from_static("nosniff"));
    h.insert(HeaderName::from_static("referrer-policy"), HeaderValue::from_static("no-referrer"));
    h.insert(HeaderName::from_static("content-security-policy"),
        HeaderValue::from_static("default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; media-src 'self' blob:; img-src 'self' data:; base-uri 'none'; form-action 'none'; frame-ancestors 'none'"));
    resp
}
pub(super) async fn secure_request(state: ApiState, req: Request, next: Next) -> Response {
    let studio = state.studio.as_ref().expect("studio state");
    let host_ok = req.headers().get(header::HOST).and_then(|v|v.to_str().ok()) == Some(studio.host.as_str());
    let origin_ok = match req.headers().get(header::ORIGIN) {
        Some(v) => v.to_str().ok() == Some(studio.origin.as_str()),
        None => true,
    };
    // No cross-origin access, DNS rebinding or unauthenticated API calls. Keep normal
    // upstream API behavior unchanged when using the separate "serve" command.
    if !host_ok || !origin_ok || req.method() == Method::OPTIONS {
        return no_cache(err_json(StatusCode::FORBIDDEN, "Studio chỉ nhận kết nối cùng nguồn localhost."));
    }
    let path = req.uri().path();
    let static_asset = req.method() == Method::GET && matches!(path, "/" | "/studio.css" | "/studio.js" | "/favicon.svg");
    if !static_asset {
        let provided = req.headers().get(header::AUTHORIZATION).and_then(|v|v.to_str().ok())
            .and_then(|s|s.strip_prefix("Bearer "));
        if provided.is_none() || provided != state.api_key.as_deref() {
            return no_cache(err_json(StatusCode::UNAUTHORIZED, "Mở lại Studio qua icon để tạo phiên làm việc."));
        }
        *studio.last_seen.lock().unwrap_or_else(|e|e.into_inner()) = Instant::now();
        if (path.starts_with("/v1/audio/") || path == "/v1/g2p" || path == "/v1/voices/clone")
            && (!studio.ready.load(Ordering::Acquire) || studio.downloading.load(Ordering::Acquire)) {
            return no_cache(err_json(StatusCode::SERVICE_UNAVAILABLE, "Hãy chuẩn bị mô hình trước."));
        }
    }
    no_cache(next.run(req).await)
}
async fn index() -> Html<&'static str> { Html(include_str!("studio/index.html")) }
async fn css() -> impl IntoResponse {
    ([(header::CONTENT_TYPE,"text/css; charset=utf-8")],include_str!("studio/studio.css"))
}
async fn js() -> impl IntoResponse {
    ([(header::CONTENT_TYPE,"application/javascript; charset=utf-8")],include_str!("studio/studio.js"))
}
async fn icon() -> impl IntoResponse {
    ([(header::CONTENT_TYPE,"image/svg+xml")],include_str!("studio/favicon.svg"))
}
async fn status(State(state): State<ApiState>) -> Json<Value> { Json(view(&state)) }
async fn prepare(State(state): State<ApiState>) -> Response {
    let studio = state.studio.as_ref().unwrap().clone();
    if studio.ready.load(Ordering::Acquire) || studio.downloading.swap(true, Ordering::AcqRel) {
        return Json(view(&state)).into_response();
    }
    *studio.message.lock().unwrap_or_else(|e|e.into_inner()) = "Đang tải từ Hugging Face/GitHub chính thức. Có thể mất vài phút.".into();
    let home = state.home.clone();
    tokio::spawn(async move {
        let opts = DownloadOptions {
            include_enhanced:false, include_base:true, custom_hf_repo:None, custom_hf_rev:None,
            hf_endpoint:"https://huggingface.co".to_string(), hf_token:None,
            ort_flavor:OrtDownloadFlavor::Auto,
        };
        let msg = match download_models_with_options(&home, &opts).await {
            Ok(_) if ready(&home) => { studio.ready.store(true, Ordering::Release); "Sẵn sàng. Tổng hợp giọng offline.".to_string() }
            Ok(_) => "Tải đã kết thúc nhưng còn thiếu tệp; hãy thử lại.".to_string(),
            Err(e) => format!("Không tải được: {e}. Hãy kiểm tra mạng và dung lượng đĩa rồi thử lại."),
        };
        *studio.message.lock().unwrap_or_else(|e|e.into_inner()) = msg;
        studio.downloading.store(false, Ordering::Release);
    });
    (StatusCode::ACCEPTED, Json(view(&state))).into_response()
}
async fn quit(State(state): State<ApiState>) -> impl IntoResponse {
    state.studio.as_ref().unwrap().shutdown.notify_one();
    Json(json!({"status":"closing"}))
}
pub(super) fn routes() -> Router<ApiState> {
    Router::new()
        .route("/", get(index)).route("/studio.css",get(css)).route("/studio.js",get(js)).route("/favicon.svg",get(icon))
        .route("/studio/status",get(status)).route("/studio/prepare",post(prepare)).route("/studio/quit",post(quit))
}
pub(crate) async fn run_studio(home: PathBuf) -> Result<(),String> {
    std::fs::create_dir_all(home.join("voices")).map_err(|e|e.to_string())?;
    let catalog = resolve_preset_voices_json(&home).ok_or("Thiếu danh mục giọng đóng gói.")?;
    let infos = load_preset_voice_infos_from_file(&catalog)?;
    let default_voice = infos.iter().find(|i|i.is_default).map(|i|i.id.clone())
        .unwrap_or_else(||"hai_dang".to_string());
    let listener = tokio::net::TcpListener::bind(("127.0.0.1",0)).await.map_err(|e|e.to_string())?;
    let host = listener.local_addr().map_err(|e|e.to_string())?.to_string();
    let origin = format!("http://{host}");
    let token = uuid::Uuid::new_v4().simple().to_string();
    let initial_ready = ready(&home);
    let studio = Arc::new(StudioState{
        host,origin:origin.clone(),ready:AtomicBool::new(initial_ready),downloading:AtomicBool::new(false),
        message:Mutex::new(if initial_ready {"Sẵn sàng. Tổng hợp giọng offline.".into()} else {"Lần đầu cần tải model Base và ONNX CPU nếu chưa có.".into()}),
        last_seen:Mutex::new(Instant::now()),shutdown:Notify::new(),
    });
    let loaded = Arc::new(AtomicBool::new(false));
    let tx = spawn_engine_worker(None, EngineReloadConfig{
        home:home.clone(),variant:ModelVariant::Base,threads:0,want_cuda:false,idle_timeout_secs:20,
    },loaded.clone());
    let state = ApiState {
        home,api_key:Some(token.clone()),studio:Some(studio.clone()),tx,
        meta:Arc::new(ServerMeta{model_name:VOICE_MODEL.to_string(),backend_label:"ONNX / CPU".into(),default_voice,preset_infos:infos,idle_timeout_secs:20,model_loaded:loaded}),
    };
    let app = build_router(state);
    // The private launcher reads the fragment from its child process pipe, never from a public URL query.
    println!("STUDIO_URL={origin}/#{token}");
    std::io::stdout().flush().map_err(|e|e.to_string())?;
    axum::serve(listener,app).with_graceful_shutdown(async move {
        tokio::select! {
            _ = studio.shutdown.notified() => {},
            _ = tokio::signal::ctrl_c() => {},
            _ = async {
                loop {
                    tokio::time::sleep(Duration::from_secs(30)).await;
                    if !studio.downloading.load(Ordering::Acquire)
                        && studio.last_seen.lock().unwrap_or_else(|e|e.into_inner()).elapsed() > Duration::from_secs(600) { break; }
                }
            } => {},
        }
    }).await.map_err(|e|e.to_string())
}

#[cfg(test)]
mod tests {
    use super::*;
    use tower::ServiceExt;
    fn fixture() -> ApiState {
        let (tx,_rx)=mpsc::channel(1);
        ApiState {
            home:std::env::temp_dir().join("tts-studio-security-test"),
            api_key:Some("test-key".into()),tx,
            studio:Some(Arc::new(StudioState{host:"127.0.0.1:12345".into(),origin:"http://127.0.0.1:12345".into(),ready:AtomicBool::new(false),downloading:AtomicBool::new(false),message:Mutex::new("test".into()),last_seen:Mutex::new(Instant::now()),shutdown:Notify::new()})),
            meta:Arc::new(ServerMeta{model_name:VOICE_MODEL.into(),backend_label:"CPU".into(),default_voice:"hai_dang".into(),preset_infos:vec![],idle_timeout_secs:20,model_loaded:Arc::new(AtomicBool::new(false))}),
        }
    }
    #[tokio::test]
    async fn localhost_only_auth_and_readiness() {
        let app=build_router(fixture());
        for (host,origin,auth,path,expected) in [
            ("127.0.0.1:12345",None,None,"/",StatusCode::OK),
            ("evil.example",None,None,"/",StatusCode::FORBIDDEN),
            ("127.0.0.1:12345",Some("https://evil.example"),Some("Bearer test-key"),"/studio/status",StatusCode::FORBIDDEN),
            ("127.0.0.1:12345",None,None,"/studio/status",StatusCode::UNAUTHORIZED),
            ("127.0.0.1:12345",None,Some("Bearer test-key"),"/studio/status",StatusCode::OK),
            ("127.0.0.1:12345",None,Some("Bearer test-key"),"/v1/audio/speech",StatusCode::SERVICE_UNAVAILABLE),
        ] {
            let mut req=axum::http::Request::builder().uri(path).header(header::HOST,host);
            if path=="/v1/audio/speech" {req=req.method(Method::POST);}
            if let Some(o)=origin {req=req.header(header::ORIGIN,o);}
            if let Some(a)=auth {req=req.header(header::AUTHORIZATION,a);}
            let resp=app.clone().oneshot(req.body(Body::empty()).unwrap()).await.unwrap();
            assert_eq!(resp.status(),expected,"{path}");
            assert!(!resp.headers().contains_key(header::ACCESS_CONTROL_ALLOW_ORIGIN));
        }
    }
}
