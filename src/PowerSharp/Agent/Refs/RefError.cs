// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.AgentInterface;

/// <summary>Why a well-formed element ref does not resolve against a presentation (spec 38 section 4.2, FR-AIX-102).</summary>
/// <remarks>The values are stable: new reasons are only ever appended.</remarks>
public enum RefErrorReason
{
    /// <summary>
    /// The scope or step addresses an element by id or by name that the presentation does not have, for example a deleted slide or
    /// shape, a slide without animation timing or a shape without a text body. The default value.
    /// </summary>
    NotFound = 0,

    /// <summary>A positional step (<c>para:</c>, <c>run:</c>, <c>math:</c> and the like) is beyond the number of elements of its parent.</summary>
    IndexOutOfRange = 1,

    /// <summary>
    /// The step cannot follow its parent: no registered step resolver accepts the parent, for example <c>para:0</c> directly under a
    /// shape (it follows <c>text</c>) or <c>text</c> under a group.
    /// </summary>
    StepNotApplicable = 2,

    /// <summary>
    /// The scope or step is part of the grammar, but this build cannot resolve it: no step resolver is registered for it, or the
    /// document model does not have the element type yet.
    /// </summary>
    NotSupported = 3,

    /// <summary>
    /// A name alias such as <c>shape[name="…"]</c> matches more than one element, so it does not identify one: use one of the
    /// canonical refs the message lists.
    /// </summary>
    Ambiguous = 4,

    /// <summary>
    /// A text range does not fit the text it addresses because a boundary falls inside something that cannot be divided: a surrogate
    /// pair, a field or a math item (spec 11 section 6.5). A range that lies beyond the end of the text is
    /// <see cref="IndexOutOfRange"/>. <see cref="RefError.ValidLength"/> is set for both.
    /// </summary>
    InvalidRange = 5,
}

/// <summary>
/// Why a well-formed element ref does not resolve against a presentation: the failing step, a reason code and the nearest ancestor
/// that does resolve (spec 38 section 4.2, FR-AIX-102).
/// </summary>
/// <remarks>
/// <para>
/// Resolution failures are values, not exceptions: <see cref="RefResolver.Resolve(Presentation, ElementRef)"/> and
/// <see cref="ElementRef.Resolve(Presentation)"/> return them in <see cref="RefResolution.Error"/>. Syntax errors are a different
/// type, <see cref="RefSyntaxError"/>.
/// </para>
/// <para>
/// <see cref="Message"/> is written for a person or a model to act on. It names the ref, the failing step, what was found and the
/// nearest existing ancestor; it quotes only canonical ref text and numbers, never document content.
/// </para>
/// </remarks>
public sealed class RefError
{
    /// <summary>Initializes an error.</summary>
    /// <param name="reference">The ref that does not resolve.</param>
    /// <param name="stepIndex">The zero-based index of the failing step, or -1 when the scope fails.</param>
    /// <param name="reason">The reason code.</param>
    /// <param name="nearestAncestor">The longest prefix of <paramref name="reference"/> that resolves.</param>
    /// <param name="message">The full message.</param>
    /// <param name="closestNames">For a name alias that matches nothing, up to three closest names; otherwise <see langword="null"/>.</param>
    /// <param name="validLength">For a text range that does not fit, the length of the addressed text; otherwise <see langword="null"/>.</param>
    internal RefError(
        ElementRef reference,
        int stepIndex,
        RefErrorReason reason,
        ElementRef nearestAncestor,
        string message,
        IReadOnlyList<string>? closestNames = null,
        int? validLength = null)
    {
        Ref = reference;
        StepIndex = stepIndex;
        Reason = reason;
        NearestAncestor = nearestAncestor;
        Message = message;
        ClosestNames = closestNames ?? [];
        ValidLength = validLength;
    }

    /// <summary>
    /// Gets the ref that does not resolve. For an input alias that does not resolve (<see cref="RefAliases"/>) it is the canonical
    /// prefix before the alias, which does resolve, because the full canonical ref cannot be formed.
    /// </summary>
    public ElementRef Ref { get; }

    /// <summary>
    /// Gets the zero-based index in <see cref="ElementRef.Steps"/> of the step that does not resolve, or -1 when the scope itself does
    /// not resolve. For an input alias step it is the index the step would take in the canonical ref, which is the number of steps of
    /// <see cref="Ref"/>; for a text range (<see cref="TextRange"/>) the index of the step the range ends, whose text it addresses,
    /// or -1 for a ref that is only a scope.
    /// </summary>
    public int StepIndex { get; }

    /// <summary>Gets the reason code.</summary>
    public RefErrorReason Reason { get; }

    /// <summary>
    /// Gets the nearest existing ancestor: the ref made of the scope and the steps before <see cref="StepIndex"/>, without a range,
    /// which does resolve. It is <see cref="ElementRef.Deck"/> when the scope fails.
    /// </summary>
    public ElementRef NearestAncestor { get; }

    /// <summary>
    /// Gets, for an input name alias such as <c>shape[name="…"]</c> that matches nothing, up to three closest existing names in order
    /// of closeness (FR-AIX-102); empty for every other error.
    /// </summary>
    public IReadOnlyList<string> ClosestNames { get; }

    /// <summary>
    /// Gets, for a text range that does not fit the text it addresses (FR-AIX-103), the length of that text in UTF-16 code units, which
    /// is the largest valid end of a range; <see langword="null"/> for every other error.
    /// </summary>
    public int? ValidLength { get; }

