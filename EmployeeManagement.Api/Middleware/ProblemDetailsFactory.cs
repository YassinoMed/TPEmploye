using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;

namespace EmployeeManagement.Api.Middleware;

/// <summary>
/// Builds RFC 7807 payloads from the error responses produced by the
/// controllers.
/// <para>
/// The controllers historically returned plain strings or small anonymous
/// objects (<c>{ "error": "..." }</c>). Those shapes are converted into a
/// <see cref="ProblemDetails"/> while every original property is preserved in
/// the extension members, so the existing clients keep reading the same JSON
/// fields (<c>error</c>, <c>message</c>, <c>emailNotVerified</c>, ...).
/// </para>
/// </summary>
internal static class ProblemDetailsFactory
{
    public const string DefaultType = "https://tools.ietf.org/html/rfc9110#section-15.5.1";

    /// <summary>Creates the problem payload for an object result, or null when it is already compliant.</summary>
    public static ProblemDetails? Create(ObjectResult result)
    {
        var statusCode = result.StatusCode;
        if (!statusCode.HasValue || statusCode.Value < 400)
        {
            return null;
        }

        switch (result.Value)
        {
            case ProblemDetails:
                // Already a problem payload: nothing to convert.
                return null;

            case ModelStateDictionary modelState:
                return CreateFromModelState(modelState, statusCode.Value);

            case string message:
                return Create(statusCode.Value, message);

            default:
                return CreateFromStructuredValue(result.Value, statusCode.Value);
        }
    }

    public static ProblemDetails Create(int statusCode, string? detail)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
            Type = DefaultType
        };

        if (!string.IsNullOrWhiteSpace(detail))
        {
            problem.Detail = detail;
            // The legacy "error" member is kept for the existing clients.
            problem.Extensions["error"] = detail;
        }

        return problem;
    }

    private static ProblemDetails CreateFromModelState(ModelStateDictionary modelState, int statusCode)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in modelState)
        {
            var messages = entry.Value?.Errors
                .Select(error => string.IsNullOrWhiteSpace(error.ErrorMessage)
                    ? "The value is invalid."
                    : error.ErrorMessage)
                .ToArray();

            if (messages is { Length: > 0 })
            {
                errors[string.IsNullOrEmpty(entry.Key) ? "$" : entry.Key] = messages;
            }
        }

        if (statusCode == StatusCodes.Status400BadRequest)
        {
            var validationProblem = new ValidationProblemDetails(errors)
            {
                Status = statusCode,
                Title = ReasonPhrases.GetReasonPhrase(statusCode),
                Type = DefaultType
            };

            return validationProblem;
        }

        var problem = Create(statusCode, ReasonPhrases.GetReasonPhrase(statusCode));
        problem.Extensions["errors"] = errors;
        return problem;
    }

    private static ProblemDetails? CreateFromStructuredValue(object? value, int statusCode)
    {
        if (value is null)
        {
            return null;
        }

        JsonElement element;
        try
        {
            element = JsonSerializer.SerializeToElement(value);
        }
        catch (NotSupportedException)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
            Type = DefaultType
        };

        string? detail = null;
        foreach (var property in element.EnumerateObject())
        {
            // Every original member is preserved so no client loses information.
            problem.Extensions[property.Name] = property.Value.Clone();

            if (detail is null
                && property.Value.ValueKind == JsonValueKind.String
                && property.Name is "error" or "message" or "detail")
            {
                detail = property.Value.GetString();
            }
        }

        if (!string.IsNullOrWhiteSpace(detail))
        {
            problem.Detail = detail;
        }

        return problem;
    }
}
