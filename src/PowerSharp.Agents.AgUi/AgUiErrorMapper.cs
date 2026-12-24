// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using PowerSharp.Diagnostics;

namespace PowerSharp.Agents.AgUi;

/// <summary>
/// Says how a failure reaches the client: the AG-UI column of the table in spec 41 section 5.5. What a client can only mend by another request is an HTTP error, as long as
/// the stream is not open; what is about a run is a <c>RUN_ERROR</c>, which every AG-UI client shows.
/// </summary>
internal static class AgUiErrorMapper
{
    private const string NoType = "about:blank";

    /// <summary>Gets the HTTP status of a failure, or <see langword="null"/> when a stream says it.</summary>
    internal static int? StatusOf(AgentHostException exception)
    {
        return exception.Code.ToString() switch
        {
            "PSA4101" => StatusCodes.Status404NotFound,
            "PSA4102" => StatusCodes.Status409Conflict,
            "PSA4109" => StatusCodes.Status503ServiceUnavailable,
            "PSA4110" => exception.IsTooLarge ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status400BadRequest,
            "PSA4113" => StatusCodes.Status400BadRequest,
            _ => null,
        };
    }

    /// <summary>Answers with a problem document (RFC 9457).</summary>
    internal static ValueTask WriteAsync(HttpResponse response, int status, AgentHostException exception)
    {
        string type = CodeCatalog.TryGet(exception.Code, out CodeInfo? info) ? info.HelpUrl : NoType;
        return WriteAsync(response, new ProblemDocument(type, TitleOf(status), status)
        {
            Detail = exception.Message,
            Code = exception.Code.ToString(),
            Hint = exception.Hint.Length == 0 ? null : exception.Hint,
            Pointer = string.IsNullOrEmpty(exception.RequestPointer) ? null : exception.RequestPointer,
        });
    }

    /// <summary>Answers with a problem document for what has no code: the request does not get as far as the host.</summary>
    internal static ValueTask WriteAsync(HttpResponse response, int status, string detail)
    {
        return WriteAsync(response, new ProblemDocument(NoType, TitleOf(status), status) { Detail = detail });
    }

    private static string TitleOf(int status)
    {
        return ReasonPhrases.GetReasonPhrase(status);
    }

    private static async ValueTask WriteAsync(HttpResponse response, ProblemDocument problem)
    {
        response.StatusCode = problem.Status;
        response.ContentType = "application/problem+json";
        response.Headers.CacheControl = "no-store";
        await response.Body.WriteAsync(AgUiJson.Write(problem), response.HttpContext.RequestAborted).ConfigureAwait(false);
    }
}

/// <summary>A problem document.</summary>
internal sealed record ProblemDocument(string Type, string Title, int Status)
{
    /// <summary>Gets what went wrong.</summary>
    public string? Detail { get; init; }

    /// <summary>Gets the PSA code.</summary>
    public string? Code { get; init; }

    /// <summary>Gets what to do.</summary>
    public string? Hint { get; init; }

    /// <summary>Gets the JSON Pointer of the member of the request that is wrong.</summary>
    public string? Pointer { get; init; }
}
