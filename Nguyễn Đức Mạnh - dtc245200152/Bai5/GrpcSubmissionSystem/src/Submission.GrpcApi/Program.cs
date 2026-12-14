using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;

var builder = WebApplication.CreateBuilder(args);

// Dia chi dich vu cham doc tu cau hinh, khong ghi cung trong code
var gradingUrl = builder.Configuration["GradingUrl"] ?? "http://localhost:5101";

// Mot kenh HTTP/2 dung chung cho ca ung dung; client gRPC dang ky vao DI
builder.Services.AddSingleton(_ => GrpcChannel.ForAddress(gradingUrl));
builder.Services.AddSingleton(provider =>
    new GradingService.GradingServiceClient(provider.GetRequiredService<GrpcChannel>()));

var app = builder.Build();

var nextId = 1000;   // ma bai nop tang dan 1001, 1002... (chua luu CSDL)

app.MapGet("/", () => $"Submission.GrpcApi dang chay. POST /api/submissions -> gRPC {gradingUrl}");

// REST ben ngoai: JSON vao -> Protobuf -> gRPC -> JSON ra
app.MapPost("/api/submissions", async (
    SubmitAssignmentRequest request,
    GradingService.GradingServiceClient gradingClient) =>
{
    // Sua loi cua code giao trinh: chuoi Protobuf khong nhan null -> tra 400 thay vi 500
    if (string.IsNullOrWhiteSpace(request.StudentId) || request.AnswerText is null)
        return Results.BadRequest(new { error = "Can studentId va answerText." });

    var submission = new StoredSubmission(
        Interlocked.Increment(ref nextId),
        request.AssignmentId,
        request.StudentId,
        request.AnswerText);

    try
    {
        var reply = await gradingClient.GradeSubmissionAsync(
            new GradeSubmissionRequest
            {
                SubmissionId = submission.SubmissionId,
                AssignmentId = submission.AssignmentId,
                StudentId = submission.StudentId,
                AnswerText = submission.AnswerText
            },
            deadline: DateTime.UtcNow.AddSeconds(3));   // moi loi goi noi bo deu co deadline

        return Results.Ok(new SubmissionResult(
            submission.SubmissionId, reply.Score, reply.Feedback, reply.Grader));
    }
    catch (RpcException ex)
    {
        // Dich vu noi bo chet / qua han -> bao 503 ro rang, khong de 500
        return Results.Problem(
            title: "Dich vu cham bai khong phan hoi",
            detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

// BT1 qua REST: xem lich su cham cua mot sinh vien
app.MapGet("/api/students/{studentId}/history", async (
    string studentId,
    GradingService.GradingServiceClient gradingClient) =>
{
    try
    {
        var reply = await gradingClient.GetSubmissionHistoryAsync(
            new HistoryRequest { StudentId = studentId },
            deadline: DateTime.UtcNow.AddSeconds(3));
        return Results.Ok(reply.Records.Select(r =>
            new { r.SubmissionId, r.AssignmentId, r.Score, r.Feedback, r.GradedAt }));
    }
    catch (RpcException ex)
    {
        return Results.Problem(detail: $"gRPC {ex.StatusCode}: {ex.Status.Detail}", statusCode: 503);
    }
});

app.Run();

public sealed record SubmitAssignmentRequest(int AssignmentId, string StudentId, string AnswerText);

public sealed record StoredSubmission(int SubmissionId, int AssignmentId, string StudentId, string AnswerText);

public sealed record SubmissionResult(int SubmissionId, int Score, string Feedback, string Grader);
