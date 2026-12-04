# Bài 4 – REST và GraphQL

- **Họ tên:** Nguyễn Đức Mạnh · **MSSV:** dtc245200152 · **Lớp:** CNTT K23D
- .NET 10 SDK, không dùng gói NuGet GraphQL nào (tự viết bộ thực thi tối giản).

## Cấu trúc

```
Bai4/
├─ README.md                      (tệp này)
├─ GraphqlSubmissionSystem/       Phần 3 – EduSubmit GraphQL (bài chấm chính), cổng 5000
│  ├─ GraphqlSubmissionSystem.slnx
│  ├─ requests.http               12 ca kiểm thử
│  └─ src/
│     ├─ Submission.GraphqlApi/    Program.cs, SimpleGraphqlExecutor.cs
│     └─ Submission.GraphqlClient/ Program.cs
└─ BookGraphql/                   Phần 2 – bài luyện, cổng 5200
   ├─ BookGraphql.slnx
   ├─ requests.http
   └─ src/BookGraphql.Api, src/BookGraphql.Client
```

## Cách chạy (EduSubmit)

```powershell
cd Bai4/GraphqlSubmissionSystem
dotnet build
# Terminal 1 – máy chủ
dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000
# Terminal 2 – máy khách
dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
```

BookGraphql chạy tương tự trong `Bai4/BookGraphql` với cổng 5200.

| Phương thức | Đường dẫn | Ý nghĩa |
|---|---|---|
| GET | `/` | Thông tin dịch vụ `{ service, graphqlEndpoint, restEndpoint }` |
| GET | `/api/assignments` | REST kiểu Bài 2, trả đủ mọi trường (dùng để so sánh byte) |
| POST | `/graphql` | Nhận `{ "query": "..." }`, trả `{ data, errors }` |

## Thiết kế – 5 câu hỏi

1. **Màn hình cần trường nào?**
   Danh sách cho sinh viên: `id`, `title`, `isOpen`.
   Bảng điều khiển giảng viên: `id`, `title`, `dueDate`, `submissionCount` (và `maxPoints` sau BT1).
2. **Kiểu và quan hệ là gì?**
   ```graphql
   type Assignment {
     id: ID!
     title: String!
     description: String!
     dueDate: String!        # định dạng yyyy-MM-dd
     isOpen: Boolean!
     submissionCount: Int!   # tính ra, không lưu sẵn
     maxPoints: Int!         # BT1
   }
   type Query { assignments: [Assignment!]! }
   ```
   Một `Assignment` có nhiều `Submission(studentCode, status)`; trong C# là `List<Submission>`.
3. **Điểm vào ở đâu?** Trường `Query.assignments` (không có argument trong bản giáo trình), gửi qua một URL duy nhất `POST /graphql`.
4. **Resolver lấy dữ liệu từ đâu?** `ShapeAssignment` trong `SimpleGraphqlExecutor.cs`, đọc từ `List<Assignment>` trong bộ nhớ. `id`, `title`, `description`, `isOpen`, `maxPoints` đọc thẳng thuộc tính; `dueDate` đổi `DateOnly` thành chuỗi `yyyy-MM-dd`; `submissionCount` = `Submissions.Count`.
5. **Lỗi và giới hạn?** Kiểm tra 3 nấc trong `Execute`: truy vấn rỗng → 400; không đúng dạng `assignments { … }` → 400; có trường ngoài danh sách hỗ trợ → 400 "Truong khong ho tro: …". Hợp lệ → 200 `{ data }`. Ngoài ra ASP.NET Core tự trả 415 khi thiếu `Content-Type: application/json`, 405 khi gọi GET `/graphql`. Giới hạn: chưa hỗ trợ truy vấn lồng, argument, alias, variable.

## Vì sao dùng `Dictionary` (máy chủ) và `JsonElement` (máy khách)?

- **`Dictionary<string, object?>` ở máy chủ:** hình dạng kết quả chỉ biết lúc chạy, phụ thuộc truy vấn. Nếu trả về record `Assignment` thì JSON luôn có đủ mọi thuộc tính (hoặc có khóa mang giá trị `null`). Với từ điển, khóa nào được hỏi thì mới được thêm vào, nên JSON chỉ có đúng các trường đó: không hỏi `description` thì không có khóa `description`, chứ không phải `"description": null`.
- **`JsonElement` ở máy khách:** máy khách gửi nhiều truy vấn khác nhau tới cùng một URL, mỗi truy vấn trả một hình dạng `data` khác nhau. Không thể viết một DTO cố định cho tất cả, nên đọc `data` thành `JsonElement` (cây JSON tổng quát) rồi in hoặc lấy trường theo tên. `errors` thì luôn là mảng chuỗi nên dùng `string[]`.

