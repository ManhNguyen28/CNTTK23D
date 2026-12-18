# Bài 6 - Hàng đợi RabbitMQ và Worker

Gồm hai solution (.NET 10, RabbitMQ.Client 7.2.2):

| Thư mục | Nội dung | Tiến trình chạy |
|---------|----------|-----------------|
| `TaskQueueDemo/` | Ví dụ cơ bản (PI 6.2): bên gửi console, bên nhận Worker Service, ack/nack, prefetch, luyện tập mức ưu tiên | MessageSender, TaskProcessor (W1, W2) |
| `AsyncQueueSubmissionSystem/` | EduSubmit qua hàng đợi (PI 6.3): API nhận bài trả 202, worker chấm ở nền, BT1–BT4 | Submission.Api :5000, Grading.Worker (không cổng), Notification.Worker (BT4) |
| `anh/` | Ảnh minh chứng CD1, CD2, PT1–PT4 (tự chụp trên máy) | |

```
Bai6/
├─ README.md
├─ anh/
├─ TaskQueueDemo/
│  ├─ TaskQueueDemo.slnx
│  └─ src/
│     ├─ Messaging.Contracts/  (classlib: QueueNames.TaskQueue + record TaskMessage)
│     ├─ MessageSender/        (console, BÊN GỬI: connection -> channel -> QueueDeclare -> BasicPublish)
│     └─ TaskProcessor/        (worker, BÊN NHẬN: BackgroundService QueueWorker, ack/nack, prefetch)
└─ AsyncQueueSubmissionSystem/
   ├─ AsyncQueueSubmissionSystem.slnx
   ├─ requests.http            (10 ca: GET /, 202, trạng thái, 404, thiếu answerText, JSON hỏng, BT1, ghi chú tắt RabbitMQ)
   └─ src/
      ├─ EduSubmit.Contracts/  (MessagingNames.GradingQueue + 4 record, BT1 thêm Priority)
      ├─ Submission.Api/       (web :5000, PRODUCER: POST trả 202, GET trạng thái, RabbitMqPublisher)
      ├─ Grading.Worker/       (console, CONSUMER: chấm 2 giây rồi mới ack)
      └─ Notification.Worker/  (console, BT4: nghe CHUNG hàng đợi để thấy vấn đề)
```

## 0. Chuẩn bị RabbitMQ

Máy em không chạy được Docker (Windows chưa bật Virtual Machine Platform) nên em cài RabbitMQ thẳng trên Windows: Erlang OTP 29.2 (`winget install Erlang.ErlangOTP`) và RabbitMQ 4.4.2 bản zip `rabbitmq-server-windows-4.4.2.zip` từ trang release của rabbitmq-server.

```powershell
# Cửa sổ 1 - để chạy suốt buổi
$env:ERLANG_HOME = "C:\Program Files\Erlang OTP"
cd D:\Download\rabbitmq\rabbitmq_server-4.4.2\sbin
.\rabbitmq-plugins.bat enable rabbitmq_management
.\rabbitmq-server.bat
```

Thấy `Starting broker... completed` là xong. Trang quản trị: http://localhost:15672 (guest / guest), tab **Queues** xem cột Ready và Unacked. Xem bằng dòng lệnh (`rabbitmqctl` là `rabbitmqctl.bat` trong thư mục `sbin` ở trên):

```powershell
rabbitmqctl list_queues name messages_ready messages_unacknowledged consumers
```

Nếu dùng Docker thì tương đương: `docker run --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management` và `docker exec edusubmit-rabbitmq rabbitmqctl list_queues ...`.

## 1. TaskQueueDemo

```powershell
cd TaskQueueDemo
dotnet build TaskQueueDemo.slnx
# Cửa sổ 2: gửi 5 việc khi CHƯA có worker
dotnet run --project src/MessageSender -- 5
# Cửa sổ 3 và 4: hai worker
dotnet run --project src/TaskProcessor
dotnet run --project src/TaskProcessor -- --Worker:Name=W2
# Cửa sổ 2: các ca ack / nack và luyện tập
dotnet run --project src/MessageSender -- 1 tam-thoi    # lỗi tạm: nack requeue=true, giao lại
dotnet run --project src/MessageSender -- hong          # thông điệp hỏng: nack requeue=false
dotnet run --project src/MessageSender -- 3 gap 3       # luyện tập: mức ưu tiên 3, làm 1 giây
```

