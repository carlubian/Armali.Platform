using Blackwing.Api.Platform.Api;
using Microsoft.AspNetCore.Antiforgery;

namespace Blackwing.Api.Platform.Security;

/// <summary>
/// Validates the antiforgery token pair (cookie + <c>X-CSRF-TOKEN</c> header) for
/// state-changing requests. Safe methods are not validated.
/// </summary>
internal sealed class AntiforgeryEndpointFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!HttpMethods.IsGet(request.Method)
            && !HttpMethods.IsHead(request.Method)
            && !HttpMethods.IsOptions(request.Method)
            && !HttpMethods.IsTrace(request.Method))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context.HttpContext);
            }
            catch (AntiforgeryValidationException)
            {
                throw new ApiProblemException(
                    StatusCodes.Status400BadRequest,
                    ApiErrorCodes.AntiforgeryFailed,
                    "Antiforgery validation failed.");
            }
        }

        return await next(context);
    }
}
