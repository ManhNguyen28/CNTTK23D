using CalcGrpc;
using Grpc.Core;

namespace CalcGrpcService.Services;

// Ke thua lop co so duoc sinh tu calculator.proto (GrpcServices="Server")
public class CalculatorService : Calculator.CalculatorBase
{
    public override Task<CalcReply> Add(CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A + request.B });

    public override Task<CalcReply> Subtract(CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A - request.B });

    public override Task<CalcReply> Multiply(CalcRequest request, ServerCallContext context)
        => Task.FromResult(new CalcReply { Result = request.A * request.B });

    public override Task<CalcReply> Divide(CalcRequest request, ServerCallContext context)
    {
        // Loi nghiep vu: bao bang RpcException + StatusCode, may khach nhan nguyen ma va thong diep
        if (request.B == 0)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Khong the chia cho 0."));

        return Task.FromResult(new CalcReply { Result = request.A / request.B });
    }

    // Server streaming: ghi lan luot 10 dong bang cuu chuong vao responseStream
    public override async Task MultiplicationTable(
        TableRequest request,
        IServerStreamWriter<TableRow> responseStream,
        ServerCallContext context)
    {
        if (request.Number < 1 || request.Number > 9)
            throw new RpcException(new Status(StatusCode.InvalidArgument, "So phai tu 1 den 9."));

        for (var i = 1; i <= 10; i++)
        {
            await responseStream.WriteAsync(new TableRow
            {
                Step = i,
                Line = $"{request.Number} x {i} = {request.Number * i}"
            });
            Console.WriteLine($"[Server] da gui dong {i}");

            // context.CancellationToken bao huy khi may khach huy hoac het deadline
            await Task.Delay(request.DelayMs, context.CancellationToken);
        }
    }
}
