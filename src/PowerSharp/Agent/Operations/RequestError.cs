// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>What is wrong with a request that <see cref="RequestReader"/> rejects (spec 38 FR-AIX-132, FR-AIX-134, FR-AIX-138).</summary>
public enum RequestErrorKind
{
    /// <summary>The request is not well-formed JSON (RFC 8259), or nests deeper than 64 levels; code <c>PSA3805</c>.</summary>
    InvalidJson,

    /// <summary>The request has more bytes than <see cref="RequestLimits.MaxRequestBytes"/>; code <c>PSA3808</c>.</summary>
    RequestTooLarge,

    /// <summary><c>ops</c> has more operations than <see cref="RequestLimits.MaxOperations"/>; code <c>PSA3808</c>.</summary>
    TooManyOperations,

    /// <summary>An object has a member that its contract does not have; code <c>PSA3805</c>.</summary>
    UnknownMember,

    /// <summary>An object has the same member twice; code <c>PSA3805</c>.</summary>
    DuplicateMember,

    /// <summary>An object lacks a required member; code <c>PSA3805</c>.</summary>
    MissingMember,

    /// <summary>A value has the wrong JSON type, including <c>null</c> where the contract does not allow it; code <c>PSA3805</c>.</summary>
    WrongType,

    /// <summary>A value has the right JSON type but does not convert, such as a string that is not an element ref; code <c>PSA3805</c>.</summary>
    InvalidValue,

    /// <summary>An <c>op</c> names no registered operation; code <c>PSA3807</c>, with the closest known names in <see cref="RequestError.Expected"/>.</summary>
    UnknownOperation,
}

/// <summary>
/// An error of a request that <see cref="RequestReader"/> rejects: a stable code, a JSON Pointer to the offending location and the
/// <c>expected</c> and <c>found</c> values of spec 38 section 6.3, with a message written for a model to act on.
/// </summary>
/// <remarks>
/// <para>
/// The codes come from the operation-error catalog: <c>PSA3805</c> (schema violation) for malformed JSON and for unknown, duplicate,
/// missing and mistyped members (FR-AIX-134), <c>PSA3807</c> for an unknown <c>op</c> (FR-AIX-132) and <c>PSA3808</c> for a request past
/// <see cref="RequestLimits"/> (FR-AIX-138). The engine's <c>OpError</c> (T38.03.07) carries the same fields.
/// </para>
/// <para>
/// <see cref="JsonPointer"/> is an RFC 6901 JSON Pointer into the request: <c>/ops/3/bounds/width</c> for a member of the fourth operation,
/// the empty string for the whole request. For a missing member it points at the member that should be there. <see cref="Found"/> keeps
/// text from the request as it is; <see cref="Message"/> quotes it sanitized and truncated (FR-DIA-007).
/// </para>
/// </remarks>
public sealed class RequestError
{
    /// <summary>The code of a schema violation: malformed JSON, or an unknown, duplicate, missing or mistyped member.</summary>
    public const string SchemaViolationCode = "PSA3805";

    /// <summary>The code of an unknown <c>op</c>, <see cref="UnknownOperationError.ErrorCode"/>.</summary>
    public const string UnknownOperationCode = UnknownOperationError.ErrorCode;

    /// <summary>The code of a request past its limits.</summary>
    public const string RequestTooLargeCode = "PSA3808";

    /// <summary>Creates an error.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="pointer">The JSON Pointer.</param>
    /// <param name="operationIndex">The index of the operation in <c>ops</c>, or -1.</param>
    /// <param name="expected">The expected values.</param>
    /// <param name="found">The value found, or <see langword="null"/>.</param>
    /// <param name="message">The message.</param>
    internal RequestError(RequestErrorKind kind, string pointer, int operationIndex, IReadOnlyList<string> expected, string? found, string message)
    {
        Kind = kind;
        Code = kind switch
        {
            RequestErrorKind.RequestTooLarge or RequestErrorKind.TooManyOperations => RequestTooLargeCode,
            RequestErrorKind.UnknownOperation => UnknownOperationCode,
            _ => SchemaViolationCode,
        };
        JsonPointer = pointer;
        OperationIndex = operationIndex < 0 ? null : operationIndex;
        Expected = expected;
        Found = found;
        Message = message;
    }

