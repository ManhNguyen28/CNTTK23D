using System.Text.Json.Serialization;

// Tam thoi: lop rong co ham Execute tra loi (Buoc 4-5 se cai dat)
sealed class SimpleGraphqlExecutor
{
    private readonly List<Assignment> _assignments;

    public SimpleGraphqlExecutor(List<Assignment> assignments)
    {
        _assignments = assignments;
    }

    public GraphqlResponse Execute(string? query)
        => GraphqlResponse.FromError("Chua cai dat bo thuc thi.");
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
