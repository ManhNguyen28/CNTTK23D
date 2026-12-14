using CalcGrpc;
using Grpc.Core;
using Grpc.Net.Client;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5200";

// 1. Tao kenh HTTP/2 toi may chu: tao mot lan, dung lai cho moi loi goi
using var channel = GrpcChannel.ForAddress(serverUrl);

// 2. Client SINH tu .proto (GrpcServices="Client")
var client = new Calculator.CalculatorClient(channel);

Console.WriteLine($"Da ket noi den CalcGrpcService tai {serverUrl}.\n");

// 3. Goi nhu goi ham: unary RPC, hau to Async
var addReply = await client.AddAsync(new CalcRequest { A = 10, B = 20 });
Console.WriteLine($"Add(10, 20) = {addReply.Result}");

var subReply = await client.SubtractAsync(new CalcRequest { A = 20, B = 8 });
Console.WriteLine($"Subtract(20, 8) = {subReply.Result}");

var mulReply = await client.MultiplyAsync(new CalcRequest { A = 7, B = 8 });
Console.WriteLine($"Multiply(7, 8) = {mulReply.Result}");

var divReply = await client.DivideAsync(new CalcRequest { A = 100, B = 4 });
Console.WriteLine($"Divide(100, 4) = {divReply.Result}");

// Ma loi: loi nghiep vu tu may chu den nguyen ven (ma + thong diep)
try
{
    await client.DivideAsync(new CalcRequest { A = 10, B = 0 });
}
catch (RpcException ex)
{
    Console.WriteLine($"Divide(10, 0) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

// Deadline: han chot da qua truoc khi gui
try
{
    await client.AddAsync(
        new CalcRequest { A = 1, B = 2 },
        deadline: DateTime.UtcNow.AddMilliseconds(-1));
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"Add voi deadline qua khu -> Loi RPC: {ex.StatusCode}");
}

// Huy yeu cau: token bi huy truoc khi gui
using (var cts = new CancellationTokenSource())
{
    cts.Cancel();
    try
    {
        await client.AddAsync(new CalcRequest { A = 3, B = 4 }, cancellationToken: cts.Token);
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.Cancelled)
    {
        Console.WriteLine($"Add bi huy -> Loi RPC: {ex.StatusCode}");
    }
}

// Server streaming: mot yeu cau, doc nhieu dong bang await foreach
Console.WriteLine("\nServer streaming: bang cuu chuong 7");
using (var call = client.MultiplicationTable(new TableRequest { Number = 7, DelayMs = 200 }))
{
    await foreach (var row in call.ResponseStream.ReadAllAsync())
        Console.WriteLine($"  nhan dong {row.Step}: {row.Line}");
}

// Luong co deadline 700 ms, moi dong 200 ms: bi cat giua chung
Console.WriteLine("\nLuong co deadline 700 ms, moi dong 200 ms (bang 9)");
var received = 0;
try
{
    using var call = client.MultiplicationTable(
        new TableRequest { Number = 9, DelayMs = 200 },
        deadline: DateTime.UtcNow.AddMilliseconds(700));
    await foreach (var row in call.ResponseStream.ReadAllAsync())
    {
        received++;
        Console.WriteLine($"  nhan dong {row.Step}: {row.Line}");
    }
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"  -> Loi RPC: {ex.StatusCode} sau {received} dong");
}

// Du lieu sai o luong: may chu kiem tra Number
try
{
    using var call = client.MultiplicationTable(new TableRequest { Number = 10, DelayMs = 0 });
    await foreach (var _ in call.ResponseStream.ReadAllAsync()) { }
}
catch (RpcException ex)
{
    Console.WriteLine($"\nMultiplicationTable(10) -> Loi RPC: {ex.StatusCode} - {ex.Status.Detail}");
}

Console.WriteLine("\nHoan tat.");
