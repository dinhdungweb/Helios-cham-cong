# HELIOS Attendance Sync

App Windows MVP theo `PLAN_Tich_Hop_May_Cham_Cong_Web.md`.

Project dùng một executable duy nhất:

```text
HeliosAttendanceSync.exe
```

- Mở bình thường: chạy giao diện quản lý.
- Windows Service gọi với `--service`: chạy nền tự động theo chu kỳ đã cấu hình trên UI.
- Nếu service chưa cài, app sẽ hỏi cài service và tự bật UAC quyền Administrator.

## Chạy app giao diện

Nếu máy chưa có .NET SDK, cài local trong thư mục project:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\setup-dotnet.ps1
```

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\run-app.ps1
```

## Build

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

## Publish app hợp nhất

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish-app.ps1
```

Gửi người dùng tệp `publish\HOFFICE-win-x86.zip`. Khi mở `HeliosAttendanceSync.exe` lần đầu, app hỏi cài vào
`%LocalAppData%\Programs\HOFFICE` (không cần quyền Administrator) và tạo biểu tượng **HOFFICE** trên Desktop
và Start menu. Các lần sau mở app bằng biểu tượng đó. Để cập nhật, mở exe của bản mới và chọn **Có**. Nếu
service nền đã được cài, Windows sẽ hỏi quyền Administrator để dừng service, thay file và đăng ký lại service.

## Cài Windows Service

Trong app, mở **Hỗ trợ** và chọn **Cài hoặc cập nhật dịch vụ**. Windows sẽ hỏi quyền Administrator, chọn Yes.

Hoặc mở PowerShell bằng quyền Administrator:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1
```

Service name: `HeliosAttendanceSyncService`.

Script sẽ đăng ký:

```text
publish\hoffice\HeliosAttendanceSync.exe --service
```

## Dữ liệu local

App và service dùng chung thư mục:

```text
C:\ProgramData\HELIOS Attendance Sync
```

Database SQLite:

```text
C:\ProgramData\HELIOS Attendance Sync\attendance_sync.db
```

## Adapter thiết bị hiện tại

App đọc máy ZK/Ronald Jack qua ZK SDK COM `zkemkeeper.CZKEM`.

- Tab Thiết bị có trường `Loại máy`: `ZK / Ronald Jack`, `Soyal`, `Morpho Sigma`, `Somac`, `CSV / Excel`, `API HTTP`.
- Bản hiện tại đọc thật cho `ZK / Ronald Jack`; các loại còn lại đã có chỗ chọn nhưng sẽ báo `chưa hỗ trợ` cho tới khi bổ sung SDK/giao thức tương ứng.
- `Kiểm tra kết nối` dùng SDK ZK thật, không chỉ mở port TCP.
- `Lấy log từ máy` đọc log bằng `ReadGeneralLogData` và `SSR_GetGeneralLogData`.
- Publish mặc định là `win-x86` để tương thích với driver ZK 32-bit thường đi kèm các phần mềm chấm công.
- Tab Hỗ trợ có nút `Cài driver`: với `ZK / Ronald Jack`, app tự tìm `zkemkeeper.dll`, bật UAC và đăng ký SDK; nếu không tìm thấy thì mở hộp thoại để chọn file DLL. Các loại máy khác sẽ báo rõ là cần bổ sung SDK/giao thức của hãng.

Máy cài app cần có driver ZK SDK/`zkemkeeper.dll` đã được đăng ký COM. Nếu app báo thiếu `zkemkeeper.CZKEM`, bấm `Cài driver`. Để triển khai dễ hơn, có thể đặt `zkemkeeper.dll` cùng thư mục với `HeliosAttendanceSync.exe` hoặc trong thư mục `drivers` cạnh file exe.

## Đóng gói driver sẵn

Project có sẵn thư mục `src\Helios.Attendance.App\Drivers` và khi publish sẽ copy thành thư mục `drivers` cạnh `HeliosAttendanceSync.exe`.

Nếu có quyền phân phối SDK của nhà cung cấp, copy cả thư mục driver vào một trong các vị trí:

```text
src\Helios.Attendance.App\Drivers\zk
src\Helios.Attendance.App\Drivers\dtc
src\Helios.Attendance.App\Drivers\zkteco
src\Helios.Attendance.App\Drivers\ronald-jack
```

Không chỉ copy riêng `zkemkeeper.dll`; hãy copy cả các DLL đi kèm trong cùng thư mục SDK. Các file DLL/OCX proprietary đang được `.gitignore` để tránh push nhầm lên GitHub.

Fallback dữ liệu mẫu vẫn còn cho môi trường test: copy `samples\sample_logs.csv` vào `C:\ProgramData\HELIOS Attendance Sync\sample_logs.csv`.

