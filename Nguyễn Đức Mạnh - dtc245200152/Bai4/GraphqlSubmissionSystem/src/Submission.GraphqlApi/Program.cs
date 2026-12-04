var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Buoc 2: du lieu mau trong bo nho (thay cho CSDL)
var assignments = new List<Assignment>
{
    new(Id: 1, Title: "Bai tap REST API",
        Description: "Xay dung API quan ly bai tap va luot nop.",
        DueDate: new DateOnly(2026, 3, 15), IsOpen: true,
        Submissions: [ new Submission("SV001", "received"),
                       new Submission("SV002", "graded") ]),
    new(Id: 2, Title: "Bai tap SignalR",
        Description: "Day trang thai luot nop theo thoi gian thuc.",
        DueDate: new DateOnly(2026, 4, 5), IsOpen: true,
        Submissions: [ new Submission("SV001", "processing") ]),
    new(Id: 3, Title: "Bai tap GraphQL",
        Description: "Xay dung diem cuoi GraphQL cho danh sach bai tap.",
        DueDate: new DateOnly(2026, 4, 30), IsOpen: false,
        Submissions: [])
};

app.MapGet("/", () => "Hello World!");

app.Run();

record Assignment(int Id, string Title, string Description, DateOnly DueDate,
    bool IsOpen, List<Submission> Submissions);

// Status: received / processing / graded (nhu Bai 3)
record Submission(string StudentCode, string Status);
