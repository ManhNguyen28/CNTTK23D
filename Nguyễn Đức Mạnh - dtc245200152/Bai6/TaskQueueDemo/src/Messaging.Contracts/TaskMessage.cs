namespace Messaging.Contracts;

// Mã nguồn 6.3: hợp đồng dùng chung giữa bên gửi và bên nhận.
// Tên hàng đợi để thành hằng số: gõ sai tên hằng thì trình biên dịch báo lỗi,
// còn gõ sai chuỗi thì RabbitMQ lặng lẽ tạo ra một hàng đợi khác.
public static class QueueNames
{
    public const string TaskQueue = "demo.task.queue";
}

public sealed record TaskMessage(
    string TaskId,
    string TaskName,
    int Priority,
    DateTimeOffset CreatedAt);