| Bước | Kết quả |
|------|---------|
| B2 build | 3 project, 0 lỗi |
| B4 gửi 5 việc, chưa có worker | `Da gui TASK-0001..0005 (107 byte)`, hàng đợi Ready = 5, Unacked = 0 |
| B6–B8 hai worker | W1 làm 1, 3, 5; W2 làm 2, 4. Lúc đang chạy Ready 1, Unacked 2 (mỗi worker cầm đúng 1 vì prefetch = 1). Việc `tam-thoi` bị W1 nack rồi W2 nhận với cờ `(GIAO LAI)`. Thông điệp hỏng bị loại. Việc ưu tiên 3 làm 1 giây. Khi dừng in `W1: 4 viec xong, 2 lan nack` |

Luyện tập PI 6.2 đã làm cả 3 câu: `MessageSender` nhận đối số thứ ba là mức ưu tiên (1–3); `TaskProcessor` in `(uu tien 3)` và làm 1 giây với mức 3; khi dừng in tổng số việc xong và số lần nack (`StopAsync`).

Sơ đồ quyết định ack/nack trong `QueueWorker.cs`:

| Tình huống | Lệnh | Kết quả trên broker |
|------------|------|---------------------|
| Xử lý xong | `BasicAckAsync(tag, false)` | Xóa thông điệp |
| Lỗi tạm thời | `BasicNackAsync(tag, false, requeue: true)` | Trả lại hàng đợi, giao lại (cờ Redelivered) |
| Thông điệp hỏng (không đọc được JSON) | `BasicNackAsync(tag, false, requeue: false)` | Bỏ đi, không đoán |

## 2. EduSubmit qua hàng đợi

```powershell
cd AsyncQueueSubmissionSystem
dotnet build AsyncQueueSubmissionSystem.slnx
# Cửa sổ 1: RabbitMQ (mục 0)
# Cửa sổ 2: API nhận bài, cổng 5000
dotnet run --project src/Submission.Api
# Cửa sổ 3: worker chấm bài
dotnet run --project src/Grading.Worker
# Gửi thử: mở requests.http trong VS Code (REST Client) hoặc
Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body '{"assignmentId":1,"studentId":"SV001","answerText":"Hang doi tach ben gui va ben nhan ve thoi gian."}'
```

Biến môi trường của worker (PowerShell `$env:TEN="gia tri"`, chỉ sống trong cửa sổ đó): `WORKER_NAME` (mặc định W1), `GRADING_DELAY_SECONDS` (mặc định 2), `RabbitMq__HostName` (mặc định localhost), `API_BASE_URL` (không bắt buộc, xem mục 3.4).

| Bước | Kết quả |
|------|---------|
| E1 build | 4 project, 0 lỗi |
| E2–E3 chạy API khi CHƯA có worker | 4 lần POST đều `202 Accepted`, `Location: /api/submissions/1004`. Lần đầu 139 ms (mở kết nối lần đầu), các lần sau 5–7 ms. GET 1001 → 200 Processing, GET 9999 → 404, JSON hỏng → 400, priority 9 → 400. Hàng đợi Ready = 4 |
| E4–E5 bật worker | `Da cham submission 1001..1004: score=8`, mỗi bài cách nhau 2 giây, hàng đợi về Ready 0, Unacked 0. Bài priority 3 in `priority=3` |

## 3. Giải thích (3 câu)

### 3.1 Vì sao trả 202 chứ không phải 200?

200 nghĩa là "việc đã xong, đây là kết quả". Nhưng khi API trả lời thì bài **chưa được chấm**: API chỉ cấp mã, đặt việc vào hàng đợi rồi trả lời ngay. 202 Accepted nghĩa là "đã nhận, sẽ xử lý sau", kèm `statusUrl` (và header `Location`) để máy khách hỏi lại. So với Bài 5: Bài 5 trả 200 + điểm sau khi chờ gRPC chấm xong (cả 2 giây nằm trong phản hồi HTTP); Bài 6 trả 202 sau khoảng 5–10 ms, 2 giây chấm chuyển sang tiến trình nền. Hàng đợi **không làm chấm nhanh hơn**, nó chỉ làm người nộp không phải chờ.

### 3.2 Luồng 5 bước

```
 (1) POST /api/submissions          (2) BasicPublish                 (4) BasicConsume (push)
Máy khách ──────────────► Submission.Api ──────────────► RabbitMQ ──────────────────────► Grading.Worker
    ▲                     :5000         edusubmit.grading.jobs    (durable, persistent)    chấm 2 giây
    │  (3) 202 + statusUrl    │                                         ▲                       │
    └─────────────────────────┘                                         └──── (5) BasicAck ─────┘
         GET statusUrl -> Processing (Bài 6 chưa có vòng phản hồi)
```

