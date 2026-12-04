using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

// Bo thuc thi GraphQL ban hoc tap (Ma nguon 4.4):
// Phan tich -> Kiem tra -> Thuc thi (resolver) -> Tra ve { data, errors }
sealed class SimpleGraphqlExecutor
{
    // "Luoc do thu nho": may khach chi duoc chon trong cac ten nay
    private static readonly string[] SupportedAssignmentFields =
    [
        "id", "title", "description", "dueDate",
        "isOpen", "submissionCount", "maxPoints"   // maxPoints: BT1
    ];

    private readonly List<Assignment> _assignments;

    public SimpleGraphqlExecutor(List<Assignment> assignments)
    {
        _assignments = assignments;
    }

    public GraphqlResponse Execute(string? query)
    {
        // Nac 1: truy van rong
        if (string.IsNullOrWhiteSpace(query))
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");

        // Nac 2: dung dang assignments { ... }
        var requestedFields = ParseAssignmentFields(query);
        if (requestedFields.Count == 0)
            return GraphqlResponse.FromError(
                "Truy van can co dang: query { assignments { id title } }.");

        // Nac 3: truong co trong luoc do? (phan biet hoa thuong - Ordinal)
        var unsupportedFields = requestedFields
            .Except(SupportedAssignmentFields, StringComparer.Ordinal)
            .ToArray();
        if (unsupportedFields.Length > 0)
            return GraphqlResponse.FromError(
                $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.");

        // Thuc thi: moi bai tap di qua resolver ShapeAssignment
        var shaped = _assignments
            .Select(a => ShapeAssignment(a, requestedFields))
            .ToArray();

        return GraphqlResponse.FromData(new() { ["assignments"] = shaped });
    }

    // Giong het ParseBookFields cua Phan 2, chi doi "books" thanh "assignments"
    private static List<string> ParseAssignmentFields(string query)
    {
        var normalized = Regex.Replace(query, @"\s+", " ");
        var match = Regex.Match(normalized,
            @"assignments\s*\{\s*(?<fields>[A-Za-z\s]+?)\s*\}",
            RegexOptions.IgnoreCase);

        if (!match.Success)
            return [];

        return match.Groups["fields"].Value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries
                       | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    // Resolver muc doi tuong: chi giu lai khoa duoc hoi
    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment, IReadOnlyList<string> requestedFields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in requestedFields)
        {
            shaped[field] = field switch
            {
                "id"              => assignment.Id,
                "title"           => assignment.Title,
                "description"     => assignment.Description,
                "dueDate"         => assignment.DueDate.ToString("yyyy-MM-dd"), // truong dinh dang
                "isOpen"          => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,             // truong tinh ra
                "maxPoints"       => assignment.MaxPoints,                     // BT1
                _ => null
            };
        }
        return shaped;
    }
}

// Phan hoi GraphQL: thanh cong co data, that bai co errors
sealed record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    // [JsonIgnore]: khong de khoa "hasErrors" lot vao JSON (khong phai chuan GraphQL)
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);

    public static GraphqlResponse FromError(string message) => new(null, [message]);
}