## Bản macOS

HOFFICE cho macOS dùng Avalonia và .NET 10, cùng SQLite và API với bản Windows.
Tải đúng gói `publish/osx-arm64/HOFFICE-osx-arm64.zip` cho Apple Silicon hoặc tự đóng
gói bản Intel bằng lệnh bên dưới. Giải nén, đưa `HOFFICE.app` vào Applications và
mở app. Runtime đã đi kèm gói. Bản đóng gói cục bộ dùng chữ ký ad hoc và chưa
được Apple notarize để phân phối.

### Thiết lập

1. Mở **Thiết bị**, nhập đúng mã thiết bị, mã cửa hàng, IP, cổng (thường là 4370)
   và mật khẩu kết nối nếu có. Cho phép HOFFICE truy cập Local Network nếu macOS hỏi.
2. Bấm **Kiểm tra kết nối** để xác thực và xem số bản ghi thiết bị báo. Bấm
   **Lấy log từ máy** để tải log vào hàng đợi. Adapter thực hiện đọc qua TCP cho firmware ZK Standalone
   trả về bản ghi 16 hoặc 40 byte. Thiết bị dùng UDP, chế độ push hoặc định dạng
   khác cần adapter tương ứng.
3. Trong **Log chờ**, có thể dùng **Nhập CSV** với định dạng của `samples/sample_logs.csv`. App tạo
   thiết bị nguồn CSV cho mã chưa có, giữ nguyên giờ trong tệp và thêm log vào
   SQLite. Nhập lại tệp gộp các bản ghi giống nhau còn trong hàng đợi. API xử lý
   bản ghi trùng đã gửi trước đó.
4. Mở **API và lịch đồng bộ** để lưu cấu hình API. Trong **Log chờ**, chọn một
   dòng để **Sửa giờ** hoặc **Đẩy log đã chọn**. Dùng **Đẩy toàn bộ log chờ**
   để gửi cả hàng đợi, kể cả những dòng nằm ngoài kết quả tìm kiếm.
5. Có thể bật **Tự động gửi log chờ** trong **Lịch đồng bộ**. Đóng cửa sổ vẫn
   chạy lịch, nhấp biểu tượng Dock để mở lại và
   dùng **Command-Q** để thoát. Để app tự mở khi đăng nhập, thêm HOFFICE vào
   **System Settings → General → Login Items & Extensions**. Máy cần thức và
   còn kết nối mạng để thực hiện đồng bộ theo lịch.

SQLite nằm trong `~/Library/Application Support/HELIOS Attendance Sync`.
Giờ từ máy chấm công và CSV được gửi dưới dạng giờ địa phương theo hợp đồng API
hiện tại. Hãy đặt múi giờ Mac theo múi giờ thực tế của máy chấm công.

### Đóng gói từ source

Trên macOS, cài SDK .NET 10 rồi chạy:

```bash
./scripts/publish-mac.sh         # Kiến trúc của Mac hiện tại
./scripts/publish-mac.sh x86_64  # Gói riêng cho Mac Intel
```

Script tạo cả `HOFFICE.app` và tệp ZIP trong `publish/osx-arm64` hoặc
`publish/osx-x64`. Nếu SDK nằm ngoài PATH, truyền đường dẫn `dotnet` bằng
`DOTNET_BIN`. Bản Windows vẫn build qua solution và script PowerShell ở trên.

### Gửi log lên 1Office

Trên Windows hoặc macOS, vào **API và lịch đồng bộ** và dán URL kết nối chấm
công lấy từ cài đặt 1Office. HOFFICE nhận diện các URL kết thúc bằng
`/timekeep/attendance/service`. Nhập **Mã bảo mật 1Office (key)** nếu URL chưa có
`?key=...`, rồi lưu cấu hình. **Kiểm tra API** gửi một mảng rỗng để kiểm tra phản hồi
mà không tạo bản ghi chấm công. Một máy chủ có thể từ chối mảng rỗng.

App gửi `key` và `data` bằng form URL-encoded. Tên thiết bị được dùng cho
`machine_code` (dùng mã thiết bị nếu tên trống). Mã chấm công trong `code` phải
chuyển được thành số nguyên.
Mỗi yêu cầu gửi tối đa 300 log và cách yêu cầu trước ít nhất 15 giây trên cùng
cơ sở dữ liệu. Khi 1Office trả `error: 0`, app ghi nhận lô đã gửi để các lần
đọc lùi không gửi lại. Nếu máy chủ báo lỗi, lô vẫn nằm trong **Log chờ**.

Các URL API khác tiếp tục dùng định dạng HOFFICE hiện tại. Ô token xuất hiện
cho các URL này và có thể để trống.