## REST hay GraphQL cho EduSubmit?

Dùng **cả hai**, mỗi cái đúng chỗ:

- **REST** cho thao tác cốt lõi, hình dạng cố định: tạo bài tập, nộp bài (tải tệp zip là `POST` multipart, không có gì để "chọn trường"), đọc một tài nguyên. REST dễ viết tài liệu, dễ đệm HTTP/CDN, mã trạng thái rõ ràng (201, 404…).
- **GraphQL** cho màn hình tổng hợp, nhiều hình dạng: danh sách gọn trên điện thoại và bảng điều khiển giảng viên cùng gọi một `/graphql` nhưng chọn trường khác nhau. Đo thật: màn hình danh sách REST trả **630 byte**, GraphQL chỉ **189 byte** (nhẹ hơn ~70%), và khoảng cách càng lớn khi có nhiều lượt nộp vì REST gửi cả mảng `submissions`.
- **SignalR** (Bài 3) vẫn dùng để máy chủ đẩy trạng thái lượt nộp.

## Kết quả chạy

Output dưới đây là bản chạy thử thật ngày 04/12/2026 (.NET 10, Linux), dán nguyên văn từ hai terminal. Chạy trên Windows thì chỉ khác đường dẫn "Content root path".

### EduSubmit GraphQL

Terminal 1 – máy chủ: `dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000`

```
Using launch settings from src/Submission.GraphqlApi/Properties/launchSettings.json...
Building...
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://localhost:5000
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
info: Microsoft.Hosting.Lifetime[0]
      Hosting environment: Development
info: Microsoft.Hosting.Lifetime[0]
      Content root path: /home/user/cnttk23d/Nguyễn Đức Mạnh - dtc245200152/Bai4/GraphqlSubmissionSystem/src/Submission.GraphqlApi
info: Microsoft.Hosting.Lifetime[0]
      Application is shutting down...
```

Terminal 2 – máy khách: `dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000`

```
Truy van gon cho danh sach bai tap
----------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "isOpen": true
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "isOpen": true
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "isOpen": false
    }
  ]
}

Truy van cho bang dieu khien giang vien
---------------------------------------
{
  "assignments": [
    {
      "id": 1,
      "title": "Bai tap REST API",
      "dueDate": "2026-03-15",
      "submissionCount": 2
    },
    {
      "id": 2,
      "title": "Bai tap SignalR",
      "dueDate": "2026-04-05",
      "submissionCount": 1
    },
    {
      "id": 3,
      "title": "Bai tap GraphQL",
      "dueDate": "2026-04-30",
      "submissionCount": 0
    }
  ]
}

Truy van loi - truong khong ho tro
----------------------------------
Loi 400: Truong khong ho tro: score.

So sanh kich thuoc phan hoi cho man hinh danh sach
REST    GET /api/assignments : 630 byte (du moi truong)
GraphQL POST /graphql         : 189 byte (id, title, isOpen)
GraphQL nhe hon REST 70%
```

Ảnh chụp màn hình trên máy em:

<!-- Dán ảnh chụp 2 terminal vào đây, ví dụ: ![EduSubmit](anhchup/edusubmit.png) -->

### BookGraphql

Terminal 1: `dotnet run --project src/BookGraphql.Api --urls http://localhost:5200`

```
Using launch settings from src/BookGraphql.Api/Properties/launchSettings.json...
Building...
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://localhost:5200
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
info: Microsoft.Hosting.Lifetime[0]
      Hosting environment: Development
info: Microsoft.Hosting.Lifetime[0]
      Content root path: /home/user/cnttk23d/Nguyễn Đức Mạnh - dtc245200152/Bai4/BookGraphql/src/BookGraphql.Api
info: Microsoft.Hosting.Lifetime[0]
      Application is shutting down...
```

Terminal 2: `dotnet run --project src/BookGraphql.Client -- http://localhost:5200`