1. Máy khách gửi `POST /api/submissions` (đồng bộ, HTTP).
2. API cấp mã (`Interlocked.Increment`, bắt đầu từ 1001), lưu trạng thái `Processing`, tuần tự hóa `GradingJobMessage` thành JSON và `BasicPublishAsync` vào default exchange với routingKey = `edusubmit.grading.jobs`, `Persistent = true`.
3. API trả **202** + `submissionId` + `statusUrl` ngay, không chờ ai chấm.
4. RabbitMQ đẩy thông điệp tới worker đang nghe (`autoAck: false`, prefetch 1). Từ bước này trở đi là **bất đồng bộ**: worker có thể đang tắt, việc vẫn nằm chờ.
5. Worker chấm xong mới `BasicAckAsync`; broker xóa thông điệp. Nếu worker chết trước khi ack, thông điệp được giao lại.

Bước 1 và 3 là đồng bộ (máy khách ↔ API), bước 2, 4, 5 đi qua hàng đợi và không ai chờ ai.

### 3.3 Ready và Unacked

- **Ready**: thông điệp đang nằm chờ, chưa giao cho ai.
- **Unacked**: đã giao cho một consumer nhưng consumer chưa xác nhận. Nếu kết nối của consumer đó đóng, các thông điệp Unacked quay về Ready.
- Số đo thật: chưa có worker sau 4 lần nộp thì Ready 4 / Unacked 0; worker đang chấm thì Ready 0 / Unacked 1; ba worker với 10 bài thì Ready 7 / Unacked 3 / Consumers 3; xong hết thì 0 / 0.

### 3.4 Trạng thái Processing (mở rộng, không bắt buộc)

Theo giáo trình, Bài 6 chỉ là hàng đợi một chiều nên `GET statusUrl` luôn trả `Processing`. Em có thêm phần mở rộng: nếu đặt `$env:API_BASE_URL="http://localhost:5000"` cho worker thì chấm xong worker gọi `PUT /api/submissions/{id}/result`, GET sẽ trả `{"status":"Graded","score":6,"gradedBy":"W2"}`. Nếu API tắt lúc báo kết quả, worker `nack requeue:true` để thử lại. Cách này làm worker phải biết địa chỉ API (tách rời thấp hơn); Bài 7 sẽ thay bằng sự kiện qua fanout.

## 4. Thí nghiệm 1: tắt worker, nộp bài, bật lại



Tắt worker, nộp 3 bài: cả 3 đều `202` sau 5–9 ms, hàng đợi **Ready = 3**. Bật lại worker: in `Da cham submission 1006, 1007, 1008`, hàng đợi về 0. Không bài nào mất.

| Tình huống | Bài 5 (gRPC đồng bộ) | Bài 6 (hàng đợi) |
|------------|----------------------|------------------|
| Dịch vụ chấm tắt khi nộp | 503, bài không được nhận | 202, bài nằm trong hàng đợi |
| Dịch vụ chấm bật lại | Máy khách phải tự nộp lại | Tự chấm tiếp các bài tồn |
| Máy khách chờ | Toàn bộ thời gian chấm | khoảng 5–10 ms |

## 5. Bài tập cuối chương

### BT1 (bắt buộc): thêm Priority

- `EduSubmit.Contracts/Messages.cs`: thêm `int Priority = 1` ở **cuối** `SubmitAssignmentRequest` và `GradingJobMessage`. Có giá trị mặc định nên máy khách cũ không gửi priority vẫn chạy (ca 9 trong `requests.http` trả 202).
- `Submission.Api/Program.cs`: kiểm tra `priority` ở cửa vào, ngoài 1..3 → 400, không lọt vào hàng đợi. Theo yêu cầu phá thử PT1, API **không** kiểm tra `answerText`.
- `Grading.Worker`: in `priority=` trong log.

Kết quả: `POST priority 9 -> 400 {"error":"priority chi nhan 1 (thuong), 2 (cao), 3 (khan)."}`, `POST priority 3 -> 202`, worker in `Nhan #1005 (priority=3)` và `Da cham submission 1005: score=6, student=SV004, priority=3`.

Lưu ý: priority ở đây chỉ để in ra. Muốn hàng đợi ưu tiên thật phải khai báo hàng đợi với `x-max-priority` và đặt `Priority` trong `BasicProperties`.

### BT2: ba worker, mười bài



