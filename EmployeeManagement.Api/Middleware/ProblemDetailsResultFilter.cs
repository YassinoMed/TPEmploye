using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace EmployeeManagement.Api.Middleware;

/// <summary>
/// Global result filter that normalizes every error response into an RFC 7807
/// <see cref="ProblemDetails"/> payload served as <c>application/problem+json</c>.
/// </summary>
public sealed class ProblemDetailsResultFilter : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ObjectResult objectResult)
        {
            var problem = ProblemDetailsFactory.Create(objectResult);
            if (problem is not null)
            {
                objectResult.Value = problem;

                // The declared type still points at the original payload (a string
                // for instance): it must be cleared so the serializer uses the
                // runtime type of the problem payload.
                objectResult.DeclaredType = null;

                objectResult.ContentTypes.Clear();
                objectResult.ContentTypes.Add("application/problem+json");
            }
        }

        await next();
    }
}
