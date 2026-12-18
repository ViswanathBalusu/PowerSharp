// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// A problem that the semantic validation of an operation found (spec 38 section 6.3, FR-AIX-034): a stable <c>PSA</c> code, the JSON
/// Pointer of the offending member, the target ref, what was expected and found, and a hint written for a model to act on.
/// </summary>
/// <remarks>
/// <para>
/// The engine's <c>OpError</c> (T38.03.07) wraps this type, as it wraps <see cref="RequestError"/>; the fields are the ones section 6.3
/// lists for an operation error. The codes the generic checks use are <see cref="UnknownTargetCode"/> (<c>PSA3803</c>),
/// <see cref="WrongTargetKindCode"/> (<c>PSA3804</c>), <see cref="SchemaViolationCode"/> (<c>PSA3805</c>),
/// <see cref="ValueOutOfRangeCode"/> (<c>PSA3806</c>) and <see cref="InvalidAliasCode"/> (<c>PSA3810</c>); an area validator reports
/// its own codes through <see cref="ValidationContext.Report"/>.
/// </para>
/// <para>
/// <see cref="Message"/> quotes only canonical refs, numbers and request text that is sanitized and truncated (FR-DIA-007). The members
/// <see cref="Expected"/> and <see cref="Found"/> are data, not prose: <see cref="Found"/> keeps request text as it is, so a consumer that
/// puts it in a prompt must treat it as untrusted.
/// </para>
/// </remarks>
public sealed class ValidationError
{
    /// <summary>The code of a target that does not exist: <c>PSA3803</c>.</summary>
    public const string UnknownTargetCode = "PSA3803";

    /// <summary>The code of a target that exists but has the wrong kind for the operation: <c>PSA3804</c>.</summary>
    public const string WrongTargetKindCode = "PSA3804";

    /// <summary>The code of a value that does not have the form the operation needs, such as text that is not an element ref: <c>PSA3805</c>.</summary>
    public const string SchemaViolationCode = "PSA3805";

    /// <summary>The code of a value out of range: <c>PSA3806</c>.</summary>
    public const string ValueOutOfRangeCode = "PSA3806";

    /// <summary>The code of a batch-local alias that is invalid, unknown or declared twice: <c>PSA3810</c>.</summary>
    public const string InvalidAliasCode = "PSA3810";

    /// <summary>Creates an error.</summary>
    /// <param name="code">The code.</param>
    /// <param name="operationIndex">The zero-based index of the operation in the batch.</param>
    /// <param name="jsonPointer">The JSON Pointer of the offending location.</param>
    /// <param name="message">The message.</param>
    /// <param name="target">The canonical target ref text, or <see langword="null"/>.</param>
    /// <param name="expected">What was expected, or <see langword="null"/>.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">The hint, or <see langword="null"/>.</param>
    internal ValidationError(
        string code,
        int operationIndex,
        string jsonPointer,
        string message,
        string? target,
        IReadOnlyList<string>? expected,
        string? found,
        string? hint)
    {
        Code = code;
        OperationIndex = operationIndex;
        JsonPointer = jsonPointer;
        Message = message;
        Target = target;
        Expected = expected ?? [];
        Found = found;
        Hint = hint;
    }

    /// <summary>Gets the stable code: <c>PSA</c> and four digits.</summary>
    public string Code { get; }

    /// <summary>Gets the zero-based index of the operation in the batch, the <c>3</c> of <c>/ops/3</c>.</summary>
    public int OperationIndex { get; }

    /// <summary>Gets the JSON Pointer (RFC 6901) of the offending member into the request, such as <c>/ops/3/bounds/width</c>.</summary>
    public string JsonPointer { get; }

    /// <summary>Gets the message, written for a model to act on.</summary>
    public string Message { get; }

    /// <summary>Gets the canonical text of the target ref the error is about, or <see langword="null"/> when it has none.</summary>
    public string? Target { get; }

    /// <summary>
    /// Gets what was expected: the valid range, the closest known names (up to three, closest first), or the kind of element the
    /// operation needs; empty when nothing more specific applies.
    /// </summary>
    public IReadOnlyList<string> Expected { get; }

    /// <summary>Gets what was found: the value out of range, the unknown alias, the kind of the target; or <see langword="null"/>.</summary>
    public string? Found { get; }

    /// <summary>Gets the hint that says how to fix the problem, or <see langword="null"/>.</summary>
    public string? Hint { get; }

    /// <summary>Returns the code, the pointer and the message.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return Code + " at " + (JsonPointer.Length == 0 ? "/" : JsonPointer) + ": " + Message;
    }
}
