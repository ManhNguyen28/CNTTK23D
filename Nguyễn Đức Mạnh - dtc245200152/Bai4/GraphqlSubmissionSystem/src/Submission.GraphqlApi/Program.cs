// Bai 4 - EduSubmit GraphQL (Phan 3)
// Mot ung dung ASP.NET Core, cong 5000:
//   GET  /                 -> thong tin dich vu
//   GET  /api/assignments  -> REST, tra du moi truong (de so sanh byte)
//   POST /graphql          -> GraphQL toi gian, may khach tu chon truong

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Buoc 2: du lieu mau trong bo nho (thay cho CSDL)
// BT1: them MaxPoints vao record va du lieu mau
var assignments = new List<Assignment>
{
    new(Id: 1, Title: "Bai tap REST API",
        Description: "Xay dung API quan ly bai tap va luot nop.",
        DueDate: new DateOnly(2026, 3, 15), IsOpen: true, MaxPoints: 10,
        Submissions: [ new Submission("SV001", "received"),
                       new Submission("SV002", "graded") ]),
    new(Id: 2, Title: "Bai tap SignalR",
        Description: "Day trang thai luot nop theo thoi gian thuc.",
        DueDate: new DateOnly(2026, 4, 5), IsOpen: true, MaxPoints: 10,
        Submissions: [ new Submission("SV001", "processing") ]),
    new(Id: 3, Title: "Bai tap GraphQL",
        Description: "Xay dung diem cuoi GraphQL cho danh sach bai tap.",
        DueDate: new DateOnly(2026, 4, 30), IsOpen: false, MaxPoints: 20,
        Submissions: [])
};

// Buoc 3: executor tao MOT lan, dung lai cho moi yeu cau
var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit.GraphqlApi",
    graphqlEndpoint = "/graphql",
    restEndpoint = "/api/assignments"
}));

// REST kieu Bai 2: may chu quyet dinh hinh dang, tra ca mang submissions
app.MapGet("/api/assignments", () => Results.Ok(assignments));

// GraphQL: mot diem cuoi duy nhat nhan moi truy van
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

// Hop dong than yeu cau: { "query": "..." }
record GraphqlRequest(string? Query);

record Assignment(int Id, string Title, string Description, DateOnly DueDate,
    bool IsOpen, int MaxPoints, List<Submission> Submissions);

// Status: received / processing / graded (nhu Bai 3)
record Submission(string StudentCode, string Status);
