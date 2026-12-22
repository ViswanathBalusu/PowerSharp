// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Declares paragraph formatting on paragraphs, or on all paragraphs of a text (spec 11 section 12.3, FR-TXT-424).</summary>
public sealed record SetParagraphFormatOperation() : DeckOperation("setParagraphFormat")
{
    /// <summary>Gets the ref of a paragraph, or of a text, shape or cell for all its paragraphs.</summary>
    public string? Target { get; init; }

    /// <summary>Gets several refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the formatting.</summary>
    public required ParagraphFormatJson Format { get; init; }

    /// <summary>Gets the text that <see cref="Target"/> is expected to hold, or its beginning.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class ParagraphFormatOperations
{
    public static void Validate(SetParagraphFormatOperation operation, ValidationContext context)
    {
        operation.Format.Validate(context, "/format");
        ValidateTargets(context, operation.Target, operation.Targets, operation.ExpectText, operation.OverrideLocks);
    }

    public static void Apply(SetParagraphFormatOperation operation, ApplyContext context)
    {
        ApplyPatch(context, operation.Target, operation.Targets, operation.Format.ToPatch());
    }

    /// <summary>Checks targets that are paragraphs or hold them.</summary>
    internal static void ValidateTargets(ValidationContext context, string? target, IReadOnlyList<string>? targets, string? expectText, bool overrideLocks)
    {
        foreach ((string reference, string pointer) in TextTargets.List(context, target, targets, expectText) ?? [])
        {
            if (!context.TryResolveTarget(reference, pointer, out object? node) || !TextTargets.RefuseRange(context, reference, pointer))
            {
                continue;
            }

            if (node is Paragraph paragraph)
            {
                _ = TextTargets.CheckLock(context, paragraph, overrideLocks, pointer);
                _ = context.CheckExpectText(expectText, AgentText.GetText(paragraph), "/expectText", reference);
            }
            else if (!TextTargets.TryOwner(node, out TextBody? body, out ModelNode? owner))
            {
                TextTargets.ReportNoText(context, node, pointer, "a paragraph, text, shape or cell");
            }
            else if (body is null)
            {
                context.Report(
                    PsaCodes.WrongTargetKind, pointer, "The target has no text yet, so it has no paragraph to format.", TextTargets.RefOf(owner).ToString(), ["a shape or cell with text"], "no text",
                    "Write the text first with setText on the same target.");
            }
            else
            {
                _ = TextTargets.CheckLock(context, owner, overrideLocks, pointer);
                _ = context.CheckExpectText(expectText, AgentText.GetText(body), "/expectText", reference);
            }
        }
    }

    internal static void ApplyPatch(ApplyContext context, string? target, IReadOnlyList<string>? targets, ParagraphFormatPatch patch)
    {
        foreach (string reference in TextTargets.List(target, targets))
        {
            ModelNode node = context.ResolveTarget<ModelNode>(reference);
            if (node is Paragraph paragraph)
            {
                using var batch = ChangeBatch.Begin(paragraph);
                BulkFormatting.ApplyPatch(paragraph.Properties, patch);
            }
            else
            {
                _ = TextTargets.TryOwner(node, out TextBody? body, out _);
                body!.ApplyParagraphFormat(patch);
            }

            context.ReportChanged(TextTargets.RefOf(node));
        }
    }
}
