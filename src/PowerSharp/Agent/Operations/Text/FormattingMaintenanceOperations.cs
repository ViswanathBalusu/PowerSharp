// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The <c>materializeFormatting</c> operation (spec 11 FR-TXT-246): inherited values become declared ones.</summary>
public sealed record MaterializeFormattingOperation() : DeckOperation("materializeFormatting")
{
    /// <summary>Gets one scope ref; the deck by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>The <c>removeRedundantFormatting</c> operation (spec 11 FR-TXT-147).</summary>
public sealed record RemoveRedundantFormattingOperation() : DeckOperation("removeRedundantFormatting")
{
    /// <summary>Gets one scope ref; the deck by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class FormattingMaintenanceOperations
{
    private static readonly TextSearchOptions s_deck = new() { Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes };

    public static void ValidateCopy(ValidationContext context, string from, IReadOnlyList<string> targets, bool overrideLocks)
    {
        if (TextTargets.TryText(context, from, "/source", out TextRefTarget? source) && source.Range.IsEmpty)
        {
            Empty(context, from, "/source", source);
        }

        foreach ((string target, string pointer) in TextTargets.List(context, null, targets) ?? [])
        {
            if (TextTargets.TryText(context, target, pointer, out TextRefTarget? text))
            {
                _ = TextTargets.CheckLock(context, text.Body, overrideLocks, pointer);
                if (text.Range.IsEmpty)
                {
                    Empty(context, target, pointer, text);
                }
            }
        }

        static void Empty(ValidationContext context, string target, string pointer, TextRefTarget text)
        {
            string current = TextTargets.WholeText(text);
            string whole = TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, target)!.WithRange(null).ToString();
            TextOperationErrors.OutsideText(
                context, pointer, whole, "The range is empty.", current, TextOperationErrors.Say($"Give a range, as in {whole}@0..{current.Length}."));
        }
    }

    public static void ApplyCopy(ApplyContext context, string from, IReadOnlyList<string> targets, bool includeParagraph)
    {
        foreach (string target in targets)
        {
            // The source is read again for each target: a change of the same text makes older ranges stale.
            TextRefTarget text = TextTargets.Text(context, target);
            ElementRef reference = TextTargets.Parse(context.Presentation, context.Aliases, context.OperationIndex, from)!;
            _ = TextRefResolver.TryResolve(context.Resolver, context.Presentation, reference, out TextRefTarget? source, out _);
            TextTargets.RangeOf(text).CopyFormatFrom(TextTargets.RangeOf(source!), includeParagraph);
            context.ReportChanged(text.Range.ToRef());
        }
    }

    public static void ValidateMaterialize(MaterializeFormattingOperation operation, ValidationContext context)
    {
        Validate(context, operation.Target, operation.Targets, operation.OverrideLocks);
    }

    public static void ApplyMaterialize(MaterializeFormattingOperation operation, ApplyContext context)
    {
        foreach (IGrouping<TextBody, TextScopeParagraph> body in Bodies(context, operation.Target, operation.Targets))
        {
            foreach (TextScopeParagraph entry in body)
            {
                entry.Paragraph.Materialize();
            }

            context.ReportChanged(TextTargets.RefOf(body.Key));
        }
    }

    public static void ValidateRemove(RemoveRedundantFormattingOperation operation, ValidationContext context)
    {
        Validate(context, operation.Target, operation.Targets, operation.OverrideLocks);
    }

    public static void ApplyRemove(RemoveRedundantFormattingOperation operation, ApplyContext context)
    {
        foreach (IGrouping<TextBody, TextScopeParagraph> body in Bodies(context, operation.Target, operation.Targets))
        {
            if (RedundantFormattingRemover.Remove(body.Select(static entry => entry.Paragraph)) > 0)
            {
                context.ReportChanged(TextTargets.RefOf(body.Key));
            }
        }
    }

    private static void Validate(ValidationContext context, string? target, IReadOnlyList<string>? targets, bool overrideLocks)
    {
        if (TextScopes.Validate(context, target, targets, s_deck, overrideLocks) is { } scope)
        {
            TextScopes.CheckLocks(context, scope.Select(static entry => entry.Body).Distinct(), overrideLocks);
        }
    }

    private static List<IGrouping<TextBody, TextScopeParagraph>> Bodies(ApplyContext context, string? target, IReadOnlyList<string>? targets)
    {
        return TextScopes.Resolve(context, target, targets, s_deck).GroupBy(static entry => entry.Body).ToList();
    }
}
