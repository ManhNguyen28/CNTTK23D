using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

// BT4: dịch vụ "ghi nhật ký / gửi thông báo" nghe CÙNG hàng đợi với Grading.Worker.
// Mục đích là để THẤY vấn đề: một hàng đợi nhiều consumer = các bên CHIA NHAU thông điệp,
// nên bài nào Notification lấy thì Grading.Worker không bao giờ chấm.
// Cách sửa đúng (Bài 7): fanout exchange, mỗi dịch vụ một hàng đợi riêng.
var host = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var factory = new ConnectionFactory { HostName = host };
await using var connection = await factory.CreateConnectionAsync("Notification.Worker");
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true,
    exclusive: false, autoDelete: false, arguments: null);
await channel.BasicQosAsync(0, 1, false);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    var job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.Span));
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [Notification] Ghi nhat ky: submission {job?.SubmissionId} cua {job?.StudentId}");
    await channel.BasicAckAsync(ea.DeliveryTag, false);   // ack -> thông điệp bị XÓA khỏi hàng đợi
};
await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer: consumer);
Console.WriteLine($"Notification.Worker dang nghe CHUNG hang doi {MessagingNames.GradingQueue} (BT4).");

var stop = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
await stop.Task;
