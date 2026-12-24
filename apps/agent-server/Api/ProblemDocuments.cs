// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using PowerSharp.Agents;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentServer.Api;

/// <summary>Writes errors as problem documents and gives each code its status (FR-AGT-352, the REST column of spec 41 section 5.5).</summary>
internal static class ProblemDocuments
{
    internal const string MediaType = "application/problem+json";

    internal const string StaleRead = "PSA3801";
    internal const string UnknownTarget = "PSA3803";
    internal const string RequestInvalid = "PSA3805";
    internal const string RequestTooLarge = "PSA3808";
    internal const string InternalError = "PSA3809";

    private const string NoType = "about:blank";

    /// <summary>Gets the status of a failure of the host.</summary>
    internal static int StatusOf(AgentHostException exception)
    {
        return exception.Code.ToString() switch
        {
            "PSA4101" or "PSA4104" or UnknownTarget => StatusCodes.Status404NotFound,
            "PSA4102" or "PSA4103" or StaleRead => StatusCodes.Status409Conflict,
            "PSA4105" => StatusCodes.Status410Gone,
            "PSA4106" => StatusCodes.Status422UnprocessableEntity,
            "PSA4109" => StatusCodes.Status503ServiceUnavailable,
            "PSA4110" or "PSA4113" => exception.IsTooLarge ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status400BadRequest,
            "PSA4112" => exception.IsTooLarge ? StatusCodes.Status413PayloadTooLarge : StatusCodes.Status415UnsupportedMediaType,
            "PSA4114" => IsDiskFull(exception.InnerException) ? StatusCodes.Status507InsufficientStorage : StatusCodes.Status500InternalServerError,
            _ => StatusCodes.Status500InternalServerError,
        };
    }

    /// <summary>Gets the status of operations or an export that were not done.</summary>
    internal static int StatusOfRejection(string code)
    {
        return code switch
        {
            StaleRead => StatusCodes.Status409Conflict,
            RequestInvalid => StatusCodes.Status400BadRequest,
            RequestTooLarge => StatusCodes.Status413PayloadTooLarge,
            InternalError => StatusCodes.Status500InternalServerError,
            _ => StatusCodes.Status422UnprocessableEntity,
        };
    }

    internal static Task WriteAsync(HttpContext context, AgentHostException exception)
    {
        int status = StatusOf(exception);
        return WriteAsync(context, new ProblemDocument(TypeOf(exception.Code), TitleOf(status), status)
        {
            Detail = exception.Message,
            Code = exception.Code.ToString(),
            Hint = exception.Hint.Length == 0 ? null : exception.Hint,
            Pointer = string.IsNullOrEmpty(exception.RequestPointer) ? null : exception.RequestPointer,
        });
    }

    /// <summary>Answers that operations or an export were not done.</summary>
    /// <param name="context">The request.</param>
    /// <param name="code">The code of the first error.</param>
    /// <param name="errors">All of them, or <see langword="null"/>.</param>
    /// <param name="deckVersion">The version that the deck has, or <see langword="null"/>.</param>
    internal static Task WriteRejectionAsync(HttpContext context, string code, JsonElement? errors, long? deckVersion)
    {
        int status = StatusOfRejection(code);
        CodeInfo? info = DiagnosticCode.TryParse(code, out DiagnosticCode parsed) && CodeCatalog.TryGet(parsed, out CodeInfo? found) ? found : null;
        return WriteAsync(context, new ProblemDocument(info?.HelpUrl ?? NoType, TitleOf(status), status)
        {
            Detail = "Nothing was changed.",
            Code = code,
            Hint = string.IsNullOrEmpty(info?.Remediation) ? null : info.Remediation,
            Errors = errors,
            DeckVersion = deckVersion,
        });
    }

    internal static Task WriteAsync(HttpContext context, int status, string detail)
    {
        return WriteAsync(context, new ProblemDocument(NoType, TitleOf(status), status) { Detail = detail });
    }

    private static string TypeOf(DiagnosticCode code)
    {
        return CodeCatalog.TryGet(code, out CodeInfo? info) ? info.HelpUrl : NoType;
    }

    private static string TitleOf(int status)
    {
        return ReasonPhrases.GetReasonPhrase(status);
    }

    private static async Task WriteAsync(HttpContext context, ProblemDocument problem)
    {
        HttpResponse response = context.Response;
        response.StatusCode = problem.Status;
        response.ContentType = MediaType;
        response.ContentLength = null;
        response.Headers.CacheControl = "no-store";
        response.Headers.ContentDisposition = default;
        await response.Body.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(problem, ApiJsonContext.Default.ProblemDocument), context.RequestAborted);
    }

    // The number of the system is in the low part: ERROR_HANDLE_DISK_FULL and ERROR_DISK_FULL on Windows, ENOSPC and EDQUOT elsewhere.
    private static bool IsDiskFull(Exception? cause)
    {
        for (; cause is not null; cause = cause.InnerException)
        {
            if (cause is IOException io)
            {
                int code = io.HResult & 0xFFFF;
                if (OperatingSystem.IsWindows() ? code is 0x27 or 0x70 : code == 28 || code == (OperatingSystem.IsMacOS() ? 69 : 122))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
