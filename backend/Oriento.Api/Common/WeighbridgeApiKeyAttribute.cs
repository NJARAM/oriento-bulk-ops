using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Oriento.Api.Common;

/// <summary>
/// Requires the weighbridge system's <c>X-Api-Key</c> header (config <c>Weighbridge:ApiKey</c>).
/// Runs as an authorization filter, so an unauthenticated call gets 401 before the body is validated.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class WeighbridgeApiKeyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext ctx)
    {
        var expected = ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Weighbridge:ApiKey"];
        var given = ctx.HttpContext.Request.Headers["X-Api-Key"].ToString();
        if (string.IsNullOrEmpty(expected) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected)))
            ctx.Result = new UnauthorizedObjectResult(new ProblemDetails { Status = 401, Title = "Missing or invalid X-Api-Key." });
    }
}
