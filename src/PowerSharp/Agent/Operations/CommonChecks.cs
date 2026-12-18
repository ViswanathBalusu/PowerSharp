// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The checks that most operation validators need (spec 38 section 6.2, FR-AIX-034, FR-AIX-136, FR-AIX-212): the target exists
/// (<c>PSA3803</c>), has the right kind (<c>PSA3804</c>), a value is in range (<c>PSA3806</c>), and <c>$alias</c> refs of the batch
/// resolve (<c>PSA3810</c>). Each check reports to the <see cref="ValidationContext"/> and returns whether it passed, so that a
/// validator runs all its checks and the caller sees every problem at once.
/// </summary>
/// <remarks>
/// <para>
/// Target checks accept what an agent writes: a canonical ref, an input alias (<c>slide#3</c>, <c>slide:257/shape[name="Title 1"]</c>)
/// and a ref that starts with a batch alias (<c>$box/text</c>), resolved against the presentation in the state earlier operations of the
/// batch left (FR-AIX-136). A ref with a text range is also checked against the length of the addressed text (<c>PSA3806</c>, with the
/// valid length in <see cref="ValidationError.Expected"/>). The messages quote canonical refs and numbers only, or request text that is
/// sanitized and truncated, and carry the nearest existing ancestor or the closest names as the model's way to a valid ref.
/// </para>
/// <para>
/// The pointer arguments are relative to the operation, as for <see cref="ValidationContext.JsonPointerFor"/>: <c>/target</c> for the member
/// that holds the ref, <c>/bounds/width</c> for a nested value. A range check on a bounds extent is a check on the member that holds it,
/// so the error points at <c>/ops/3/bounds/width</c> (FR-AIX-212).
/// </para>
/// </remarks>
public static class CommonChecks
{
    private const string RefExample = "a ref such as slide:257/shape:4";

