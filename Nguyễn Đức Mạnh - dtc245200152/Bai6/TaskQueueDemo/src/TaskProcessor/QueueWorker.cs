using System.Text;
using System.Text.Json;
using Messaging.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TaskProcessor;

// Mã nguồn 6.5 + 6.6: consumer chạy trong BackgroundService.
public sealed class QueueWorker(IConnection connection, IConfiguration configuration, ILogger<QueueWorker> logger)
    : BackgroundService
{
    private readonly string _name = configuration["Worker:Name"] ?? "W1";
    private readonly int _delaySeconds = configuration.GetValue("Worker:DelaySeconds", 2);
    private readonly ushort _prefetch = configuration.GetValue<ushort>("Worker:PrefetchCount", 1);
    private int _done;
    private int _nacks;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);      // (1)
        await channel.QueueDeclareAsync(QueueNames.TaskQueue, durable: true,
            exclusive: false, autoDelete: false, cancellationToken: stoppingToken);                // (2)

        // Prefetch: mỗi worker chỉ cầm tối đa N việc chưa ack -> chia việc theo tốc độ thật.
        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: _prefetch, global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);                                     // (3)
        consumer.ReceivedAsync += async (_, ea) =>
        {
            var json = Encoding.UTF8.GetString(ea.Body.Span);
            TaskMessage? task = null;
            try { task = JsonSerializer.Deserialize<TaskMessage>(json); } catch (JsonException) { }

            // Nhánh 3: thông điệp hỏng -> nack requeue:false (bỏ, không đoán).
            if (task is null)
            {
                _nacks++;
                logger.LogWarning("[{W}] Thong diep hong, tu choi (nack, requeue=false): {Json}", _name, json);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
                return;
            }

            var redelivered = ea.Redelivered ? " (GIAO LAI)" : "";
            // Luyện tập câu 2: mức 3 làm 1 giây thay vì 2.
            var delay = task.Priority >= 3 ? 1 : _delaySeconds;
            // Nhánh 2: giả lập lỗi tạm thời ở lần giao đầu -> nack requeue:true (thử lại).
            if (task.TaskName.StartsWith("tam-thoi") && !ea.Redelivered)
            {
                _nacks++;
                logger.LogWarning("[{W}] Nhan {Id}: {Name} -> loi tam thoi -> nack, requeue=true (tra lai hang doi)", _name, task.TaskId, task.TaskName);
                await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
                return;
            }

            logger.LogInformation("[{W}] Nhan {Id} (uu tien {P}): {Name}{R} -> dang xu ly {D}s...",
                _name, task.TaskId, task.Priority, task.TaskName, redelivered, delay);

            await Task.Delay(TimeSpan.FromSeconds(delay));

            // Nhánh 1: xong -> ack. Ack SAU khi làm xong, không phải trước.
            await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
            _done++;
            logger.LogInformation("[{W}] Xong {Id} -> ack. Tong da xu ly: {Done}", _name, task.TaskId, _done);
        };

        await channel.BasicConsumeAsync(QueueNames.TaskQueue, autoAck: false, consumer: consumer,
            cancellationToken: stoppingToken);                                                       // (4)
        logger.LogInformation("[{W}] Dang lang nghe '{Q}' (prefetch={P}). Ctrl+C de dung.",
            _name, QueueNames.TaskQueue, _prefetch);

        try { await Task.Delay(Timeout.Infinite, stoppingToken); }                                 // (5)
        catch (OperationCanceledException) { }
    }

    // Luyện tập câu 3: khi dừng, in tổng số việc đã làm và số lần nack.
    public override Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("[{W}] Dung worker: {Done} viec xong, {Nack} lan nack", _name, _done, _nacks);
        return base.StopAsync(cancellationToken);
    }
}
