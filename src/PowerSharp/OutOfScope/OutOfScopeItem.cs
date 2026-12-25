// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.OutOfScope;

/// <summary>
/// One row of the out-of-scope register as the runtime knows it: what is refused, why, which exception and operation error code answer a request,
/// and the alternatives to name (spec 37, FR-CMP-001, FR-CMP-011). The rows come from <c>docs/out-of-scope/register.json</c> through the generated
/// <see cref="OutOfScopeRegister"/>, so the page of the documentation and the texts of exceptions and operation errors cannot disagree.
/// </summary>
internal sealed class OutOfScopeItem
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="id">The stable identifier of the item.</param>
    /// <param name="name">The display name.</param>
    /// <param name="kind">The kind of the item.</param>
    /// <param name="reason">Why PowerSharp does not provide it.</param>
    /// <param name="failure">The exception for API callers.</param>
    /// <param name="operationErrorCode">The <c>PSA</c> code operations and tools return, or <see langword="null"/>.</param>
    /// <param name="alternatives">What callers use instead.</param>
    /// <param name="alternativeNote">The prose that stands in for the alternatives when there are none, or <see langword="null"/>.</param>
    /// <param name="requestKeys">The lowercase identifiers a request is looked up by.</param>
    /// <param name="requirements">The requirement IDs that define the behaviour.</param>
    public OutOfScopeItem(
        string id,
        string name,
        OutOfScopeKind kind,
        string reason,
        OutOfScopeFailure failure,
        string? operationErrorCode,
        OutOfScopeAlternative[] alternatives,
        string? alternativeNote,
        string[] requestKeys,
        string[] requirements)
    {
        Id = id;
        Name = name;
        Kind = kind;
        Reason = reason;
        Failure = failure;
        OperationErrorCode = operationErrorCode;
        Alternatives = alternatives;
        AlternativeNote = alternativeNote;
        RequestKeys = requestKeys;
        Requirements = requirements;

        string[] ids = new string[alternatives.Length];
        for (int i = 0; i < alternatives.Length; i++)
        {
            ids[i] = alternatives[i].Id;
        }

        AlternativeIds = ids;
        AlternativesText = TrimFinalPeriods(string.Join("; ", Texts(alternatives)));
    }

    /// <summary>Gets the stable identifier of the item.</summary>
    public string Id { get; }

    /// <summary>Gets the display name, for example <c>SWF export</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the kind of the item.</summary>
    public OutOfScopeKind Kind { get; }

    /// <summary>Gets why PowerSharp does not provide the capability.</summary>
    public string Reason { get; }

    /// <summary>Gets the exception that API callers get, or <see cref="OutOfScopeFailure.None"/> when the item is not present at all.</summary>
    public OutOfScopeFailure Failure { get; }

    /// <summary>Gets the <c>PSA</c> code that operations and tools return (<c>PSA3701</c> or <c>PSA3702</c>), or <see langword="null"/>.</summary>
    public string? OperationErrorCode { get; }

    /// <summary>Gets what callers use instead, in register order.</summary>
    public IReadOnlyList<OutOfScopeAlternative> Alternatives { get; }

    /// <summary>Gets the prose that stands in for the alternatives when there are none, or <see langword="null"/>.</summary>
    public string? AlternativeNote { get; }

    /// <summary>Gets the lowercase identifiers a request is looked up by (a file extension, a format name or a feature key).</summary>
    public IReadOnlyList<string> RequestKeys { get; }

    /// <summary>Gets the requirement IDs that define the behaviour.</summary>
    public IReadOnlyList<string> Requirements { get; }

    /// <summary>Gets the identifiers of the alternatives, in register order: the <c>expected</c> list of an operation error.</summary>
    public IReadOnlyList<string> AlternativeIds { get; }

    /// <summary>Gets the texts of the alternatives joined with <c>; </c>, without a final period, or the empty string when there are none.</summary>
    public string AlternativesText { get; }

    /// <summary>Gets the sentence that names the alternatives, such as <c>Alternatives: HTML5 export; PDF.</c>, or the empty string when there are none: the <c>hint</c> of an operation error.</summary>
    public string AlternativesSentence => Alternatives.Count == 0 ? string.Empty : "Alternatives: " + AlternativesText + ".";

    /// <summary>
    /// Returns the code an exception for this item carries: the operation error code of the item when it has one (<c>PSA3701</c> or <c>PSA3702</c>),
    /// otherwise <paramref name="fallback"/>.
    /// </summary>
    /// <param name="fallback">The code of the failure when the register names none.</param>
    /// <returns>The code.</returns>
    public DiagnosticCode ExceptionCode(DiagnosticCode fallback)
    {
        return OperationErrorCode is null ? fallback : DiagnosticCode.Parse(OperationErrorCode, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Builds the message of an exception for a request for this item: <paramref name="head"/> and the alternatives of the register (FR-CMP-011).
    /// </summary>
    /// <param name="head">What was requested and why it fails, on one line, without a final period.</param>
    /// <returns>The message, which ends with the alternatives sentence when the item has alternatives.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="head"/> is <see langword="null"/>.</exception>
    public string RefusalMessage(string head)
    {
        ArgumentNullException.ThrowIfNull(head);
        string subject = TrimFinalPeriods(head);
        return Alternatives.Count == 0 ? subject + "." : subject + ". " + AlternativesSentence;
    }

    private static string[] Texts(OutOfScopeAlternative[] alternatives)
    {
        string[] texts = new string[alternatives.Length];
        for (int i = 0; i < alternatives.Length; i++)
        {
            texts[i] = alternatives[i].Text;
        }

        return texts;
    }

    private static string TrimFinalPeriods(string text)
    {
        return text.TrimEnd('.', ' ');
    }
}
