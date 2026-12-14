using CalcGrpcService.Services;

var builder = WebApplication.CreateBuilder(args);

// Dang ky phan loi gRPC: HTTP/2, dong goi Protobuf, middleware
builder.Services.AddGrpc();

var app = builder.Build();

// Gan lop dich vu vao tuyen /calc.Calculator/* (sinh tu package + service trong .proto)
app.MapGrpcService<CalculatorService>();
app.MapGet("/", () => "CalcGrpcService dang chay. Dung CalcGrpcClient de goi cac phuong thuc.");

app.Run();
