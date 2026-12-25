// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The targets of the text operations (spec 11 sections 12.2 and 12.3): bodies, paragraphs, ranges and offsets of agent text.</summary>
internal static class TextTargets
{
    public const int MaxTargets = 1000;

    /// <summary>Resolves a text ref and its range; a range that does not fit is PSA1102 or PSA1103, with the text and the offsets that are valid.</summary>
    public static bool TryText(ValidationContext context, string? target, string pointer, [NotNullWhen(true)] out TextRefTarget? text)
    {
        text = null;
        if (Parse(context.Presentation, context.Aliases, context.OperationIndex, target) is not { Range: { } range } canonical)
        {
            return context.TryResolveText(target, pointer, out text);
        }

        ElementRef whole = canonical.WithRange(null);
        if (!context.TryResolveTarget(whole, pointer, out object? node))
        {
            return false;
        }

        if (TextRefResolver.TryResolve(context.Resolver, context.Presentation, canonical, out text, out RefError? error))
        {
            return true;
        }

        string? current = node switch
        {
            TextBody body => AgentText.GetText(body),
            Paragraph paragraph => AgentText.GetText(paragraph),
            _ => null,
        };
        if (current is null)
        {
            context.Report(
                PsaCodes.WrongTargetKind, pointer, error.Message, whole.ToString(), ["a text or para ref with a range"], node.GetType().Name,
                "Give the range on a text or para: ref, as in slide:257/shape:4/text/para:0@0..5.");
            return false;
        }

        if (error.Reason != RefErrorReason.InvalidRange)
        {
            TextOperationErrors.OutsideText(context, pointer, whole.ToString(), TextOperationErrors.Say($"The range {range} is outside the text."), current);
            return false;
        }

        Func<int, bool> isBoundary = node is TextBody valid ? offset => AgentText.IsBoundary(valid, offset) : offset => AgentText.IsBoundary((Paragraph)node, offset);
        int split = isBoundary(range.Start) ? range.End : range.Start;
        int before = split;
        int after = split;
        while (before > 0 && !isBoundary(before))
        {
            before--;
        }

        while (after < current.Length && !isBoundary(after))
        {
            after++;
        }

        TextOperationErrors.SplitsItem(context, pointer, whole.ToString(), range, split, before, after);
        return false;
    }

    /// <summary>Resolves an insertion point: a text or paragraph ref with an empty range.</summary>
    public static bool TryOffset(ValidationContext context, string? target, bool paragraphOnly, [NotNullWhen(true)] out TextRefTarget? text)
    {
        if (!TryText(context, target, "/target", out text))
        {
            return false;
        }

        ElementRef reference = Parse(context.Presentation, context.Aliases, context.OperationIndex, target)!;
        ElementRef whole = reference.WithRange(null);
        if (text.Kind == TextRefKind.Item || (paragraphOnly && text.Kind != TextRefKind.Paragraph))
        {
            context.Report(
                PsaCodes.WrongTargetKind, "/target", "The operation needs a place in " + (paragraphOnly ? "a paragraph." : "a paragraph or a text."), whole.ToString(),
                [paragraphOnly ? "a para: ref with an empty range" : "a text or para: ref with an empty range"], text.Kind.ToString(),
                "Give a paragraph and an offset in its text, as in slide:257/shape:4/text/para:0@5..5.");
            return false;
        }

        if (reference.Range is not { Length: 0 })
        {
            TextOperationErrors.OutsideText(
                context, "/target", whole.ToString(), reference.Range is null ? "The target has no offset." : "The target is a range, not an insertion point.", WholeText(text));
            return false;
        }

        return true;
    }

    /// <summary>Resolves a paragraph ref without a range.</summary>
    public static bool TryParagraph(ValidationContext context, string? target, string pointer, [NotNullWhen(true)] out Paragraph? paragraph)
    {
        return context.TryResolveTarget(target, pointer, out paragraph, "Give a paragraph ref without a run, as in slide:257/shape:4/text/para:0.")
            && RefuseRange(context, target, pointer);
    }

    /// <summary>Reports a range on a target that is changed as a whole.</summary>
    public static bool RefuseRange(ValidationContext context, string? target, string pointer)
    {
        if (Parse(context.Presentation, context.Aliases, context.OperationIndex, target) is not { Range: { } range } reference)
        {
            return true;
        }

        context.Report(
            PsaCodes.WrongTargetKind, pointer, "The operation changes whole paragraphs or texts, not a range.", reference.ToString(), [reference.WithRange(null).ToString()], range.ToString(),
            "Leave out the range @" + range.ToString() + "; to change part of a text use insertText and deleteText.");
        return false;
    }

    /// <summary>The body of a target that holds one: a text, a shape, a table cell or a SmartArt node; null for anything else.</summary>
    public static bool TryOwner(object node, out TextBody? body, [NotNullWhen(true)] out ModelNode? owner)
    {
        (body, owner) = node switch
        {
            TextBody text => (text, text),
            ITextBodyOwner holder => (holder.TextBody, (ModelNode)holder),
            _ => ((TextBody?)null, (ModelNode?)null),
        };
        return owner is not null;
    }