| Worker | Bài đã chấm | Số bài |
|--------|-------------|--------|
| W1 | 1011 · 1014 · 1017 | 3 |
| W2 | 1012 · 1015 · 1018 | 3 |
| W3 | 1010 · 1013 · 1016 · 1019 | 4 |
| Tổng | không bài nào trùng, không bài nào sót | 10 |

Lúc đang chạy: `Ready 7, Unacked 3, Consumers 3`. Thời gian đo thật: **1 worker 20,1 giây**, **3 worker 8,6 giây**.

Giải thích: nhiều consumer nghe **cùng một hàng đợi** là mô hình *competing consumers*: mỗi thông điệp chỉ được giao cho **một** consumer. Nhờ `BasicQos(prefetchCount: 1)` mỗi worker chỉ cầm 1 bài chưa ack, xong mới nhận tiếp, nên việc chia gần đều (kiểu xoay vòng 3/3/4). Không có prefetch thì worker bật trước sẽ ôm hết các bài đang Ready. Thêm worker không cần sửa API: đó là mở rộng độc lập.

### BT3: tắt worker trước khi ack



| Thời điểm | Ready | Unacked | Consumers |
|-----------|-------|---------|-----------|
| W1 đang chấm bài 1009 (`GRADING_DELAY_SECONDS=10`) | 0 | 1 | 1 |
| Sau khi tắt hẳn W1 (kill, chưa kịp ack) | 1 | 0 | 0 |
| W2 bật lên, chấm xong | 0 | 0 | 1 |

W2 in `Nhan #1009 (priority=1) GIAO LAI, cham 2s...` rồi `Da cham submission 1009: score=6, student=SV777`. Nhờ `autoAck: false`, broker giữ thông điệp tới khi có ack; kết nối của W1 đóng thì thông điệp quay về Ready và được giao lại (cờ `Redelivered`). Đây là bảo đảm **at-least-once**: không mất bài, nhưng có thể chấm trùng (nếu W1 đã chấm xong mà chết ngay trước khi ack). Chống trùng là việc của ứng dụng, ví dụ kiểm tra `submissionId` đã chấm chưa trước khi ghi điểm.

### BT4: Notification.Worker nghe cùng hàng đợi



Chạy Grading.Worker W2 (có `API_BASE_URL` để thấy trạng thái) và `Notification.Worker` cùng nghe `edusubmit.grading.jobs`, nộp 4 bài (1034–1037):

- Notification lấy **1034, 1036, 1037**; W2 chỉ chấm được **1035**.
- `GET 1035 -> Graded, score 6, gradedBy W2`; `GET 1034, 1036, 1037 -> Processing` mãi mãi, vì thông điệp đã bị Notification ack và xóa khỏi hàng đợi.

**Trả lời:** Hai bên **không** cùng nhận. Một hàng đợi nhiều consumer thì các bên **chia nhau** thông điệp (competing consumers), không phải sao chép. Dùng cách này cho dịch vụ khác loại là sai: bài bị "đánh cắp" và không bao giờ được chấm.

**Đề xuất sửa (fanout):** dùng một exchange kiểu `fanout`, mỗi dịch vụ khai báo **hàng đợi riêng** và bind vào exchange đó (ví dụ `edusubmit.grading.jobs` cho Grading.Worker, `edusubmit.notification` cho Notification.Worker). API publish vào exchange thay vì default exchange; exchange sao chép thông điệp vào **mọi** hàng đợi đã bind. Như vậy mỗi dịch vụ nhận đủ mọi bài, và trong từng hàng đợi vẫn có thể chạy nhiều worker để chia việc. Tốt hơn nữa là để Grading.Worker chấm xong phát sự kiện `SubmissionGraded` vào fanout cho Notification nghe (Bài 7).

| | Một hàng đợi, nhiều consumer | Fanout, mỗi consumer một hàng đợi |
|--|--|--|
| Mỗi thông điệp đến | MỘT consumer (chia việc) | MỌI hàng đợi (sao chép) |
| Dùng khi | Nhiều worker cùng làm MỘT loại việc | Nhiều dịch vụ làm việc KHÁC nhau trên cùng sự kiện |

## Ảnh chạy đúng

Mỗi ảnh có bốn khung: API (trên trái), worker (trên phải), cửa sổ gửi request bằng `Invoke-WebRequest` và xem hàng đợi bằng `rabbitmqctl list_queues` (dưới). Đầu mỗi khung in đường dẫn thư mục và mã commit `git rev-parse --short HEAD`.

**CD1** - API và worker cùng chạy, nộp 2 bài đúng: cả hai POST trả **202**, worker in `Da cham submission 1001` và `1002`, hàng đợi Ready 0 / Unacked 0.

