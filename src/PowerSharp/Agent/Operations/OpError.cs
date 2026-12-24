// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// An error of a batch of operations, as <see cref="ApplyResult"/> reports it (spec 38 section 6.3, FR-AIX-034): the index of the
/// operation, a stable <c>PSA</c> code, a message written for a model to act on, the JSON Pointer of the offending location, the target
/// ref, what was expected and found, and a hint.
/// </summary>
/// <remarks>
/// <para>
/// The engine makes one from each error of the stages of the pipeline and keeps their fields: <see cref="RequestError"/> from reading a
/// JSON request (<c>PSA3805</c>, <c>PSA3807</c>, <c>PSA3808</c>), <see cref="ValidationError"/> from the schema stage and the semantic
/// validators (<c>PSA3803</c> to <c>PSA3806</c>, <c>PSA3810</c> and the codes of the area chapters), and its own errors: a stale
/// <c>ifMatchVersion</c> (<c>PSA3801</c>) and an unexpected exception (<c>PSA3809</c>, with <see cref="CorrelationId"/>). An error without
/// a hint of its own gets the default hint of its code from the registry (<see cref="PsaCodes"/>, FR-AIX-141).
/// </para>
/// <para>
/// <see cref="Message"/> quotes only canonical refs, numbers and request text that is sanitized and truncated (FR-DIA-007).
/// <see cref="Expected"/> and <see cref="Found"/> are data, not prose: <see cref="Found"/> can hold request text as it is, so a consumer
/// that puts it in a prompt must treat it as untrusted. <see cref="Exception"/> is for the host's log only and never part of what a
/// model is shown.
/// </para>
/// </remarks>
public sealed class OpError
{
    /// <summary>Creates an error.</summary>
    /// <param name="code">The code.</param>
    /// <param name="operationIndex">The index of the operation, or <see langword="null"/> for the request as a whole.</param>
    /// <param name="operationId">The caller's <c>id</c> of the operation, or <see langword="null"/>.</param>
    /// <param name="jsonPointer">The JSON Pointer.</param>
    /// <param name="message">The message.</param>
    /// <param name="target">The target ref text, or <see langword="null"/>.</param>
    /// <param name="expected">What was expected.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">The hint of the error, or <see langword="null"/> for the default hint of the code.</param>
    /// <param name="correlationId">The correlation ID of an internal error, or <see langword="null"/>.</param>
    /// <param name="exception">The exception of an internal error, or <see langword="null"/>.</param>
    internal OpError(
        string code,
        int? operationIndex,
        string? operationId,
        string jsonPointer,
        string message,
        string? target,
        IReadOnlyList<string> expected,
        string? found,
        string? hint,
        string? correlationId = null,
        Exception? exception = null)
    {
        Code = code;
        OperationIndex = operationIndex;
        OperationId = operationId;
        JsonPointer = jsonPointer;
        Message = message;
        Target = target;
        Expected = expected;
        Found = found;
        Hint = hint ?? PsaCodes.DefaultHint(code);
        CorrelationId = correlationId;
        Exception = exception;
    }

    /// <summary>Gets the stable code: <c>PSA</c> and four digits, such as <c>PSA3803</c>.</summary>
    public string Code { get; }

    /// <summary>Gets the zero-based index of the operation in the batch, the <c>3</c> of <c>/ops/3</c>; <see langword="null"/> for an error of the request as a whole.</summary>
    public int? OperationIndex { get; }

    /// <summary>Gets the caller's <c>id</c> of the operation (<see cref="DeckOperation.Id"/>), or <see langword="null"/> when it has none or the error is not about one operation.</summary>
    public string? OperationId { get; }

    /// <summary>
    /// Gets the JSON Pointer (RFC 6901) of the offending location in the request, such as <c>/ops/3/bounds/width</c>; <c>/ops/3</c> for an
    /// operation as a whole, the member of the envelope for the envelope (<c>/ifMatchVersion</c>) and the empty string for the whole request.
    /// </summary>
    public string JsonPointer { get; }

    /// <summary>Gets the message, written for a model to act on.</summary>
    public string Message { get; }

    /// <summary>Gets the canonical text of the target ref the error is about, or <see langword="null"/> when it has none.</summary>
    public string? Target { get; }

    /// <summary>Gets what was expected, such as the valid range or the closest known names (up to three, closest first); empty when nothing more specific applies.</summary>
    public IReadOnlyList<string> Expected { get; }

    /// <summary>Gets what was found, or <see langword="null"/>.</summary>
    public string? Found { get; }

    /// <summary>Gets the hint that says how to fix the problem: the error's own, or else the default hint of its code; <see langword="null"/> when neither exists.</summary>
    public string? Hint { get; }

    /// <summary>
    /// Gets the correlation ID of an internal error (<c>PSA3809</c>, FR-AIX-139), which the caller quotes when it reports the error and
    /// which ties it to <see cref="Exception"/> in the host's log; <see langword="null"/> for every other error.
    /// </summary>
    public string? CorrelationId { get; }

    /// <summary>
    /// Gets the exception behind an internal error (<c>PSA3809</c>), for the host's log; <see langword="null"/> for every other error. It
    /// may quote document text, so it is never shown to a model.
    /// </summary>
    public Exception? Exception { get; }

    /// <summary>Returns the code, the pointer and the message.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return Code + " at " + (JsonPointer.Length == 0 ? "/" : JsonPointer) + ": " + Message;
    }

    /// <summary>Gives the error of an operation inside of another operation as an error of the outer one: its pointer begins at the outer operation.</summary>
    /// <param name="index">The position of the outer operation.</param>
    /// <param name="id">The id of the outer operation, or <see langword="null"/>.</param>
    /// <returns>The error.</returns>
    internal OpError Inside(int index, string? id)
    {
        return new OpError(Code, index, id, PointerOf(index) + JsonPointer, Message, Target, Expected, Found, Hint, CorrelationId, Exception);
    }

    /// <summary>Makes the error of a request that the reader rejected.</summary>
    /// <param name="error">The reader's error.</param>
    /// <returns>The error.</returns>
    internal static OpError From(RequestError error)
    {
        return new OpError(error.Code, error.OperationIndex, null, error.JsonPointer, error.Message, null, error.Expected, error.Found, error.Hint);
    }

    /// <summary>Makes the error of an operation that the schema stage or its validator rejected.</summary>
    /// <param name="error">The validation error.</param>
    /// <param name="operationId">The caller's <c>id</c> of the operation, or <see langword="null"/>.</param>
    /// <returns>The error.</returns>
    internal static OpError From(ValidationError error, string? operationId)
    {
        return new OpError(
            error.Code,
            error.OperationIndex < 0 ? null : error.OperationIndex,
            operationId,
            error.JsonPointer,
            error.Message,
            error.Target,
            error.Expected,
            error.Found,
            error.Hint);
    }

    /// <summary>Returns the JSON Pointer of an operation, <c>/ops/{index}</c>.</summary>
    /// <param name="index">The zero-based index.</param>
    /// <returns>The pointer.</returns>
    internal static string PointerOf(int index)
    {
        return "/ops/" + index.ToString(CultureInfo.InvariantCulture);
    }
}