    /// <summary>Creates the error of a shared JSON value (a length, a color) that has its own code and hint.</summary>
    /// <param name="code">The code of the value, such as <c>PSA0401</c>.</param>
    /// <param name="pointer">The JSON Pointer.</param>
    /// <param name="operationIndex">The index of the operation in <c>ops</c>, or -1.</param>
    /// <param name="expected">The forms that are allowed.</param>
    /// <param name="found">The value found, or <see langword="null"/>.</param>
    /// <param name="message">The message.</param>
    /// <param name="hint">The hint, or <see langword="null"/> for the default hint of the code.</param>
    internal RequestError(string code, string pointer, int operationIndex, IReadOnlyList<string> expected, string? found, string message, string? hint)
        : this(RequestErrorKind.InvalidValue, pointer, operationIndex, expected, found, message)
    {
        Code = code;
        Hint = hint;
    }

    /// <summary>
    /// Gets the operation error code: <c>PSA3805</c>, <c>PSA3807</c> or <c>PSA3808</c>, or the code of a shared value that does not parse
    /// (<c>PSA0401</c> for a length, <c>PSA0404</c> or <c>PSA0405</c> for a color string, <c>PSA1001</c> for a color object).
    /// </summary>
    public string Code { get; }

    /// <summary>Gets how to fix the error, or <see langword="null"/> when the default hint of <see cref="Code"/> applies.</summary>
    public string? Hint { get; }

    /// <summary>Gets what is wrong.</summary>
    public RequestErrorKind Kind { get; }

    /// <summary>Gets the JSON Pointer (RFC 6901) of the offending location, such as <c>/ops/3/bounds/width</c>; empty for the whole request.</summary>
    public string JsonPointer { get; }

    /// <summary>Gets the zero-based index of the operation in <c>ops</c> that the error is in, or <see langword="null"/> for the envelope.</summary>
    public int? OperationIndex { get; }

    /// <summary>
    /// Gets what was expected: the closest known names of an unknown member or <c>op</c> (up to three, closest first), the name of a
    /// missing member, the JSON type of a mistyped value, or the limit that was passed. Empty when nothing more specific applies.
    /// </summary>
    public IReadOnlyList<string> Expected { get; }

    /// <summary>
    /// Gets what was found: the unknown or duplicate member name, the unknown <c>op</c>, the JSON type of a mistyped value
    /// (<c>object</c>, <c>array</c>, <c>string</c>, <c>number</c>, <c>boolean</c> or <c>null</c>), or the size or count of a request past
    /// its limits; <see langword="null"/> for a missing member and for malformed JSON.
    /// </summary>
    public string? Found { get; }

    /// <summary>Gets the message, for example <c>The member 'colour' at /ops/0 is unknown. The closest known members are 'color', 'id' and 'as'.</c></summary>
    public string Message { get; }

    /// <summary>Returns the code and the message.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return Code + ": " + Message;
    }
}

/// <summary>The outcome of <see cref="RequestReader.Read(ReadOnlyMemory{byte}, OperationRegistry, RequestLimits?)"/>: a request, or the errors that reject it.</summary>
public sealed class RequestReadResult
{
    /// <summary>Creates a result.</summary>
    /// <param name="request">The request, or <see langword="null"/> when there are errors.</param>
    /// <param name="errors">The errors.</param>
    /// <param name="hasMoreErrors">Whether errors were left out after <see cref="RequestReader.MaxErrors"/>.</param>
    internal RequestReadResult(ApplyRequest? request, RequestError[] errors, bool hasMoreErrors)
    {
        Request = request;
        Errors = errors.AsReadOnly();
        HasMoreErrors = hasMoreErrors;
    }

    /// <summary>Gets the request, or <see langword="null"/> when the request is rejected.</summary>
    public ApplyRequest? Request { get; }

    /// <summary>Gets the errors in document order; empty when the request was read.</summary>
    public IReadOnlyList<RequestError> Errors { get; }

    /// <summary>Gets a value indicating whether the request has more errors than <see cref="Errors"/> lists (at most <see cref="RequestReader.MaxErrors"/>).</summary>
    public bool HasMoreErrors { get; }

    /// <summary>Gets a value indicating whether the request was read without errors.</summary>
    [MemberNotNullWhen(true, nameof(Request))]
    public bool Succeeded => Request is not null;
}
