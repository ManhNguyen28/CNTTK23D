namespace EduSubmit.Contracts;

// Mã nguồn 6.10: tên hàng đợi + bốn record cho bốn chặng đường của dữ liệu.
public static class MessagingNames
{
    public const string GradingQueue = "edusubmit.grading.jobs";
}

// Máy khách -> API (HTTP POST).
// BT1: thêm Priority ở CUỐI, có mặc định = 1 -> máy khách cũ không gửi priority vẫn chạy.
public sealed record SubmitAssignmentRequest(
    int AssignmentId, string StudentId, string AnswerText, int Priority = 1);

// API -> Worker (RabbitMQ). Thông điệp tự đủ: worker chấm được mà không cần gọi ngược API.
public sealed record GradingJobMessage(
    int SubmissionId, int AssignmentId, string StudentId,
    string AnswerText, DateTimeOffset SubmittedAt, int Priority = 1);

// API -> máy khách (202 Accepted).
public sealed record SubmissionAcceptedResponse(
    int SubmissionId, string Status, string StatusUrl);

// API -> máy khách (GET 200). Score/GradedBy chỉ có khi bật vòng phản hồi mở rộng.
public sealed record SubmissionStatusResponse(
    int SubmissionId, string Status, int? Score = null, string? GradedBy = null);

// Phần mở rộng (không bắt buộc ở Bài 6): worker báo kết quả về API.
public sealed record GradingResultRequest(int Score, string GradedBy);