    /// <summary>Reports a target that has no text, with the way to one that has.</summary>
    public static void ReportNoText(ValidationContext context, object node, string pointer, string expected)
    {
        string? reference = ElementRef.TryOf(node, out ElementRef? found) ? found.ToString() : null;
        string at = reference ?? "slide:257/shape:4";
        (string kind, string hint) = node switch
        {
            Table => ("a table", "Address a cell of the table, as in " + at + "/cell:r0c0."),
            GroupShape => ("a group", "Address a shape inside the group; describe the group to get the refs of its shapes."),
            Slide => ("a slide", "Address a shape of the slide; add a text box with addShape if there is none."),
            PowerSharp.SmartArt.SmartArtFrame => ("a SmartArt graphic", "Address the text of one of its nodes; describe the shape to get their refs."),
            PowerSharp.SmartArt.SmartArtNode => ("a SmartArt node", "Address the text of the node: " + at + "/text."),
            Shape shape => ("a shape of kind " + shape.Kind, "This kind of shape has no text; put the text into a text box added with addShape."),
            InlineItem => ("a run", "Address the paragraph of the run, or a range of its text, as in slide:257/shape:4/text/para:0@0..5."),
            _ => ("a " + node.GetType().Name, "Read the deck to find the refs of shapes with text."),
        };
        context.Report(PsaCodes.WrongTargetKind, pointer, "The target is " + kind + ", but the operation needs " + expected + ".", reference, [expected], kind, hint);
    }

    /// <summary>Checks the text-edit lock of the shape that holds a text.</summary>
    public static bool CheckLock(ValidationContext context, ModelNode? node, bool overrideLocks, string pointer)
    {
        return ShapeOf(node) is not { } shape || ShapeTargets.CheckLock(context, shape, ShapeLockFlags.EditText, "editText", overrideLocks, pointer);
    }

    /// <summary>Checks a guard on the text of a target. An insertion point has no text of its own, so there the guard is on the whole paragraph or text.</summary>
    public static bool CheckExpectText(ValidationContext context, string? expectText, TextRefTarget text, string? target)
    {
        return text.Range.IsEmpty
            ? context.CheckExpectText(expectText, WholeText(text), "/expectText", target)
            : context.CheckExpectText(expectText, text, "/expectText", target);
    }

    public static string WholeText(TextRefTarget text)
    {
        return text.Range.Paragraph is { } paragraph ? AgentText.GetText(paragraph) : AgentText.GetText(text.Body!);
    }

    /// <summary>Resolves in an applier what <see cref="TryText"/> accepted, and keeps the view of the text before the change.</summary>
    public static TextRefTarget Text(ApplyContext context, string target)
    {
        if (Parse(context.Presentation, context.Aliases, context.OperationIndex, target) is not { } reference
            || !TextRefResolver.TryResolve(context.Resolver, context.Presentation, reference, out TextRefTarget? text, out _))
        {
            throw new InvalidOperationException("The target '" + MessageText.Sanitize(target) + "' does not address text; its validator should have rejected it.");
        }

        Changing(context, text.Body!);
        if (text.Paragraph is { } paragraph)
        {
            context.ReportChanging(RefOf(paragraph));
        }

        return text;
    }

    public static RichText.TextRange RangeOf(TextRefTarget text)
    {
        return text.Range.Paragraph is { } paragraph ? paragraph.GetRange(text.Range.Start, text.Range.Length) : text.Body!.GetRange(text.Range.Start, text.Range.Length);
    }

    public static void Changing(ApplyContext context, TextBody body)
    {
        if (ElementRef.TryOf(body, out ElementRef? reference))
        {
            context.ReportChanging(reference);
        }
    }

    public static ElementRef RefOf(ModelNode node)
    {
        return ElementRef.Of(node);
    }

    /// <summary>The targets of an operation that takes one in <c>target</c> or several in <c>targets</c>, with the pointer of each; null after an error.</summary>
    public static List<(string Target, string Pointer)>? List(ValidationContext context, string? target, IReadOnlyList<string>? targets, string? expectText = null)
    {
        if ((target is null) == (targets is null))
        {
            context.Report(
                PsaCodes.SchemaViolation, "/target", "The operation needs exactly one of target and targets.", null, ["target", "targets"], target is null ? "neither" : "both",
                "Give one ref in target, or a list of refs in targets.");
            return null;
        }

        if (targets is null)
        {
            return [(target!, "/target")];
        }

        if (targets.Count is 0 or > MaxTargets)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/targets", "targets holds 1 to 1000 refs.", null, ["1 to 1000 refs"], targets.Count.ToString(CultureInfo.InvariantCulture),
                "List at least one ref; split longer lists over several operations.");
            return null;
        }

        if (expectText is not null)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/expectText", "expectText guards one target, and targets is a list.", null, ["target with expectText"], "targets with expectText",
                "Use one operation with target and expectText for each text to guard.");
            return null;
        }

        var list = new List<(string, string)>(targets.Count);
        for (int i = 0; i < targets.Count; i++)
        {
            list.Add((targets[i], TextOperationErrors.Say($"/targets/{i}")));
        }

        return list;
    }

    public static IReadOnlyList<string> List(string? target, IReadOnlyList<string>? targets)
    {
        return targets ?? [target!];
    }

    internal static ElementRef? Parse(Presentation presentation, BatchAliases aliases, int index, string? target)
    {
        return !string.IsNullOrEmpty(target) && aliases.Expand(target, index, "/target", out string expanded) is null
            ? RefAliases.Normalize(presentation, expanded).Ref
            : null;
    }

    internal static Shape? ShapeOf(ModelNode? node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is Shape shape)
            {
                return shape;
            }
        }

        return null;
    }
}
