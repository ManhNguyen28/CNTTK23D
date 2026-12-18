using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using EduSubmit.Contracts;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<SubmissionStore>();
builder.Services.AddSingleton<RabbitMqPublisher>();
// Bỏ trường null (score, gradedBy) khỏi JSON trả về cho gọn.
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull);
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.Api (Bai 6 - hang doi RabbitMQ)",
    queue = MessagingNames.GradingQueue,
    endpoints = new[] { "POST /api/submissions", "GET /api/submissions/{id}" }
}));

// Mã nguồn 6.11 (phần 1): POST chỉ làm 3 việc - cấp mã, gửi việc vào hàng đợi, trả 202.
app.MapPost("/api/submissions", async (SubmitAssignmentRequest request,
    SubmissionStore store, RabbitMqPublisher publisher, CancellationToken ct) =>
{
    // Theo giáo trình: API KHÔNG kiểm tra answerText (ca phá thử PT1: thiếu answerText vẫn 202,
    // worker lỗi khi chấm). BT1: chỉ kiểm tra priority ở cửa vào.
    if (request.Priority is < 1 or > 3)
        return Results.BadRequest(new { error = "priority chi nhan 1 (thuong), 2 (cao), 3 (khan)." });

    var submissionId = store.CreateProcessingSubmission();                       // 1. cấp mã
    var job = new GradingJobMessage(submissionId, request.AssignmentId,
        request.StudentId, request.AnswerText, DateTimeOffset.UtcNow, request.Priority);
    await publisher.PublishAsync(job, ct);                                       // 2. gửi việc

    var statusUrl = $"/api/submissions/{submissionId}";
    return Results.Accepted(statusUrl,                                           // 3. trả 202
        new SubmissionAcceptedResponse(submissionId, "Processing", statusUrl));
});

app.MapGet("/api/submissions/{submissionId:int}", (int submissionId, SubmissionStore store) =>
    store.Get(submissionId) is { } s ? Results.Ok(s) : Results.NotFound());

// Phần mở rộng (không bắt buộc): worker gọi về để báo điểm, khi worker có biến API_BASE_URL.
app.MapPut("/api/submissions/{submissionId:int}/result",
    (int submissionId, GradingResultRequest result, SubmissionStore store) =>
        store.MarkGraded(submissionId, result.Score, result.GradedBy) ? Results.NoContent() : Results.NotFound());

app.Run();

// Kho trạng thái trong bộ nhớ (hệ thống thật dùng CSDL).
public sealed class SubmissionStore
{
    private readonly ConcurrentDictionary<int, SubmissionStatusResponse> _items = new();
    private int _lastId = 1000;

    public int CreateProcessingSubmission()
    {
        var id = Interlocked.Increment(ref _lastId);      // an toàn khi nhiều request cùng lúc
        _items[id] = new SubmissionStatusResponse(id, "Processing");
        return id;
    }

    public SubmissionStatusResponse? Get(int id) => _items.TryGetValue(id, out var s) ? s : null;

    public bool MarkGraded(int id, int score, string gradedBy)
    {
        if (!_items.ContainsKey(id)) return false;
        _items[id] = new SubmissionStatusResponse(id, "Graded", score, gradedBy);
        return true;
    }
}

// Mã nguồn 6.11 (phần 2): gom phần gửi thông điệp vào một lớp, đăng ký DI.
// Theo giáo trình: mở connection mỗi lần gửi cho dễ hiểu (10–17 ms).
// Bản tối ưu sẽ giữ một connection singleton (4–8 ms).
public sealed class RabbitMqPublisher(IConfiguration configuration)
{
    private readonly string _hostName = configuration["RabbitMq:HostName"] ?? "localhost";

    public async Task PublishAsync(GradingJobMessage job, CancellationToken ct)
    {
        var factory = new ConnectionFactory { HostName = _hostName };
        await using var connection = await factory.CreateConnectionAsync("Submission.Api", ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.QueueDeclareAsync(MessagingNames.GradingQueue, durable: true,
            exclusive: false, autoDelete: false, arguments: null, cancellationToken: ct);

        var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(job));
        var props = new BasicProperties
        {
            ContentType = "application/json",
            MessageId = job.SubmissionId.ToString(),
            Persistent = true
        };
        await channel.BasicPublishAsync(string.Empty, MessagingNames.GradingQueue, false, props, body, ct);
    }
}
