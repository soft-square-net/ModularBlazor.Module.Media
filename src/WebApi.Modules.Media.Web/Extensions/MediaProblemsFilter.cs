using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.Media.Web.Extensions;

/// <summary>
/// The exceptions that still reach the endpoints, as problem details: a broken domain rule (an aggregate throws
/// <see cref="DomainException"/>) and a lost race on a concurrency token are 409; Storage or Keywords not answering is 503. Expected outcomes come back as an
/// Ardalis Result instead (see <see cref="ResultExtensions"/>). On the module's route group, so it is module code and
/// unloads with the module.
/// </summary>
public sealed class MediaProblemsFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try { return await next(context); }
        catch (DbUpdateConcurrencyException) { return Results.Problem("Someone else changed this first; reload it and try again.", statusCode: StatusCodes.Status409Conflict); }
        catch (DomainException e) { return Results.Problem(e.Message, statusCode: StatusCodes.Status409Conflict); }
        catch (soft.square.net.WebApi.Modules.Media.UseCases.Media.ModuleUnavailableException e)
        {
            return Results.Problem(e.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}