    /// <summary>Resolves the ref in an operation member to a model node, or reports why it does not resolve.</summary>
    /// <param name="context">The validation context.</param>
    /// <param name="target">The ref text: canonical, with input aliases, or starting with a batch alias (<c>$box/text</c>).</param>
    /// <param name="relativePointer">The pointer of the member that holds the ref, relative to the operation, such as <c>/target</c>.</param>
    /// <param name="reference">The canonical ref (without aliases), or <see langword="null"/> when the check fails.</param>
    /// <param name="node">The node the ref addresses, or <see langword="null"/> when the check fails.</param>
    /// <returns><see langword="true"/> when the ref resolves; otherwise an error is reported: <c>PSA3803</c> for a target that does not exist or is missing, <c>PSA3805</c> for text that is not a ref, <c>PSA3806</c> for a text range that does not fit, <c>PSA3810</c> for a wrong alias.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool TryResolveTarget(
        this ValidationContext context,
        string? target,
        string relativePointer,
        [NotNullWhen(true)] out ElementRef? reference,
        [NotNullWhen(true)] out object? node)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        reference = null;
        node = null;
        string pointer = context.JsonPointerFor(relativePointer);
        if (string.IsNullOrEmpty(target))
        {
            ReportMissing(context, pointer);
            return false;
        }

        ValidationError? aliasError = context.Aliases.Expand(target, context.OperationIndex, pointer, out string text);
        if (aliasError is not null)
        {
            context.Add(aliasError);
            return false;
        }

        RefAliasResult normalized = RefAliases.Normalize(context.Presentation, text);
        if (normalized.Ref is { } canonical)
        {
            return Resolve(context, canonical, pointer, out reference, out node);
        }

        if (normalized.Error is { } error)
        {
            ReportRefError(context, error, pointer, false);
        }
        else
        {
            context.Add(
                new ValidationError(
                    ValidationError.SchemaViolationCode,
                    context.OperationIndex,
                    pointer,
                    "The target '" + MessageText.Sanitize(target) + "' is not an element ref: " + normalized.SyntaxError + ".",
                    null,
                    [RefExample],
                    MessageText.Sanitize(target),
                    "Write the ref as a scope and steps separated by '/', as in slide:257/shape:4/text, or copy it from a DeckView."));
        }

        return false;
    }

    /// <summary>Resolves a parsed ref to a model node, or reports why it does not resolve.</summary>
    /// <param name="context">The validation context.</param>
    /// <param name="target">The canonical ref, or <see langword="null"/> for an operation that lacks it.</param>
    /// <param name="relativePointer">The pointer of the member that holds the ref, relative to the operation.</param>
    /// <param name="node">The node the ref addresses, or <see langword="null"/> when the check fails.</param>
    /// <returns><see langword="true"/> when the ref resolves; otherwise <c>PSA3803</c> or, for a text range that does not fit, <c>PSA3806</c> is reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool TryResolveTarget(
        this ValidationContext context,
        ElementRef? target,
        string relativePointer,
        [NotNullWhen(true)] out object? node)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        string pointer = context.JsonPointerFor(relativePointer);
        if (target is null)
        {
            node = null;
            ReportMissing(context, pointer);
            return false;
        }

        return Resolve(context, target, pointer, out _, out node);
    }

    /// <summary>Resolves the ref in an operation member to a node of the kind the operation needs, or reports why it does not.</summary>
    /// <typeparam name="TNode">The model type the operation needs, such as <see cref="Shape"/>, <see cref="Slide"/> or <see cref="TextBody"/>.</typeparam>
    /// <param name="context">The validation context.</param>
    /// <param name="target">The ref text: canonical, with input aliases, or starting with a batch alias.</param>
    /// <param name="relativePointer">The pointer of the member that holds the ref, relative to the operation, such as <c>/target</c>.</param>
    /// <param name="node">The node, or <see langword="null"/> when the check fails.</param>
    /// <returns>
    /// <see langword="true"/> when the ref resolves to a <typeparamref name="TNode"/>; otherwise the errors of
    /// <see cref="TryResolveTarget(ValidationContext, string?, string, out ElementRef?, out object?)"/>, or <c>PSA3804</c> when the target exists but has another kind.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool TryResolveTarget<TNode>(
        this ValidationContext context,
        string? target,
        string relativePointer,
        [NotNullWhen(true)] out TNode? node)
        where TNode : class
    {
        return context.TryResolveTarget(target, relativePointer, out node, null);
    }

    /// <summary>Resolves the ref in an operation member to a node of the kind the operation needs, or reports why it does not, with a hint for a wrong kind.</summary>
    /// <typeparam name="TNode">The model type the operation needs.</typeparam>
    /// <param name="context">The validation context.</param>
    /// <param name="target">The ref text: canonical, with input aliases, or starting with a batch alias.</param>
    /// <param name="relativePointer">The pointer of the member that holds the ref, relative to the operation, such as <c>/target</c>.</param>
    /// <param name="node">The node, or <see langword="null"/> when the check fails.</param>
    /// <param name="hint">The hint for the case that the target has another kind, such as <c>Use setCells with the same target.</c>, or <see langword="null"/> for the generic hint.</param>
    /// <returns><see langword="true"/> when the ref resolves to a <typeparamref name="TNode"/>; otherwise an error is reported (see the overload without a hint).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool TryResolveTarget<TNode>(
        this ValidationContext context,
        string? target,
        string relativePointer,
        [NotNullWhen(true)] out TNode? node,
        string? hint)
        where TNode : class
    {
        node = null;
        if (!context.TryResolveTarget(target, relativePointer, out ElementRef? reference, out object? resolved))
        {
            return false;
        }

        return CheckKind(context, reference, resolved, context.JsonPointerFor(relativePointer), hint, out node);
    }

    /// <summary>Resolves a parsed ref to a node of the kind the operation needs, or reports why it does not.</summary>
    /// <typeparam name="TNode">The model type the operation needs.</typeparam>
    /// <param name="context">The validation context.</param>
    /// <param name="target">The canonical ref, or <see langword="null"/> for an operation that lacks it.</param>
    /// <param name="relativePointer">The pointer of the member that holds the ref, relative to the operation.</param>
    /// <param name="node">The node, or <see langword="null"/> when the check fails.</param>
    /// <returns><see langword="true"/> when the ref resolves to a <typeparamref name="TNode"/>; otherwise <c>PSA3803</c>, <c>PSA3806</c> or <c>PSA3804</c> is reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool TryResolveTarget<TNode>(
        this ValidationContext context,
        ElementRef? target,
        string relativePointer,
        [NotNullWhen(true)] out TNode? node)
        where TNode : class
    {
        return context.TryResolveTarget(target, relativePointer, out node, null);
    }

    /// <summary>Resolves a parsed ref to a node of the kind the operation needs, or reports why it does not, with a hint for a wrong kind.</summary>
    /// <typeparam name="TNode">The model type the operation needs.</typeparam>
    /// <param name="context">The validation context.</param>
    /// <param name="target">The canonical ref, or <see langword="null"/> for an operation that lacks it.</param>
    /// <param name="relativePointer">The pointer of the member that holds the ref, relative to the operation.</param>
    /// <param name="node">The node, or <see langword="null"/> when the check fails.</param>
    /// <param name="hint">The hint for the case that the target has another kind, or <see langword="null"/> for the generic hint.</param>
    /// <returns><see langword="true"/> when the ref resolves to a <typeparamref name="TNode"/>; otherwise an error is reported (see the overload without a hint).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool TryResolveTarget<TNode>(
        this ValidationContext context,
        ElementRef? target,
        string relativePointer,
        [NotNullWhen(true)] out TNode? node,
        string? hint)
        where TNode : class
    {
        node = null;
        if (!context.TryResolveTarget(target, relativePointer, out object? resolved))
        {
            return false;
        }

        return CheckKind(context, target!, resolved, context.JsonPointerFor(relativePointer), hint, out node);
    }

    /// <summary>Resolves a ref to the text it addresses, with the range it stands for, or reports why there is no such text.</summary>
    /// <param name="context">The validation context.</param>
    /// <param name="target">The ref text of a <c>text</c>, <c>para:</c>, <c>run:</c> or <c>math:</c> step, with or without a range: canonical, with input aliases, or starting with a batch alias.</param>
    /// <param name="relativePointer">The pointer of the member that holds the ref, relative to the operation.</param>
    /// <param name="text">The text, or <see langword="null"/> when the check fails.</param>
    /// <returns>
    /// <see langword="true"/> when the ref addresses text and its range fits; otherwise the errors of
    /// <see cref="TryResolveTarget(ValidationContext, string?, string, out ElementRef?, out object?)"/>, <c>PSA3804</c> for a ref that does not address text,
    /// or <c>PSA3806</c> for a range that does not fit, with the valid length in <see cref="ValidationError.Expected"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool TryResolveText(
        this ValidationContext context,
        string? target,
        string relativePointer,
        [NotNullWhen(true)] out TextRefTarget? text)
    {
        text = null;
        if (!context.TryResolveTarget(target, relativePointer, out ElementRef? reference, out _))
        {
            return false;
        }

        if (TextRefResolver.TryResolve(context.Resolver, context.Presentation, reference, out text, out RefError? error))
        {
            return true;
        }

        ReportRefError(context, error, context.JsonPointerFor(relativePointer), true);
        return false;
    }

    /// <summary>Checks that a number lies within bounds, or reports <c>PSA3806</c> with the valid range.</summary>
    /// <typeparam name="T">The number type.</typeparam>
    /// <param name="context">The validation context.</param>
    /// <param name="value">The value.</param>
    /// <param name="minimum">The smallest valid value, or <see langword="null"/> for none.</param>
    /// <param name="maximum">The largest valid value, or <see langword="null"/> for none.</param>
    /// <param name="relativePointer">The pointer of the member that holds the value, relative to the operation, such as <c>/bounds/width</c>.</param>
    /// <returns><see langword="true"/> when the value is a number from <paramref name="minimum"/> to <paramref name="maximum"/> inclusive; <c>NaN</c> never is.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool CheckRange<T>(this ValidationContext context, T value, T? minimum, T? maximum, string relativePointer)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        if (!T.IsNaN(value) && (minimum is null || value >= minimum.Value) && (maximum is null || value <= maximum.Value))
        {
            return true;
        }

        string? low = minimum is { } min ? Format(min) : null;
        string? high = maximum is { } max ? Format(max) : null;
        ReportOutOfRange(context, Format(value), low, high, relativePointer);
        return false;
    }

    /// <summary>Checks that a length lies within bounds, or reports <c>PSA3806</c> with the valid range.</summary>
    /// <param name="context">The validation context.</param>
    /// <param name="value">The value.</param>
    /// <param name="minimum">The smallest valid length, or <see langword="null"/> for none; <c>Length.Zero</c> rejects a negative width or height (FR-AIX-212).</param>
    /// <param name="maximum">The largest valid length, or <see langword="null"/> for none.</param>
    /// <param name="relativePointer">The pointer of the member that holds the value, relative to the operation, such as <c>/bounds/width</c>.</param>
    /// <returns><see langword="true"/> when the length is from <paramref name="minimum"/> to <paramref name="maximum"/> inclusive.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool CheckRange(this ValidationContext context, Length value, Length? minimum, Length? maximum, string relativePointer)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        if ((minimum is null || value >= minimum.Value) && (maximum is null || value <= maximum.Value))
        {
            return true;
        }

        ReportOutOfRange(
            context,
            Format(value),
            minimum is { } min ? Format(min) : null,
            maximum is { } max ? Format(max) : null,
            relativePointer);
        return false;
    }

    /// <summary>
    /// Checks that an index addresses an existing item, or an insertion position, of a collection, or reports <c>PSA3806</c> with the
    /// valid indexes.
    /// </summary>
    /// <param name="context">The validation context.</param>
    /// <param name="index">The zero-based index.</param>
    /// <param name="count">The number of items in the collection now, including those that earlier operations of the batch added.</param>
    /// <param name="allowEnd">Whether <paramref name="count"/> itself is valid, as the position after the last item, for an insertion.</param>
    /// <param name="relativePointer">The pointer of the member that holds the index, relative to the operation.</param>
    /// <returns><see langword="true"/> when the index is valid.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public static bool CheckIndex(this ValidationContext context, int index, int count, bool allowEnd, string relativePointer)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        int last = allowEnd ? count : count - 1;
        if (index >= 0 && index <= last)
        {
            return true;
        }

        string found = Format(index);
        if (last < 0)
        {
            context.Report(
                ValidationError.ValueOutOfRangeCode,
                relativePointer,
                "The index " + found + " at " + context.JsonPointerFor(relativePointer) + " is out of range; the collection is empty, so no item can be addressed.",
                null,
                ["no valid index: the collection is empty"],
                found,
                "Add an item first, or insert at index 0.");
            return false;
        }

        ReportOutOfRange(context, found, "0", Format(last), relativePointer);
        return false;
    }

    private static bool Resolve(
        ValidationContext context,
        ElementRef target,
        string pointer,
        [NotNullWhen(true)] out ElementRef? reference,
        [NotNullWhen(true)] out object? node)
    {
        reference = null;
        if (!context.Resolver.TryResolve(context.Presentation, target, out node, out RefError? error))
        {
            ReportRefError(context, error, pointer, false);
            return false;
        }

        if (target.Range is not null && !TextRefResolver.TryResolve(context.Resolver, context.Presentation, target, out _, out RefError? rangeError))
        {
            ReportRefError(context, rangeError, pointer, false);
            node = null;
            return false;
        }

        reference = target;
        return true;
    }

    private static bool CheckKind<TNode>(
        ValidationContext context,
        ElementRef reference,
        object resolved,
        string pointer,
        string? hint,
        [NotNullWhen(true)] out TNode? node)
        where TNode : class
    {
        if (resolved is TNode typed)
        {
            node = typed;
            return true;
        }

        node = null;
        string wanted = typeof(TNode).Name;
        string found = resolved.GetType().Name;
        context.Add(
            new ValidationError(
                ValidationError.WrongTargetKindCode,
                context.OperationIndex,
                pointer,
                "The target '" + reference.ToString() + "' is " + Describe(resolved) + " (" + found + "), but the operation needs a " + wanted + ".",
                reference.ToString(),
                [wanted],
                found,
                hint ?? "Address a " + wanted + " instead; read the deck to find the refs of that kind."));
        return false;
    }

    private static void ReportMissing(ValidationContext context, string pointer)
    {
        context.Add(
            new ValidationError(
                ValidationError.UnknownTargetCode,
                context.OperationIndex,
                pointer,
                "The operation has no target at " + pointer + "; give the ref of the element to change.",
                null,
                [RefExample],
                null,
                "Read the deck to get refs, then pass one as the target."));
    }

    // Maps a RefError to the operation error codes: a text range that does not fit is PSA3806, a ref that does not address text but is
    // used as text is PSA3804, everything else is a target that does not exist, PSA3803.
    private static void ReportRefError(ValidationContext context, RefError error, string pointer, bool expectedText)
    {
        string code = ValidationError.UnknownTargetCode;
        string[] expected = [.. error.ClosestNames];
        string? found = null;
        string? hint = null;
        if (error.ValidLength is { } length)
        {
            code = ValidationError.ValueOutOfRangeCode;
            expected = ["0.." + length.ToString(CultureInfo.InvariantCulture)];
            found = error.Ref.Range?.ToString();
            hint = "Use a range inside the text, which has " + length.ToString(CultureInfo.InvariantCulture)
                + " UTF-16 code units, and do not split a surrogate pair, a field or a math item.";
        }
        else if (expectedText || (error.Ref.Range is not null && error.Reason == RefErrorReason.StepNotApplicable))
        {
            code = ValidationError.WrongTargetKindCode;
            expected = ["a text, paragraph or run ref"];
            hint = "Address text with a text, para: or run: ref, such as slide:257/shape:4/text or slide:257/shape:4/text@0..5.";
        }
        else
        {
            hint = error.ClosestNames.Count > 0
                ? "Use one of the closest names, or address the element by its ID."
                : "Read the deck to get the current refs; the nearest existing ancestor is '" + error.NearestAncestor.ToString() + "'.";
        }

        context.Add(new ValidationError(code, context.OperationIndex, pointer, error.Message, error.Ref.ToString(), expected, found, hint));
    }

    private static void ReportOutOfRange(ValidationContext context, string found, string? minimum, string? maximum, string relativePointer)
    {
        string range = (minimum, maximum) switch
        {
            (not null, not null) => minimum + ".." + maximum,
            (not null, null) => "at least " + minimum,
            (null, not null) => "at most " + maximum,
            _ => "a number",
        };
        string pointer = context.JsonPointerFor(relativePointer);
        string requirement = (minimum, maximum) switch
        {
            (not null, not null) => "between " + minimum + " and " + maximum,
            (not null, null) => "at least " + minimum,
            (null, not null) => "at most " + maximum,
            _ => "a finite number",
        };
        context.Add(
            new ValidationError(
                ValidationError.ValueOutOfRangeCode,
                context.OperationIndex,
                pointer,
                "The value " + found + " at " + pointer + " is out of range; it must be " + requirement + ".",
                null,
                [range],
                found,
                "Use a value that is " + requirement + "."));
    }

    private static string Describe(object node)
    {
        return node switch
        {
            Presentation => "the deck",
            Slide => "a slide",
            SlideLayout => "a layout",
            SlideMaster => "a master",
            GroupShape => "a group",
            GraphicFrame => "a graphic frame",
            Shape => "a shape",
            TextBody => "a text body",
            Paragraph => "a paragraph",
            _ => "an element",
        };
    }

    private static string Format<T>(T value)
        where T : INumber<T>
    {
        return value.ToString(null, CultureInfo.InvariantCulture);
    }

    private static string Format(Length value)
    {
        return value.Emu.ToString(CultureInfo.InvariantCulture) + " EMU";
    }
}
