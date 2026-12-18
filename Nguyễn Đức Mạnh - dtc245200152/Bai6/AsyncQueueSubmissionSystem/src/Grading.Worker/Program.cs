using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

// Mã nguồn 6.12: Grading.Worker là console, KHÔNG mở cổng, chỉ nối ra RabbitMQ.
// Cấu hình qua biến môi trường (PowerShell: $env:TEN="gia tri"):
//   RabbitMq__HostName     địa chỉ broker (mặc định localhost)
//   WORKER_NAME            tên worker để in log (mặc định W1)
//   GRADING_DELAY_SECONDS  thời gian giả lập chấm (mặc định 2)
//   API_BASE_URL           (mở rộng, không bắt buộc) ví dụ http://localhost:5000 -> báo điểm về API
var rabbitMqHostName = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost";
var workerName = Environment.GetEnvironmentVariable("WORKER_NAME") ?? "W1";
var delaySeconds = int.TryParse(Environment.GetEnvironmentVariable("GRADING_DELAY_SECONDS"), out var d) ? d : 2;
var apiBaseUrl = Environment.GetEnvironmentVariable("API_BASE_URL");
using var http = apiBaseUrl is null ? null : new HttpClient { BaseAddress = new Uri(apiBaseUrl) };
var graded = 0;

var factory = new ConnectionFactory { HostName = rabbitMqHostName };
await using var connection = await factory.CreateConnectionAsync($"Grading.Worker-{workerName}");
await using var channel = await connection.CreateChannelAsync();
await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true,
    exclusive: false, autoDelete: false, arguments: null);

// Prefetch 1: mỗi worker chỉ cầm 1 bài chưa ack -> nhiều worker chia đều (BT2).
// Không có dòng này, worker bật trước sẽ ôm hết bài đang Ready.
await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false);

var consumer = new AsyncEventingBasicConsumer(channel);
consumer.ReceivedAsync += async (_, ea) =>
{
    GradingJobMessage? job = null;
    try { job = JsonSerializer.Deserialize<GradingJobMessage>(Encoding.UTF8.GetString(ea.Body.Span)); }
    catch (JsonException) { }

    // Thông điệp không đọc được: nack requeue:false.
    // Thiếu answerText thì KHÔNG chặn ở đây: Grade() sẽ lỗi trước khi ack -> Unacked 1 (PT1).
    if (job is null)
    {
        Log($"Thong diep khong hop le, bo (nack requeue=false).");
        await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false);
        return;
    }

    var again = ea.Redelivered ? " GIAO LAI" : "";
    Log($"Nhan #{job.SubmissionId} (priority={job.Priority}){again}, cham {delaySeconds}s...");

    int score;
    try { score = Grade(job.AnswerText); }
    catch (Exception ex)
    {
        // PT1: lỗi xảy ra TRƯỚC ack -> không ack, không nack -> thông điệp kẹt Unacked 1.
        Log($"LOI khi cham #{job.SubmissionId}: {ex.GetType().Name} -> khong ack, thong diep ket o Unacked");
        return;
    }
    await Task.Delay(TimeSpan.FromSeconds(delaySeconds));      // giả lập chấm

    if (http is not null)
    {
        try
        {
            var res = await http.PutAsJsonAsync($"/api/submissions/{job.SubmissionId}/result",
                new GradingResultRequest(score, workerName));
            res.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            // API tắt: trả việc lại hàng đợi để thử lại sau.
            Log($"Bao ket qua that bai ({ex.GetType().Name}) -> nack requeue=true");
            await channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true);
            return;
        }
    }

    graded++;
    Log($"Da cham submission {job.SubmissionId}: score={score}, student={job.StudentId}, priority={job.Priority} (tong {graded})");

    // Chấm XONG mới ack. Ack trước Task.Delay = mất bài nếu worker sập giữa chừng.
    await channel.BasicAckAsync(ea.DeliveryTag, multiple: false);
};

await channel.BasicConsumeAsync(MessagingNames.GradingQueue, autoAck: false, consumer: consumer);
Console.WriteLine($"Grading.Worker [{workerName}] dang lang nghe hang doi {MessagingNames.GradingQueue}.");
Console.WriteLine("Nhan Ctrl+C de dung worker.");

var stop = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
await stop.Task;
Console.WriteLine($"[{workerName}] Dung worker. Da cham {graded} bai.");

void Log(string text) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] [{workerName}] {text}");

// Thang điểm theo độ dài câu trả lời (slide Bước 4).
static int Grade(string answer) => answer.Trim().Length switch   // answer null -> NullReferenceException
{
    >= 80 => 10,
    >= 40 => 8,
    >= 12 => 6,
    _ => 3
};
