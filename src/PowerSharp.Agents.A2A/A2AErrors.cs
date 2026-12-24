// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Agents.A2A;

/// <summary>An error of A2A 1.0 with its three spellings: the JSON-RPC code, the HTTP status with the status of google.rpc, and the reason of <c>ErrorInfo</c> (A2A 1.0 section 5.4).</summary>
/// <param name="RpcCode">The JSON-RPC code.</param>
/// <param name="HttpStatus">The HTTP status.</param>
/// <param name="Status">The name of the status in an HTTP error.</param>
/// <param name="Reason">The reason, or <see langword="null"/> for an error that is not one of A2A's own.</param>
/// <param name="Message">What the error says when nothing more exact is known.</param>
internal sealed record A2AError(int RpcCode, int HttpStatus, string Status, string? Reason, string Message)
{
    private const string FailedPrecondition = "FAILED_PRECONDITION";
    private const string InvalidArgument = "INVALID_ARGUMENT";

    internal static A2AError TaskNotFound { get; } = new(-32001, 404, "NOT_FOUND", "TASK_NOT_FOUND", "You have no such task.");

    internal static A2AError TaskNotCancelable { get; } = new(-32002, 400, FailedPrecondition, "TASK_NOT_CANCELABLE", "The task has ended, so nothing of it can be cancelled.");

    internal static A2AError PushNotificationNotSupported { get; } =
        new(-32003, 400, FailedPrecondition, "PUSH_NOTIFICATION_NOT_SUPPORTED", "This agent sends no push notifications. Subscribe to the task instead.");

    internal static A2AError UnsupportedOperation { get; } = new(-32004, 400, FailedPrecondition, "UNSUPPORTED_OPERATION", "This agent does not have the operation.");

    internal static A2AError ContentTypeNotSupported { get; } = new(-32005, 400, InvalidArgument, "CONTENT_TYPE_NOT_SUPPORTED", "The agent does not take content of this type.");

    internal static A2AError VersionNotSupported { get; } =
        new(-32009, 400, FailedPrecondition, "VERSION_NOT_SUPPORTED", "This agent speaks A2A 1.0. Send the header A2A-Version with the value 1.0.");

    internal static A2AError InvalidParams { get; } = new(-32602, 400, InvalidArgument, null, "The request is not valid.");

    internal static A2AError InvalidRequest { get; } = new(-32600, 400, InvalidArgument, null, "The request is not valid.");

    internal static A2AError ParseError { get; } = new(-32700, 400, InvalidArgument, null, "The body is not valid JSON.");

    internal static A2AError MethodNotFound { get; } = new(-32601, 404, "NOT_FOUND", null, "There is no such method.");

    internal static A2AError Internal { get; } = new(-32603, 500, "INTERNAL", null, "The server could not answer.");

    internal static A2AError Unavailable { get; } = new(-32603, 503, "UNAVAILABLE", null, "The server is shutting down.");

    internal static A2AError Busy { get; } = new(-32603, 429, "RESOURCE_EXHAUSTED", null, "Too much goes on at a time. Wait until something has ended, or cancel it.");

    internal static A2AError Unauthenticated { get; } = new(-32600, 401, "UNAUTHENTICATED", null, "Sign in first.");

    internal static A2AError UnsupportedBody { get; } = new(-32600, 415, InvalidArgument, null, "The body of the request is JSON.");

    internal static A2AError TooLarge { get; } = new(-32600, 413, InvalidArgument, null, "The request is larger than the server allows.");

    /// <summary>Makes the failure that a request ends with.</summary>
    internal A2AException Because(string? message = null, string? field = null)
    {
        return new A2AException(this, message ?? Message) { Field = field };
    }
}

/// <summary>A request that ends with an error of A2A. No text of a client is in it.</summary>
internal sealed class A2AException(A2AError error, string message, Exception? innerException = null) : Exception(message, innerException)
{
    /// <summary>Gets which error it is.</summary>
    internal A2AError Error { get; } = error;

    /// <summary>Gets the member of the request that is wrong, as a path such as <c>message.parts[0].text</c>, or <see langword="null"/>.</summary>
    internal string? Field { get; init; }

    /// <summary>Gets the PSA code of the host, or <see langword="null"/>.</summary>
    internal string? Code { get; init; }

    /// <summary>Gets what to do, or <see langword="null"/>.</summary>
    internal string? Hint { get; init; }
}
