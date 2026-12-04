// Bai 4 - May khach EduSubmit GraphQL
// Chay: dotnet run --project src/Submission.GraphqlClient -- http://localhost:5000
using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

// Man hinh 1: danh sach gon cho sinh vien
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// Man hinh 2: bang dieu khien giang vien
var dashboardQuery = """
query {
  assignments {
    id
    title
    dueDate
    submissionCount
  }
}
""";

// Truy van loi: truong score khong co trong luoc do
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

try
{
    await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
    await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
    await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);
}
catch (HttpRequestException ex)
{
    // Buoc 1 cua xu ly loi phia may khach: gui duoc khong?
    Console.WriteLine($"Khong ket noi duoc may chu {baseUrl}: {ex.Message}");
    Console.WriteLine("Hay chay Api truoc: dotnet run --project src/Submission.GraphqlApi --urls http://localhost:5000");
}

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

    // Doc ma trang thai truoc, roi errors, roi moi dung data
    if (!response.IsSuccessStatusCode)
    {
        var errors = body?.Errors is { Length: > 0 } ? string.Join("; ", body.Errors) : "(khong co noi dung loi)";
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errors}");
        return;
    }

    Console.WriteLine(JsonSerializer.Serialize(body?.Data,
        new JsonSerializerOptions { WriteIndented = true }));
}

record GraphqlRequest(string Query);

// JsonElement: khong co DTO co dinh, hinh dang data do truy van quyet dinh
record GraphqlResponse(JsonElement? Data, string[]? Errors);
