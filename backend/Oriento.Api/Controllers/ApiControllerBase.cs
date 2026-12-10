using Microsoft.AspNetCore.Mvc;
using Oriento.Api.Common;

namespace Oriento.Api.Controllers;

[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Signed-in user's display name, recorded on confirmations, approvals and ledger rows.</summary>
    protected string CurrentUser => User.DisplayNameOf();

    /// <summary>Signed-in user's id and name, for maker-checker approvals.</summary>
    protected Services.Actor Actor => new(User.UserId(), User.DisplayNameOf());

    /// <summary>403 with a readable reason, for checks that depend on the record (e.g. ticket direction).</summary>
    protected static DomainException Forbidden(string message) => new(message, StatusCodes.Status403Forbidden);
}
