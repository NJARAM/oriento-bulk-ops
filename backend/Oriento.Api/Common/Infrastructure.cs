using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oriento.Api.Data;

namespace Oriento.Api.Common;

/// <summary>Business clock in the terminal's time zone (East Africa Time, UTC+3).</summary>
public interface IClock
{
    DateTimeOffset Now { get; }
    DateOnly Today { get; }
}

public class TerminalClock(TimeProvider time, IConfiguration config) : IClock
{
    private readonly TimeSpan _offset = TimeSpan.FromHours(config.GetValue("Terminal:UtcOffsetHours", 3));

    public DateTimeOffset Now => time.GetUtcNow().ToOffset(_offset);
    public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);
}

/// <summary>A business rule was broken. Mapped to 400 (or 409 for conflicts) with a readable message.</summary>
public class DomainException(string message, int status = StatusCodes.Status400BadRequest, string? code = null) : Exception(message)
{
    public int Status { get; } = status;
    public string? Code { get; } = code;

    public static DomainException NotFound(string what) => new($"{what} was not found.", StatusCodes.Status404NotFound);
    public static DomainException Conflict(string message, string? code = null) => new(message, StatusCodes.Status409Conflict, code);
}

public class ApiExceptionHandler(IProblemDetailsService problems, ILogger<ApiExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, title, code) = ex switch
        {
            DomainException d => (d.Status, d.Message, d.Code),
            DbUpdateConcurrencyException => (409, "The record was changed by someone else. Reload and try again.", "concurrency"),
            _ => (500, "Something went wrong on the server.", null)
        };
        if (status == 500) log.LogError(ex, "Unhandled error");

        ctx.Response.StatusCode = status;
        var pd = new ProblemDetails { Status = status, Title = title };
        if (code is not null) pd.Extensions["code"] = code;
        return await problems.TryWriteAsync(new() { HttpContext = ctx, ProblemDetails = pd, Exception = ex });
    }
}

/// <summary>Hands out document numbers from PostgreSQL sequences (gap-free enough for operations, safe under concurrency).</summary>
public class NumberService(AppDbContext db)
{
    public async Task<long> NextAsync(string sequence, CancellationToken ct = default) =>
        await db.Database.SqlQuery<long>($"SELECT nextval({sequence}::regclass) AS \"Value\"").SingleAsync(ct);

    public async Task<string> NextFileNoAsync(DateOnly today, CancellationToken ct = default) =>
        $"ORI-{today.Year % 100:00}-{await NextAsync(Sequences.FileNo, ct):0000}";

    public async Task<string> NextInvoiceNoAsync(CancellationToken ct = default) =>
        $"INV-{await NextAsync(Sequences.InvoiceNo, ct)}";
}

public static class Money
{
    public static decimal R2(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
}
