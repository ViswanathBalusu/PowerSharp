// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Http;

namespace PowerSharp.Agents.A2A;

/// <summary>
/// Says how a failure of the host reaches an A2A client: the A2A column of the table in spec 41 section 5.5. What is about a run becomes a state of its task where the message is
/// sent (<see cref="SendMessageOperation"/>); here is what remains an error.
/// </summary>
internal static class A2AErrorMapper
{
    internal const string Domain = "a2a-protocol.org";

    private const string ErrorInfoType = "type.googleapis.com/google.rpc.ErrorInfo";
    private const string BadRequestType = "type.googleapis.com/google.rpc.BadRequest";
    private const string Unforeseen = "PSA3809";

    /// <summary>Makes the error of any exception. Nothing of one that nobody foresaw is in it (SR-AGT-030).</summary>
    internal static A2AException Map(Exception exception)
    {
        return exception switch
        {
            A2AException known => known,
            AgentHostException host => Map(host),
            ObjectDisposedException or BadHttpRequestException { StatusCode: StatusCodes.Status503ServiceUnavailable } => A2AError.Unavailable.Because(),
            BadHttpRequestException { StatusCode: StatusCodes.Status429TooManyRequests } => A2AError.Busy.Because(),
            _ => new A2AException(A2AError.Internal, A2AError.Internal.Message, exception) { Code = Unforeseen, Hint = "Try again, or tell the operator when it happened." },
        };
    }

    /// <summary>Makes the error of a failure of the host.</summary>
    /// <param name="exception">The failure.</param>
    /// <param name="field">The member of the request that it is about, because the host does not know the names of A2A.</param>
    internal static A2AException Map(AgentHostException exception, string? field = null)
    {
        A2AError error = exception.Code.ToString() switch
        {
            HostCodes.NotFound or HostCodes.InteractionUnknown => A2AError.InvalidParams,
            HostCodes.InputRejected => exception.IsTooLarge ? A2AError.TooLarge : A2AError.InvalidParams,
            HostCodes.UploadRejected => A2AError.ContentTypeNotSupported,
            HostCodes.VersionNotSupported => A2AError.VersionNotSupported,
            HostCodes.RunInProgress or HostCodes.InteractionPending or HostCodes.InteractionExpired or HostCodes.InteractionInvalid => A2AError.UnsupportedOperation,
            _ => A2AError.Internal,
        };
        return new A2AException(error, exception.Message, exception.InnerException)
        {
            Code = exception.Code.ToString(),
            Hint = exception.Hint.Length == 0 ? null : exception.Hint,
            Field = field,
        };
    }

    /// <summary>Makes the details that both bindings add to an error.</summary>
    internal static IReadOnlyList<WireErrorDetail> DetailsOf(A2AException exception)
    {
        var details = new List<WireErrorDetail>();
        Dictionary<string, string>? metadata = null;
        Add("code", exception.Code);
        Add("hint", exception.Hint);
        if (exception.Error == A2AError.VersionNotSupported)
        {
            Add("supportedVersions", A2AHeaders.ProtocolVersion);
        }

        if (exception.Error.Reason is not null || metadata is not null)
        {
            // An error that is not one of A2A's own has the code of the host as its reason, in a domain of its own.
            details.Add(new WireErrorDetail(ErrorInfoType)
            {
                Reason = exception.Error.Reason ?? exception.Code ?? exception.Error.Status,
                Domain = exception.Error.Reason is null ? "powersharp" : Domain,
                Metadata = metadata,
            });
        }

        if (exception.Field is { } field)
        {
            details.Add(new WireErrorDetail(BadRequestType) { FieldViolations = [new WireFieldViolation(field, exception.Message)] });
        }

        return details;

        void Add(string name, string? value)
        {
            if (value is not null)
            {
                (metadata ??= new Dictionary<string, string>(StringComparer.Ordinal)).Add(name, value);
            }
        }
    }
}

/// <summary>The codes of the host that the door treats in a way of its own.</summary>
internal static class HostCodes
{
    internal const string NotFound = "PSA4101";
    internal const string RunInProgress = "PSA4102";
    internal const string InteractionPending = "PSA4103";
    internal const string InteractionUnknown = "PSA4104";
    internal const string InteractionExpired = "PSA4105";
    internal const string InteractionInvalid = "PSA4106";
    internal const string BudgetExceeded = "PSA4108";
    internal const string ModelUnavailable = "PSA4109";
    internal const string InputRejected = "PSA4110";
    internal const string UploadRejected = "PSA4112";
    internal const string VersionNotSupported = "PSA4113";
    internal const string StoreFailure = "PSA4114";

    internal static bool Is(this AgentHostException exception, string code)
    {
        return exception.Code.ToString() == code;
    }
}
