using RabbitMQ.Client;
using TaskProcessor;

// Mã nguồn 6.8: Worker Service = Web API bỏ phần HTTP. Host quản lý vòng đời.
var builder = Host.CreateApplicationBuilder(args);

// Log một dòng, có giờ, để dễ đọc khi chạy nhiều cửa sổ.
builder.Logging.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "[HH:mm:ss] "; });

// Connection là singleton: tạo MỘT lần, dùng suốt ứng dụng.
builder.Services.AddSingleton<IConnection>(_ =>
{
    var factory = new ConnectionFactory
    {
        HostName = builder.Configuration["RabbitMQ:HostName"] ?? "localhost",
        AutomaticRecoveryEnabled = true,                       // Mã nguồn 6.9: tự kết nối lại
        NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
    };
    return factory.CreateConnectionAsync("TaskProcessor").GetAwaiter().GetResult();
});

builder.Services.AddHostedService<QueueWorker>();
builder.Build().Run();
