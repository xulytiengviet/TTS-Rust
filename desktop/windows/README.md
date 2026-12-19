# TTS-Rust Studio 0.1.0 — Windows x64 Preview

Ứng dụng WinForms tiếng Việt cho VieNeu-TTS v3 Turbo (48 kHz). Giữ nguyên lõi Rust, SEA-G2P, ONNX CPU và các giọng dựng sẵn của dự án gốc. Đây là giao diện Desktop mới, không thay thế CLI/API.

## Dùng trên PC

1. Vào [Releases](https://github.com/xulytiengviet/TTS-Rust/releases) và mở bản **Desktop preview** mới nhất, tải đúng `TTS-Rust-Studio-Setup-x64.exe` cùng `SHA256SUMS.txt` và `build-report.json`. Nếu chưa có bản phát hành, xem [Windows Desktop Actions](https://github.com/xulytiengviet/TTS-Rust/actions/workflows/windows-desktop.yml).
2. Kiểm tra SHA-256, chữ ký số (nếu có). Cài như ứng dụng Windows bình thường, không cần admin, không tắt Microsoft Defender hoặc SmartScreen.
3. Mở icon **TTS-Rust Studio** trên Desktop. Dán văn bản hoặc mở TXT UTF-8, chọn giọng, bấm **Tạo giọng đọc**. Lần đầu xác nhận tải model Base và codec từ kho chính thức; dung lượng trọng số lớn, có thể trên 1 GB. Cần Internet và nên để trống vài GB. Sau lần đầu, chạy TTS offline. Không cần API key.
4. Nghe, dừng, lưu WAV PCM mono 16-bit 48 kHz. Tối đa 6.000 ký tự/lượt, tự chia đoạn, ghép WAV; đoạn quá dài có thể cần nhiều thời gian. Tùy chọn nhân bản từ WAV có phép sử dụng; khuyến nghị mẫu sạch 3,5–5 giây.

## Thiết kế

- Windows 10 2004/22H2, Windows 11 x64; dùng .NET Framework 4.x có sẵn trên Windows (khuyến nghị 4.8/4.8.1), không gói Electron, WebView2, Node, Python, PyTorch, FFmpeg hoặc CUDA.
- Một bộ cài EXE và một icon. Bên trong cài dashboard EXE, Rust binary, CPU ONNX Runtime, CRT app-local, catalog giọng và giấy phép. Không nhét trọng số AI vào EXE; không là ứng dụng single-binary.
- Giao tiếp với Rust worker qua stdin/stdout JSON-lines, không mở cổng mạng, không thực thi shell. Worker thoát sau mỗi lượt để giải phóng RAM; đổi lại cần nạp lại model ở lượt kế tiếp.
- Model Base + codec ở thư mục `models/` trong thư mục cài đặt, giữ lại khi gỡ cài đặt để khỏi tải lại. Tệp âm thanh tạm trong AppData và được dọn khi đóng bình thường; nếu tắt cưỡng bức có thể còn tệp tạm. Không gửi văn bản hay giọng mẫu lên cloud.
- Bộ tải model dùng các revision đã ghim của upstream cho Base/codec; manifest SHA-256 là kiểm kê cục bộ, không phải chứng thực độc lập. Nếu model hỏng, thoát app, đổi tên thư mục models rồi tải lại.

## Mức nghiệm thu

| Hạng mục | Yêu cầu |
|---|---|
| Dashboard | <= 1 MiB (chặn build vượt ngưỡng) |
| Bộ cài | <= 60 MiB, không tính trọng số (chặn build vượt ngưỡng) |
| Kiểm thử | Rust workspace tests, test chia đoạn/ghép WAV, khởi động UI, giao thức stdio, cài/gỡ tự động |
| Suy luận thật | Luồng Windows Desktop mặc định chạy download + worker CPU + ghép WAV, kiểm tra định dạng/dung lượng |
| Bảo mật | Không quyền admin, không UPX, không chỉnh antivirus, SHA256SUMS và build-report; scan Defender nếu runner hỗ trợ |
| Chữ ký | Authenticode tùy chọn; bản chưa ký là preview, có thể có cảnh báo SmartScreen và không được quảng cáo là bảo đảm sạch 100% |

Số liệu dung lượng/thời gian thực tế chỉ có khi CI chạy thành công. Cần kiểm thử thủ công trên PC Windows 10/11 sạch, nghe chất lượng các giọng, thử clone và kiểm tra phần mềm bảo mật trước khi đánh dấu bản ổn định.

## Build / phát hành

GitHub Actions Windows Desktop tự build khi thay đổi phần Desktop trên main. Workflow dispatch cho phép bật/tắt kiểm thử model (mặc định bật) và xuất bản preview. Tệp artifact chứa EXE, hash và báo cáo. Không phát hành preview nếu tắt kiểm thử model hoặc build lỗi.

Có thể ký bằng chứng thư code-signing tin cậy: cấu hình secrets `WINDOWS_SIGN_PFX_BASE64`, `WINDOWS_SIGN_PFX_PASSWORD` nếu chứng thư cho phép PFX xuất được. Với chứng thư/hardware token không thể export, cần thay bước ký bằng dịch vụ ký phù hợp. Không dùng chứng thư tự ký làm chứng nhận công khai.

Nguồn: [VieNeu-TTS-Rust](https://github.com/vuisme/VieNeu-TTS-Rust) và [VieNeu-TTS](https://github.com/pnnbao97/VieNeu-TTS). Giữ giấy phép Apache-2.0 của mã nguồn gốc cùng notices của các runtime phân phối; trọng số lấy trực tiếp từ nguồn công bố.
