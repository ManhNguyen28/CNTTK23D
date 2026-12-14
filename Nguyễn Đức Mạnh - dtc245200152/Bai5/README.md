# Bài 5 - Giao tiếp giữa các dịch vụ với gRPC

Gồm hai solution (.NET 10):

| Thư mục | Nội dung | Cổng |
|---------|----------|------|
| `CalcGrpc/` | Ví dụ CalcGrpc: 4 phép tính unary, lỗi, deadline, hủy, server streaming bảng cửu chương | máy chủ 5200 |
| `GrpcSubmissionSystem/` | EduSubmit gRPC: REST nhận bài gọi dịch vụ chấm bằng gRPC, đo JSON/Protobuf, BT1 `GetSubmissionHistory` | Grading 5101, API 5000 |
| `images/` | Ảnh terminal của từng bước khi chạy thật | |

```
Bai5/
├─ README.md
├─ images/
├─ CalcGrpc/
│  ├─ CalcGrpc.slnx
│  └─ src/
│     ├─ CalcGrpcService/   (web: Protos/calculator.proto, Services/CalculatorService.cs, Program.cs, appsettings.json có Kestrel Http2)
│     └─ CalcGrpcClient/    (console: kênh, client, các ca lỗi, streaming)
└─ GrpcSubmissionSystem/
   ├─ GrpcSubmissionSystem.slnx
   ├─ requests.http         (10 ca REST ở cổng 5000)
   └─ src/
      ├─ Grading.GrpcService/    (web, gRPC server: Protos/grading.proto, GradingService, GradingStore cho BT1)
      ├─ Submission.GrpcApi/     (web, REST cho bên ngoài + gRPC client vào trong)
      └─ Submission.GrpcClient/  (console, gọi gRPC trực tiếp, BT1, đo kích thước)
```

## 1. Cách chạy

### CalcGrpc

```powershell
cd CalcGrpc
dotnet build CalcGrpc.slnx
# Cửa sổ 1
dotnet run --project src/CalcGrpcService --urls http://localhost:5200
# Cửa sổ 2
dotnet run --project src/CalcGrpcClient -- http://localhost:5200
```

Kết quả: [calc-b6-b8-may-khach.png](images/calc-b6-b8-may-khach.png), log máy chủ: [calc-b5-may-chu-5200.png](images/calc-b5-may-chu-5200.png).

### EduSubmit gRPC

```powershell
cd GrpcSubmissionSystem
dotnet build GrpcSubmissionSystem.slnx
# Cửa sổ 1: dịch vụ chấm (gRPC, HTTP/2)
dotnet run --project src/Grading.GrpcService --urls http://localhost:5101
# Cửa sổ 2: API nộp bài (REST)
dotnet run --project src/Submission.GrpcApi --urls http://localhost:5000
# Cửa sổ 3: gửi bài
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
# hoặc gọi gRPC trực tiếp + BT1 + đo byte
dotnet run --project src/Submission.GrpcClient -- http://localhost:5101
```

Kết quả: [edu-e5-e6-nop-bai.png](images/edu-e5-e6-nop-bai.png), [edu-e3-grading-5101.png](images/edu-e3-grading-5101.png), [edu-e7-grpc-truc-tiep-do-byte.png](images/edu-e7-grpc-truc-tiep-do-byte.png). Các ca REST khác trong `GrpcSubmissionSystem/requests.http`.

## 2. Năm câu hỏi thiết kế gRPC cho EduSubmit

