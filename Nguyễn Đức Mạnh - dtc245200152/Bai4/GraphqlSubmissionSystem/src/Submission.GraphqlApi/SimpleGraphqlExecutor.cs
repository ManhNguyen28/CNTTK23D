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
        "isOpen", "submissionCount"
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

        // Buoc 5 se dinh hinh tung bai tap bang ShapeAssignment
        return GraphqlResponse.FromData(new() { ["assignments"] = Array.Empty<object>() });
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
