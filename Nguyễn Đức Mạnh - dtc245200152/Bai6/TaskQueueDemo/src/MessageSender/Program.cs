using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;

// Cách dùng:
//   dotnet run --project src/MessageSender -- [soLuong] [tenViec] [uuTien 1..3]
//   dotnet run --project src/MessageSender -- 5
//   dotnet run --project src/MessageSender -- 1 tam-thoi       (worker sẽ nack requeue=true lần đầu)
//   dotnet run --project src/MessageSender -- 3 gap 3          (luyện tập: mức ưu tiên 3)
//   dotnet run --project src/MessageSender -- hong             (gửi một thông điệp không phải JSON)

// Mã nguồn 6.7: đọc địa chỉ broker từ biến môi trường, không mã cứng.
var hostName = Environment.GetEnvironmentVariable("RabbitMQ__HostName") ?? "localhost";

// Mã nguồn 6.1: connection = đường TCP (đắt), channel = cuộc hội thoại trên đó (rẻ).
var factory = new ConnectionFactory { HostName = hostName };
await using var connection = await factory.CreateConnectionAsync("MessageSender");
await using var channel = await connection.CreateChannelAsync();

// Mã nguồn 6.2: khai báo hàng đợi. Idempotent: đã có rồi thì không làm gì,
// nhưng tham số phải GIỐNG lần khai báo trước.
await channel.QueueDeclareAsync(
    queue: QueueNames.TaskQueue,
    durable: true,
    exclusive: false,
    autoDelete: false,
    arguments: null);

var props = new BasicProperties { ContentType = "application/json", Persistent = true };

// Ca phá thử: gửi một chuỗi không phải JSON để xem worker từ chối thế nào.
if (args.Length > 0 && args[0] == "hong")
{
    var bad = Encoding.UTF8.GetBytes("{ day-khong-phai-json");
    await channel.BasicPublishAsync(string.Empty, QueueNames.TaskQueue, false, props, bad);
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui 1 thong diep HONG ({bad.Length} byte).");
    return;
}

var count = args.Length > 0 && int.TryParse(args[0], out var n) ? n : 5;
var taskName = args.Length > 1 ? args[1] : "Cham bai";
var priority = args.Length > 2 && int.TryParse(args[2], out var p) ? p : 1;   // Luyện tập câu 1
if (priority is < 1 or > 3)
{
    Console.WriteLine("Muc uu tien chi nhan 1..3.");
    return;
}

for (var i = 1; i <= count; i++)
{
    var message = new TaskMessage(
        TaskId: $"TASK-{i:0000}",
        TaskName: $"{taskName} {i}",
        Priority: priority,
        CreatedAt: DateTimeOffset.UtcNow);

    // Mã nguồn 6.4: đối tượng C# -> JSON -> byte UTF-8, gửi kèm thuộc tính.
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message));
    var properties = new BasicProperties
    {
        ContentType = "application/json",
        MessageId = message.TaskId,
        Persistent = true            // ghi xuống đĩa, broker khởi động lại vẫn còn
    };

    // Default exchange "": routingKey chính là tên hàng đợi.
    await channel.BasicPublishAsync(
        exchange: string.Empty,
        routingKey: QueueNames.TaskQueue,
        mandatory: false,
        basicProperties: properties,
        body: body);

    Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Da gui {message.TaskId}: {message.TaskName} (uu tien {priority}, {body.Length} byte)");
}

Console.WriteLine($"Xong. Da dua {count} cong viec vao '{QueueNames.TaskQueue}' tai {hostName}. Khong cho ai xu ly!");