    /// <summary>
    /// Gets the message, for example <c>Step 1 'shape:9' of 'slide:257/shape:9' does not resolve: the page has no shape with ID 9. The
    /// nearest existing ancestor is 'slide:257'.</c>
    /// </summary>
    public string Message { get; }

    /// <summary>Returns <see cref="Message"/>.</summary>
    /// <returns>The message, independent of the current culture.</returns>
    public override string ToString()
    {
        return Message;
    }

    /// <summary>Creates the error of a scope that does not resolve.</summary>
    /// <param name="reference">The ref.</param>
    /// <param name="reason">The reason code.</param>
    /// <param name="detail">What was found, a sentence that ends with a full stop.</param>
    /// <param name="ancestor">The nearest ancestor that exists; <see cref="ElementRef.Deck"/> by default.</param>
    /// <returns>The error.</returns>
    internal static RefError ForScope(ElementRef reference, RefErrorReason reason, string detail, ElementRef? ancestor = null)
    {
        string message = "The scope '" + reference.Scope.ToString() + "' of '" + reference.ToString() + "' does not resolve: " + detail
            + " The nearest existing ancestor is '" + (ancestor ?? ElementRef.Deck).ToString() + "'.";
        return new RefError(reference, -1, reason, ancestor ?? ElementRef.Deck, message);
    }

    /// <summary>Creates the error of a step that does not resolve.</summary>
    /// <param name="reference">The ref.</param>
    /// <param name="stepIndex">The zero-based index of the failing step.</param>
    /// <param name="reason">The reason code.</param>
    /// <param name="detail">What was found, a sentence that ends with a full stop.</param>
    /// <returns>The error, with the ref of the steps before <paramref name="stepIndex"/> as the nearest ancestor.</returns>
    internal static RefError ForStep(ElementRef reference, int stepIndex, RefErrorReason reason, string detail)
    {
        ReadOnlySpan<RefStep> steps = reference.StepSpan;
        var ancestor = new ElementRef(reference.Scope, steps[..stepIndex]);
        string message = "Step " + stepIndex.ToString(CultureInfo.InvariantCulture) + " '" + steps[stepIndex].ToString() + "' of '"
            + reference.ToString() + "' does not resolve: " + detail + " The nearest existing ancestor is '" + ancestor.ToString() + "'.";
        return new RefError(reference, stepIndex, reason, ancestor, message);
    }

    /// <summary>Creates the error of a scope alias such as <c>slide#9</c> that does not resolve.</summary>
    /// <param name="alias">The alias as written, without text that came from a document (<c>slide#9</c>).</param>
    /// <param name="reason">The reason code.</param>
    /// <param name="detail">What was found, a sentence that ends with a full stop.</param>
    /// <returns>The error, with <see cref="ElementRef.Deck"/> as the ref and as the nearest ancestor.</returns>
    internal static RefError ForAliasScope(string alias, RefErrorReason reason, string detail)
    {
        string message = "The scope '" + alias + "' does not resolve: " + detail + " The nearest existing ancestor is 'deck'.";
        return new RefError(ElementRef.Deck, -1, reason, ElementRef.Deck, message);
    }

    /// <summary>Creates the error of a step alias such as <c>shape#9</c> that does not resolve.</summary>
    /// <param name="prefix">The canonical ref before the alias, which resolves.</param>
    /// <param name="alias">The alias as written, with a name replaced by <c>...</c> (<c>shape[name="..."]</c>).</param>
    /// <param name="reason">The reason code.</param>
    /// <param name="detail">What was found, a sentence that ends with a full stop.</param>
    /// <param name="closestNames">Up to three closest names of a name alias, or <see langword="null"/>.</param>
    /// <returns>The error, with <paramref name="prefix"/> as the ref and as the nearest ancestor.</returns>
    internal static RefError ForAliasStep(ElementRef prefix, string alias, RefErrorReason reason, string detail, IReadOnlyList<string>? closestNames = null)
    {
        int index = prefix.StepSpan.Length;
        string message = "Step " + index.ToString(CultureInfo.InvariantCulture) + " '" + alias + "' after '" + prefix.ToString() + "' does not resolve: "
            + detail + " The nearest existing ancestor is '" + prefix.ToString() + "'.";
        return new RefError(prefix, index, reason, prefix, message, closestNames);
    }

    /// <summary>Creates the error of a ref that resolves but whose text range or text address is not valid.</summary>
    /// <param name="reference">The ref, with or without a range.</param>
    /// <param name="reason">The reason code.</param>
    /// <param name="detail">What was found, a sentence that ends with a full stop.</param>
    /// <param name="validLength">The length of the addressed text, or <see langword="null"/> when the ref addresses no text.</param>
    /// <returns>The error, with the ref without its range as the nearest ancestor.</returns>
    internal static RefError ForText(ElementRef reference, RefErrorReason reason, string detail, int? validLength)
    {
        ElementRef ancestor = reference.WithRange(null);
        string subject = reference.Range is { } range
            ? "The range '" + range.ToString() + "' of '" + reference.ToString() + "' does not resolve: "
            : "The ref '" + reference.ToString() + "' does not address text: ";
        string message = subject + detail + " The nearest existing ancestor is '" + ancestor.ToString() + "'.";
        return new RefError(reference, reference.StepSpan.Length - 1, reason, ancestor, message, null, validLength);
    }
}
