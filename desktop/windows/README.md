# TTS-Rust Studio Local 0.2.0 — Windows x64, dưới 11 MB

Một icon mở dashboard ngay trong Chrome/Edge hoặc trình duyệt mặc định đã cài. Không Electron, WebView2, Python, Node.js, .NET runtime đóng gói hay cloud TTS. Lõi VieNeu-TTS-Rust v3 Turbo, SEA-G2P và ONNX CPU chạy **trên máy tính**.

## Sử dụng
1. Tải **TTS-Rust-Studio-Setup-x64.exe** ở [Releases](https://github.com/xulytiengviet/TTS-Rust/releases), cùng `SHA256SUMS.txt` và `build-report.json`.
2. Cài đặt không cần admin. Mở icon **TTS-Rust Studio**. Trình duyệt tự mở dashboard, không cần nhập IP, API key hay cài server.
3. Lần đầu nhấn **Tải mô hình** sau khi xác nhận: Base VieNeu v3 Turbo, MOSS codec 48 kHz, từ nguồn chính thức. ONNX CPU được tải nếu bộ cài Lite không chứa DLL. Cần Internet và vài GB trống cho lần đầu; sau đó tổng hợp/clone offline.
4. Chọn một trong 25 giọng, nhập văn bản, tạo giọng, nghe và lưu WAV. Nhân bản từ WAV có quyền sử dụng, lưu/xóa hồ sơ cá nhân trên PC. Chọn **Thoát ứng dụng** để dừng server.

## Tối ưu dung lượng thật
- Chặn phát hành nếu installer >= **11.000.000 byte** (11 MB thập phân, khoảng 10,49 MiB). Launcher C# dùng .NET Framework 4.x có sẵn trên Windows 10 22H2/11; giới hạn < 200 KB.
- HTML/CSS/JS và SVG được nhúng vào lõi Rust, không tải CDN, không gói trình duyệt.
- Build tối ưu upstream, LZMA2 (Inno Setup), chỉ runtime CPU và CRT app-local cần thiết. Thử bộ cài Full trước; nếu vẫn >= 11 MB, bỏ DLL ONNX từ bộ cài và tải chính thức ở lần đầu. Nếu vẫn quá kích thước, CI thất bại, không phát hành.
- 11 MB chỉ là giới hạn **tệp tải xuống**, không phải dung lượng ứng dụng giải nén, runtime tải thêm, model hoặc RAM. Trọng số có thể lớn hơn 1 GB; không đánh đổi chất lượng bằng việc giả định lượng tử hóa mới.
- Báo cáo ghi kích thước thực của installer, launcher, frontend, Rust engine, thư mục đã giải nén trước tải model, ONNX có đóng gói hay không, chữ ký, scan và kiểm thử CPU. Không tuyên bố đạt cap trước khi đo.
- Worker giữ model ấm khi dùng liên tục, tự giải phóng RAM sau 20 giây không có yêu cầu. Server tự dừng sau khoảng 10 phút không có yêu cầu xác thực (trừ khi đang tải), hoặc nút Thoát. Browser đóng tab không tắt ngay Rust.

## Local và bảo mật
- Bind **127.0.0.1** cổng ngẫu nhiên, không truy cập từ mạng LAN. Phiên ngẫu nhiên Bearer, kiểm tra Host/Origin, không CORS cross-origin, CSP và no-store. Token nằm trong fragment URL (không gửi trong HTTP query) và tệp URL phiên tạm trong thư mục cài của người dùng; tệp được xóa khi launcher thoát bình thường. Không chia sẻ URL phiên.
- Text và WAV mẫu không gửi cloud. Chỉ tải model/runtime từ nguồn chính thức bằng HTTPS. Revision Base/codec lấy từ dự án gốc; manifest SHA256 cục bộ không phải chứng thư độc lập.
- Không chỉnh Defender, không UPX, không chạy quyền admin. Có thể ký Authenticode nếu dự án cung cấp chứng thư tin cậy; chưa ký có thể bị SmartScreen cảnh báo. Không cam kết không bao giờ bị cảnh báo antivirus.
- File `models/` và `voices/` nằm trong thư mục cài đặt người dùng, được giữ lại khi gỡ cài đặt; kiểm tra/chủ động xóa khi muốn giải phóng dung lượng hoặc xóa hồ sơ giọng. Log cục bộ `studio.log`. 
- CLI `vieneu serve` gốc giữ nguyên hành vi; chế độ Studio là lệnh riêng. API phục vụ Studio dùng bearer token, không phải server công khai.

## CI và phát hành
[Windows Local Browser Studio Actions](https://github.com/xulytiengviet/TTS-Rust/actions/workflows/windows-desktop.yml) chạy Rust unit tests (bao gồm auth/Host/Origin), launcher và HTTP smoke, cài/gỡ, giới hạn size, kiểm thử model thật (giọng có sẵn + nhân bản giọng từ mẫu tổng hợp thử nghiệm). Preview chỉ được xuất bản sau kiểm thử model. Cần tiếp tục kiểm tra trên PC Windows 10/11 thực tế, chất lượng nhiều giọng và chữ ký trước khi công nhận stable.

Nguồn gốc: [VieNeu-TTS-Rust](https://github.com/vuisme/VieNeu-TTS-Rust) và [VieNeu-TTS](https://github.com/pnnbao97/VieNeu-TTS). Giữ bản quyền Apache-2.0 và notices runtime phân phối.
