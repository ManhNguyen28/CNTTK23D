using System.Collections.Concurrent;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

// Kho nho trong bo nho: ghi lai moi lan cham de phuc vu BT1 GetSubmissionHistory
public sealed class GradingStore
{
    private readonly ConcurrentQueue<GradeRecord> _records = new();

    public void Add(GradeRecord record) => _records.Enqueue(record);

    public IEnumerable<GradeRecord> History(string studentId) =>
        _records.Where(r => r.StudentId == studentId).OrderBy(r => r.SubmissionId);
}
