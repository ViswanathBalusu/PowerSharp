// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Accessibility;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Importing;

/// <summary>The order in which <see cref="MergeTextBoxesOperation"/> takes the text boxes.</summary>
[JsonConverter(typeof(TextBoxOrderConverter))]
public enum TextBoxOrder
{
    /// <summary>As a reader goes through them: rows from top to bottom.</summary>
    Reading = 0,

    /// <summary>As the operation lists them.</summary>
    Given = 1,
}

/// <summary>Writes <see cref="TextBoxOrder"/> as its camel-case name.</summary>
internal sealed class TextBoxOrderConverter() : JsonStringEnumConverter<TextBoxOrder>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>
/// Joins text boxes of a slide (<c>mergeTextBoxes</c>, spec 31 section 12.3, FR-IMP-475), such as the lines of an imported page. The first one in the order gets the paragraphs of the
/// others and the frame around all of them, and the others are deleted.
/// </summary>
public sealed record MergeTextBoxesOperation() : DeckOperation("mergeTextBoxes")
{
    /// <summary>Gets the refs of 2 to 100 text boxes of one slide that are in the same group, or in none.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the order of the texts.</summary>
    public TextBoxOrder Order { get; init; }
}

/// <summary>Validates and applies <see cref="MergeTextBoxesOperation"/>.</summary>
internal static class MergeTextBoxesOperations
{
    internal const int MaxTargets = 100;

    public static void Validate(MergeTextBoxesOperation operation, ValidationContext context)
    {
        if (operation.Targets.Count is < 2 or > MaxTargets)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/targets", "targets has 2 to 100 text boxes.", null, ["2 to 100 refs"], operation.Targets.Count.ToString(CultureInfo.InvariantCulture), "Merge at least two and at most 100 text boxes.");
            return;
        }

        var seen = new HashSet<Shape>(ReferenceEqualityComparer.Instance);
        Shape? first = null;
        for (int i = 0; i < operation.Targets.Count; i++)
        {
            string pointer = string.Create(CultureInfo.InvariantCulture, $"/targets/{i}");
            if (!context.TryResolveTarget(operation.Targets[i], pointer, out object? node))
            {
                continue;
            }

            string? problem = node is not AutoShape { IsTextBox: true } box ? "The target is not a text box."
                : box.Tree?.Parent is not Slide ? "The text box is not on a slide."
                : !seen.Add(box) ? "The text box is named twice."
                : first is not null && !ReferenceEquals(first.Parent, box.Parent) ? "The text box is on another slide or in another group than the first one."
                : null;
            if (problem is not null)
            {
                ImportOperationErrors.Report(context, ImportOperationErrors.CannotMerge, pointer, problem, found: operation.Targets[i]);
                continue;
            }

            first ??= (Shape)node;
        }
    }

    public static void Apply(MergeTextBoxesOperation operation, ApplyContext context)
    {
        AutoShape[] boxes = [.. operation.Targets.Select(context.ResolveReference<AutoShape>)];
        if (operation.Order == TextBoxOrder.Reading)
        {
            // Shapes that are hidden have no place in the reading order and go to the end.
            IReadOnlyList<Shape> order = ReadingOrder.Compute((Slide)boxes[0].Tree!.Parent!, context.Scope.Cancellation);
            var places = new Dictionary<Shape, int>(ReferenceEqualityComparer.Instance);
            for (int i = 0; i < order.Count; i++)
            {
                places[order[i]] = i;
            }

            boxes = [.. boxes.OrderBy(box => places.GetValueOrDefault(box, int.MaxValue))];
        }

        AutoShape target = boxes[0];
        var reference = ElementRef.Of(target);
        context.ReportChanging(reference);
        Rect2D frame = Union(boxes);
        TextBody body = target.EnsureTextBody();
        foreach (AutoShape box in boxes.Skip(1))
        {
            foreach (Paragraph paragraph in box.TextBody?.Paragraphs ?? [])
            {
                _ = body.InsertParagraph(body.Paragraphs.Count, paragraph.Clone());
            }

            context.ReportDeleted(ElementRef.Of(box));
            _ = box.ParentCollection!.Remove(box);
        }

        DeclaredTransform? old = target.Transform;
        target.Transform = new DeclaredTransform(frame.Location, frame.Size, old?.Rotation, old?.FlipHorizontal, old?.FlipVertical);
        context.ReportChanged(reference);
    }

    private static Rect2D Union(AutoShape[] boxes)
    {
        ShapeFrame[] frames = [.. boxes.Select(static box => box.GetEffectiveFrame().Value)];
        return Rect2D.FromEdges(
            new Length(frames.Min(static frame => frame.X.Emu)), new Length(frames.Min(static frame => frame.Y.Emu)),
            new Length(frames.Max(static frame => frame.X.Emu + frame.Width.Emu)), new Length(frames.Max(static frame => frame.Y.Emu + frame.Height.Emu)));
    }
}