```
Truy van rut gon - chi can id va title
--------------------------------------
{
  "books": [
    {
      "id": 1,
      "title": "C# in Depth"
    },
    {
      "id": 2,
      "title": "Designing Data-Intensive Applications"
    },
    {
      "id": 3,
      "title": "Clean Code"
    },
    {
      "id": 4,
      "title": "Building Microservices"
    },
    {
      "id": 5,
      "title": "Learning GraphQL"
    }
  ]
}

Truy van day du - tat ca cac truong
-----------------------------------
{
  "books": [
    {
      "id": 1,
      "title": "C# in Depth",
      "author": "Jon Skeet",
      "year": 2019,
      "genre": "Programming"
    },
    {
      "id": 2,
      "title": "Designing Data-Intensive Applications",
      "author": "Martin Kleppmann",
      "year": 2017,
      "genre": "Architecture"
    },
    {
      "id": 3,
      "title": "Clean Code",
      "author": "Robert C. Martin",
      "year": 2008,
      "genre": "Programming"
    },
    {
      "id": 4,
      "title": "Building Microservices",
      "author": "Sam Newman",
      "year": 2021,
      "genre": "Architecture"
    },
    {
      "id": 5,
      "title": "Learning GraphQL",
      "author": "Eve Porcello",
      "year": 2018,
      "genre": "Web"
    }
  ]
}

Truy van loi - yeu cau truong khong ho tro
------------------------------------------
Loi 400: Truong khong ho tro: price. Cac truong ho tro: id, title, author, year, genre
```

<!-- Dán ảnh chụp BookGraphql vào đây nếu có -->

Số byte khác slide (596 và 207) vì hai lý do:
- REST 630 byte thay vì 596: đã làm BT1 nên mỗi bài tập có thêm `"maxPoints":…`, và mô tả của bài 2, 3 do em tự đặt (slide để "...").
- GraphQL 189 byte thay vì 207: bản này đã gắn `[JsonIgnore]` cho `HasErrors` như slide Bước 7 khuyên, nên phản hồi không còn khóa `,"hasErrors":false` (đúng 18 byte).


## Phá thử

| # | Thao tác | Dự đoán của em | Kết quả thật | Giải thích |
|---|---|---|---|---|
| 1 | `{ assignments { Title } }` | 400 | 400 "Truong khong ho tro: Title." | Tên trường so sánh `StringComparer.Ordinal`, phân biệt hoa thường |
| 2 | `{ assignments { title submissions { status } } }` | 200 có submissions | 400 "Truy van can co dang…" | Regex `[A-Za-z\s]+?` không cho `{` bên trong, chưa hỗ trợ truy vấn lồng (BT2) |
| 3 | `{ assignment(id: 1) { title } }` | 400 | 400 "Truy van can co dang…" | Chưa hỗ trợ argument, Regex chỉ tìm `assignments {` |
| 4 | `{ assignments { id id title } }` | 200, id hai lần | 200, `id` chỉ một lần | `.Distinct()` bỏ trường trùng |
| 5 | `query { banana { id } assignments { id } }` | 400 | 200, bỏ qua `banana` | Regex chỉ tìm `assignments`, không kiểm tra trường gốc khác: lý do cần parser thật |
| 6 | POST thiếu `Content-Type` | 400 | 415 Unsupported Media Type | Model binding chỉ đọc thân `application/json` (như Bài 2) |
| 7 | `GET /graphql?query=…` | 404 | 405 Method Not Allowed | Đường dẫn có tồn tại nhưng chỉ ánh xạ `MapPost` |
| 8 | Thân `{"q": "…"}` | 400 | 400 "Truy van GraphQL khong duoc rong." | Sai tên khóa nên `Query = null`, rơi vào nấc 1 |
| 9 | Tắt máy chủ rồi chạy máy khách | Máy khách sập | In "Khong ket noi duoc may chu… Connection refused" | Hai tiến trình độc lập; máy khách bắt `HttpRequestException` |

> Cột "Dự đoán" là dự đoán trước khi chạy; em tự kiểm tra lại bằng `requests.http`.

## Bài tập cuối chương

- **BT1 – maxPoints:** đã thêm vào `record Assignment`, dữ liệu mẫu (10, 10, 20), `SupportedAssignmentFields`, nhánh `switch` trong `ShapeAssignment`; truy vấn `{ assignments { id title maxPoints } }` → 200 (requests.http ca 13).
