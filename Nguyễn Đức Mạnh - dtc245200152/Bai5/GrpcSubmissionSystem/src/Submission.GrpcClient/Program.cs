using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Core;
using Grpc.Net.Client;

var gradingUrl = args.Length > 0 ? args[0] : "http://localhost:5101";

// Goi thang dich vu gRPC noi bo (khong qua REST)
using var channel = GrpcChannel.ForAddress(gradingUrl);
var grading = new GradingService.GradingServiceClient(channel);
Console.WriteLine($"Ket noi gRPC toi {gradingUrl}\n");

var answer = "gRPC dung hop dong .proto de tao client stub va server stub.";

// (1) Cham mot bai nop qua gRPC
var req = new GradeSubmissionRequest
{
    SubmissionId = 2001, AssignmentId = 1, StudentId = "SV001", AnswerText = answer
};
var reply = await grading.GradeSubmissionAsync(req, deadline: DateTime.UtcNow.AddSeconds(3));
Console.WriteLine("(1) GradeSubmission");
Console.WriteLine($"    bai {reply.SubmissionId}: {reply.Score} diem - {reply.Feedback} ({reply.Grader})");

// (2) BT1: lich su cham cua SV001
var history = await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "SV001" });
Console.WriteLine($"\n(2) GetSubmissionHistory(SV001): {history.Records.Count} lan cham");
foreach (var r in history.Records)
    Console.WriteLine($"    bai {r.SubmissionId} (BT {r.AssignmentId}): {r.Score} diem luc {r.GradedAt}");

try
{
    await grading.GetSubmissionHistoryAsync(new HistoryRequest { StudentId = "" });
}
catch (RpcException ex)
{
    Console.WriteLine($"    student_id rong -> {ex.StatusCode} - {ex.Status.Detail}");
}

// (3) So kich thuoc noi dung goi tin: JSON (REST) va Protobuf (gRPC)
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
int Json(object o) => Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(o, jsonOptions));

var reqJson = Json(new { submissionId = req.SubmissionId, assignmentId = req.AssignmentId,
                         studentId = req.StudentId, answerText = req.AnswerText });
var repJson = Json(new { submissionId = reply.SubmissionId, score = reply.Score,
                         feedback = reply.Feedback, grader = reply.Grader });
var reqPb = req.CalculateSize() + 5;     // 5 byte khung gRPC + noi dung Protobuf
var repPb = reply.CalculateSize() + 5;

Console.WriteLine("\n(3) So kich thuoc noi dung goi tin");
Console.WriteLine($"    Yeu cau  : JSON {reqJson,4} | Protobuf {reqPb,4}");
Console.WriteLine($"    Phan hoi : JSON {repJson,4} | Protobuf {repPb,4}");
Console.WriteLine($"    Tong     : JSON {reqJson + repJson,4} | Protobuf {reqPb + repPb,4}");
Console.WriteLine($"    Protobuf (hex): {Convert.ToHexString(req.ToByteArray())[..32]}...");