1. **Ranh giới.** Máy khách bên ngoài chỉ thấy REST của `Submission.GrpcApi`. Lời gọi `Submission.GrpcApi` → `Grading.GrpcService` là giao tiếp nội bộ. Sinh viên cần biết điểm ngay khi nộp nên dùng RPC đồng bộ (unary).
2. **Thủ tục.** `rpc GradeSubmission` kiểu unary (một bài nộp, một kết quả). BT1 thêm `rpc GetSubmissionHistory` cũng unary, trả danh sách bằng `repeated GradeRecord`.
3. **Thông điệp.** Vào: `submission_id = 1`, `assignment_id = 2`, `student_id = 3`, `answer_text = 4`. Ra: `submission_id = 1`, `score = 2`, `feedback = 3`, `grader = 4`. Số thứ tự là định danh trên dây nên giữ cố định.
4. **Lỗi và thời gian.** Mọi lời gọi nội bộ có deadline 3 giây. Dịch vụ chấm tắt hoặc quá hạn thì API bắt `RpcException` và trả **503** cho máy khách, không để lộ lỗi 500. Thiếu `answerText` thì trả 400 trước khi gọi gRPC.
5. **Kết nối.** `GrpcChannel` tới `http://localhost:5101` đọc từ `appsettings.json` (`GradingUrl`), đăng ký `AddSingleton` để dùng chung một kênh. File `.proto` nằm trong `Grading.GrpcService`; API và console trỏ tới cùng file đó với `GrpcServices="Client"`.

## 3. Vì sao `GrpcServices="Server"` và `"Client"`

`Grpc.Tools` đọc file `.proto` khi build và sinh mã vào `obj/` ([calc-b3-ma-sinh-tu-proto.png](images/calc-b3-ma-sinh-tu-proto.png)):

- `"Server"` sinh lớp cơ sở `Calculator.CalculatorBase` / `GradingService.GradingServiceBase`. Máy chủ kế thừa và `override` từng thủ tục, chỉ viết phần nghiệp vụ.
- `"Client"` sinh `Calculator.CalculatorClient` / `GradingService.GradingServiceClient` có các phương thức `AddAsync`, `GradeSubmissionAsync`... Máy khách không thấy lớp cơ sở.
- Cả hai đều sinh lớp message (`CalcRequest`, `GradeSubmissionRequest`...).

Máy khách `Include` thẳng file `.proto` của máy chủ (`..\Grading.GrpcService\Protos\grading.proto`) nên chỉ có **một** bản hợp đồng; sửa một chỗ, build lại là hai phía cùng thay đổi. Đặt nhầm `"Server"` ở API thì build lỗi vì không có `GradingServiceClient`.

Máy chủ cần thêm khối Kestrel `"Protocols": "Http2"` trong `appsettings.json`: chạy `http://` không TLS thì Kestrel mặc định không nhận HTTP/2, máy khách báo `HTTP_1_1_REQUIRED`.

## 4. Số đo JSON và Protobuf

Đo bằng `Submission.GrpcClient` với cùng một bài nộp (câu trả lời 60 ký tự). Protobuf tính cả 5 byte khung gRPC.

| Đo | REST/JSON | gRPC/Protobuf | Tỉ lệ |
|----|-----------|---------------|-------|
| Yêu cầu | 134 B | 79 B | 59% |
| Phản hồi | 127 B | 84 B | 66% |
| Tổng | 261 B | 163 B | 62% |

Giải thích: JSON gửi kèm **tên trường** (`"submissionId"`, `"answerText"`...) dạng văn bản, số cũng là chữ. Protobuf chỉ gửi **số thứ tự trường** + kiểu (1 byte, vd `08` là trường 1 kiểu varint) và số dạng nhị phân, nên nhỏ hơn. Phần câu trả lời 60 ký tự thì hai bên như nhau, nên khoảng cách không lớn hơn được. Khi tính cả header HTTP/2 và khung, khoảng cách hẹp lại; chạy trên cùng một máy với gói nhỏ thì gRPC **không** nhanh hơn rõ. Lợi thế chỉ hiện ra khi qua mạng thật, gọi nhiều song song, thông điệp lớn hoặc streaming.

## 5. API bên ngoài và API bên trong

| | Bên ngoài: `Submission.GrpcApi` | Bên trong: `Grading.GrpcService` |
|--|-------------------------------|----------------------------------|
| Người gọi | Trình duyệt, mobile, PowerShell, REST Client | Chỉ dịch vụ khác có client sinh từ `.proto` |
| Công nghệ | REST, HTTP/1.1, JSON | gRPC, HTTP/2, Protobuf nhị phân |
| Hợp đồng | Đường dẫn + JSON | `grading.proto`, kiểm kiểu lúc build |
| Thử | `requests.http`, curl | `Submission.GrpcClient` (trình duyệt nhận 400 "HTTP/2 only") |

