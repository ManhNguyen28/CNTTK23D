using Grading.GrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddGrpc();                       // phan loi gRPC
builder.Services.AddSingleton<GradingStore>();    // kho lich su dung chung (BT1)

var app = builder.Build();

app.MapGrpcService<GradingService>();             // tuyen /edusubmit.grading.GradingService/*
app.MapGet("/", () => "Grading.GrpcService dang chay. Chi nhan loi goi gRPC (HTTP/2).");

app.Run();