![CD1](anh/CD1.png)

**CD2** - Tắt worker, nộp 2 bài: vẫn **202**, `list_queues` thấy **Ready 2**. Bật lại worker: worker chấm #1003 và #1004 (lúc chụp lần 2 bài cuối đang chấm nên Unacked 1; ảnh PT1 chụp ngay sau thấy Ready 0 / Unacked 0).

![CD2](anh/CD2.png)

## 6. Phá thử

Ảnh đặt trong `anh/`. Kết quả dưới đây là kết quả khi chạy thử; ảnh phải khớp bảng.

| Ca | Thao tác | Dự đoán | Kết quả | Giải thích | Ảnh |
|----|----------|---------|---------|------------|-----|
| PT1 | POST thiếu `answerText` (ca 5 trong `requests.http`) | API trả 400 | API vẫn **202**; worker in `LOI khi cham #1005: NullReferenceException -> khong ack`; `list_queues`: Ready 0, **Unacked 1** kẹt (dọn: tắt worker rồi `rabbitmqctl purge_queue edusubmit.grading.jobs`) | API không kiểm tra đầu vào; lỗi xảy ra trước `BasicAckAsync` nên broker giữ thông điệp ở Unacked mãi (prefetch 1 nên bài sau cũng bị chặn sau nó). Cách sửa: kiểm tra ở cửa vào (400) hoặc bắt lỗi rồi `nack requeue:false` | ![PT1](anh/PT1.png) |
| PT2 | `rabbitmqctl stop` (thay cho `docker stop edusubmit-rabbitmq`) rồi POST (ca 10) | Vẫn 202 | **500** `BrokerUnreachableException: None of the specified endpoints were reachable` | API giờ phụ thuộc vào broker thay cho dịch vụ chấm. Mã bài đã được cấp trước khi gửi nên bài đó nằm Processing mà không có việc trong hàng đợi | ![PT2](anh/PT2.png) |
| PT3 | `GRADING_DELAY_SECONDS=20` chạy W1, nộp 1 bài, tắt W1 giữa lúc chấm, bật W2 | Bài bị mất | Trước: **Ready 0 / Unacked 1**; sau khi tắt W1: **Ready 1 / Unacked 0**; W2 in `Nhan #... GIAO LAI` rồi `Da cham` | `autoAck:false`: chưa ack thì kết nối đóng là broker trả thông điệp về hàng đợi (at-least-once) | ![PT3a](anh/PT3a.png) ![PT3b](anh/PT3b.png) |
| PT4 | Tắt worker, nộp 3 bài, bật lại | Nộp thất bại | 3 lần **202**, **Ready 3**; bật worker: 3 dòng `Da cham`, Ready về **0** | Hàng đợi bền + thông điệp Persistent giữ bài khi bên nhận tắt; tách rời về thời gian | ![PT4a](anh/PT4a.png) ![PT4b](anh/PT4b.png) |

## 7. Trả lời nhanh câu hỏi ôn tập

- **MEP hàng đợi khác RPC thế nào?** RPC (REST, gRPC): yêu cầu–phản hồi, bên gọi chờ, bên nhận phải đang chạy. Hàng đợi: bên gửi "put" rồi đi, bên nhận lấy sau; hai bên tách rời về thời gian.
- **Ba hạn chế của đồng bộ:** người nộp phải chờ cả thời gian chấm; dịch vụ chấm tắt thì nộp thất bại (503); tải đột biến (cả lớp nộp lúc 23:59) dồn hết vào máy chủ chấm. Hàng đợi: trả 202 ngay; việc nằm chờ khi worker tắt; worker chấm theo tốc độ riêng, thêm worker khi cần.
- **Competing consumers, worker sập giữa chừng:** mỗi thông điệp đến đúng một worker; worker sập trước ack thì thông điệp được giao lại (BT3).
- **ACK, autoAck:false, at-least-once vs exactly-once:** autoAck:false nghĩa là broker chỉ xóa khi nhận ack. Đổi lại có thể nhận trùng (at-least-once). Exactly-once không có sẵn, phải tự chống trùng theo `MessageId`/`submissionId`.
- **REST nội bộ / gRPC / hàng đợi:** REST và gRPC cho thứ cần kết quả ngay (bên nhận tắt là lỗi ngay); hàng đợi cho việc dài, có thể trễ, không được mất (bên nhận tắt thì việc nằm chờ, mở rộng chỉ cần thêm worker, đổi lại phải vận hành thêm broker).