Luồng: máy khách gửi JSON → API đổi thành `GradeSubmissionRequest` (Protobuf) → gọi gRPC tới 5101 → nhận `GradeSubmissionReply` → đổi lại thành JSON trả máy khách. gRPC không thay REST: REST giữ cửa trước, gRPC lo việc phía sau.

## 6. Phá thử

Cột "Dự đoán" em ghi trước khi chạy. Ảnh: [calc-pha-thu.png](images/calc-pha-thu.png), [edu-e8-pha-thu.png](images/edu-e8-pha-thu.png).

| # | Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|----------|---------|--------------|------------|
| 1 | Tắt `Grading.GrpcService` rồi gửi bài | Em nghĩ API sẽ bị lỗi 500 vì không gọi được gRPC; sau khi bọc try/catch thì đoán ra 503 | 503 "Dich vu cham bai khong phan hoi", detail `gRPC Unavailable: Error connecting to subchannel.` | Dịch vụ nội bộ chết, API bắt `RpcException` và báo rõ |
| 2 | Xóa khối `Kestrel` trong appsettings của CalcGrpcService | Em đoán máy chủ vẫn chạy nhưng máy khách báo lỗi giao thức, vì http:// không có TLS | `Internal` ... `HTTP_1_1_REQUIRED` | Không TLS thì Kestrel không nhận HTTP/2, phải ép `Http2` |
| 3 | Mở `http://localhost:5101` (hoặc 5200) như trình duyệt | Em nghĩ trang trắng hoặc lỗi, vì trình duyệt gửi HTTP/1.1 còn dịch vụ chỉ nhận HTTP/2 | 400 "An HTTP/1.x request was sent to an HTTP/2 only endpoint." | Dịch vụ gRPC chỉ nói HTTP/2, không phục vụ trình duyệt |
| 4 | Tắt CalcGrpcService rồi chạy máy khách | Em đoán ra lỗi kết nối, không phải InvalidArgument vì chưa tới được logic chia | `Unavailable` "Error connecting to subchannel." | Máy chủ không nhận kết nối, khác với lỗi nghiệp vụ `InvalidArgument` |
| 5 | Gửi bài thiếu `answerText` | Em nghĩ sẽ bị 500 vì gán null cho chuỗi Protobuf, nên thêm kiểm tra để trả 400 | 400 "Can studentId va answerText." (code giáo trình: 500 ArgumentNullException) | Đã sửa: kiểm tra trước khi tạo message Protobuf |
| 6 | `Divide(10, 0)` | Ra `InvalidArgument` vì máy chủ chủ động ném RpcException | `InvalidArgument - Khong the chia cho 0.` | Máy chủ ném `RpcException`, mã và thông điệp đến nguyên vẹn |
| 7 | Luồng bảng 9 với deadline 700 ms, mỗi dòng 200 ms | 700 / 200 ≈ 3,5 nên em đoán nhận 3 hoặc 4 dòng rồi DeadlineExceeded | 4 dòng rồi `DeadlineExceeded` | Deadline cắt giữa luồng, máy chủ dừng nhờ `context.CancellationToken` |
| 8 | `MultiplicationTable(10)` | Bị từ chối vì bảng cửu chương chỉ 1–9 | `InvalidArgument - So phai tu 1 den 9.` | Máy chủ kiểm tra dữ liệu vào |
| 9 | JSON hỏng / thiếu Content-Type / GET `/api/submissions` | Giống Bài 2: 400, 415, 405 | 400 / 415 / 405 | Phần REST giống Bài 2 |

## 7. Bài tập BT1: GetSubmissionHistory

Hợp đồng đúng tên và số thứ tự đề cho (`HistoryRequest.student_id = 1`, `HistoryReply.student_id = 1`, `repeated GradeRecord records = 2`, `GradeRecord` 1..6). Mỗi lần chấm, `GradingService` ghi một `GradeRecord` vào `GradingStore` (singleton). `GetSubmissionHistory` lọc theo `student_id`; `student_id` rỗng thì `InvalidArgument "Thieu student_id."`. Gọi trực tiếp: `Submission.GrpcClient`; qua REST: `GET /api/students/{studentId}/history`. Mã bài nộp ở API tăng dần 1001, 1002... để lịch sử phân biệt được.
