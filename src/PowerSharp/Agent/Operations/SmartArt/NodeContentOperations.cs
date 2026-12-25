// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class SetSmartArtNodeTextOperations
{
    public static void Validate(SetSmartArtNodeTextOperation operation, ValidationContext context)
    {
        bool found = SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node);
        if ((operation.Text is null) == (operation.Paragraphs is null))
        {
            context.Report(PsaCodes.SchemaViolation, "/text", "setSmartArtNodeText needs exactly one of text and paragraphs.", null, ["text", "paragraphs"], operation.Text is null ? "neither" : "both", "Give text for plain text, or paragraphs for runs, levels and bullets.");
        }

        if (operation.Text is { } plain)
        {
            _ = SmartArtTargets.CheckText(context, plain, "/text");
        }

        if (operation.Paragraphs is { } paragraphs)
        {
            TextContent.Validate(new TextContentJson { Paragraphs = paragraphs }, context, "/paragraphs");
            _ = SmartArtTargets.CheckText(context, string.Join('\n', paragraphs.Select(static p => p?.Text ?? string.Concat(p?.Runs?.Select(static run => run?.Text) ?? []))), "/paragraphs");
        }
        if (found && operation.ExpectText is { } expected)
        {
            string current = SmartArtTextScope.TextOf(node!);
            if (!string.Equals(current, expected, StringComparison.Ordinal))
            {
                context.Report(PsaCodes.GuardMismatch, "/expectText", PsaCodes.Format(PsaCodes.GuardMismatch, "The node has another text."), operation.Target, [MessageText.Sanitize(expected)], MessageText.Sanitize(current), "Read the diagram again.");
            }
        }
    }

    public static void Apply(SetSmartArtNodeTextOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, node);
        context.ReportChanged(ElementRef.Of(node));
        if (operation.Text is { } text)
        {
            node.SetText(text);
        }
        else
        {
            TextContent.Replace(node.Text, 0, node.Text.Paragraphs.Count, operation.Paragraphs!, keep: true, context);
        }

        changes.Report(context);
    }
}

internal static class SetSmartArtNodeFormatOperations
{
    public static void Validate(SetSmartArtNodeFormatOperation operation, ValidationContext context)
    {
        bool found = SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node);
        var request = SmartArtFormatRequest.Parse(context, operation, operation.Fill, operation.Line, operation.Effects);
        if (operation.Fill is null && operation.Line is null && operation.Effects is null && operation.Geometry is null && operation.Placement is null && operation.Reset != true)
        {
            context.Report(PsaCodes.SchemaViolation, "", "setSmartArtNodeFormat needs a change.", null, ["fill", "line", "effects", "geometry", "placement", "reset"], "none", "Give at least one of them.");
        }

        // A validator only reads: asking for the shapes of a diagram without presentation points would build them.
        if (found && node!.Diagram.Data.GetPresentationPoints(node.ModelId).Count > 0 && SmartArtTargets.Shapes(node, operation.Shape) is null)
        {
            string[] names = [.. node!.Format.Shapes.Select(static shape => shape.PresentationName)];
            SmartArtErrors.Report(context, SmartArtErrors.UnknownShapeName, "/shape", target: operation.Target, expected: names, found: MessageText.Sanitize(operation.Shape ?? "primary"));
        }

        // An effect graph cannot be edited effect by effect.
        if (found && operation.Reset != true && request.Effects is { Inherit: false, None: false }
            && node!.Diagram.Data.GetPresentationPoints(node.ModelId).Count > 0 && SmartArtTargets.Shapes(node, operation.Shape) is { } shapes
            && shapes.Any(static shape => shape.Effects is EffectDag))
        {
            context.Report(
                "PSA1009", "/effects", PsaCodes.Format("PSA1009", "The shape has an effect graph, which cannot be edited effect by effect."), operation.Target,
                ["reset true", "effects none or inherit"], "effectDag", "Reset the node in the same operation, or remove the graph with \"none\" or \"inherit\".");
        }

        if (operation.Geometry is { } token && !PresetShapeTokens.TryParse(token, out _))
        {
            SmartArtErrors.Report(context, SmartArtErrors.UnknownGeometry, "/geometry", expected: [.. PresetCatalog.Suggest(token).Select(static entry => entry.Token)], found: MessageText.Sanitize(token));
        }

        if (operation.Placement is { } placement)
        {
            Check(context, placement);
        }
    }

    public static void Apply(SetSmartArtNodeFormatOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, node);
        context.ReportChanged(ElementRef.Of(node));
        if (operation.Reset == true)
        {
            node.Format.Reset();
        }

        var request = SmartArtFormatRequest.Of(operation);
        foreach (SmartArtShapeFormat shape in SmartArtTargets.Shapes(node, operation.Shape) ?? [])
        {
            if (request.Fill is { } fill)
            {
                shape.Fill = fill.Resolve(context, null);
            }

            if (request.Line is { } line)
            {
                shape.Line = line.Change(shape.Line);
            }

            if (request.Effects is { } effects)
            {
                shape.Effects = effects.Apply(shape.Effects, () => shape.GetEffective().Shape.Effects.Value as EffectList ?? EffectList.Empty, merge: true);
            }

            if (operation.Geometry is { } token && PresetShapeTokens.TryParse(token, out PresetShape preset))
            {
                shape.SetGeometry(preset);
            }

            if (operation.Placement is { } given)
            {
                shape.Placement = Merge(shape.Placement, given);
            }
        }

        changes.Report(context);
    }

    private static CustomPlacement Merge(CustomPlacement now, SmartArtPlacementJson given)
    {
        return new CustomPlacement(
            given.SizeX is { } x ? new Length(x) : now.SizeX,
            given.SizeY is { } y ? new Length(y) : now.SizeY,
            Part(given.ScaleX) ?? now.ScaleX,
            Part(given.ScaleY) ?? now.ScaleY,
            Part(given.LinearFactorX) ?? now.LinearFactorX,
            Part(given.LinearFactorY) ?? now.LinearFactorY,
            Part(given.NeighborFactorX) ?? now.NeighborFactorX,
            Part(given.NeighborFactorY) ?? now.NeighborFactorY,
            Part(given.RadialScale) ?? now.RadialScale,
            Part(given.RadialIncrement) ?? now.RadialIncrement,
            given.Degrees is { } degrees ? Angle.FromDegrees(degrees) : now.Angle,
            given.FlipHorizontal ?? now.FlipHorizontal,
            given.FlipVertical ?? now.FlipVertical,
            given.CustomText ?? now.CustomText);

        static Ratio? Part(double? percent)
        {
            return percent is { } value ? Ratio.FromPercent(value) : null;
        }
    }

    private static void Check(ValidationContext context, SmartArtPlacementJson placement)
    {
        foreach ((string name, long? value) in (ReadOnlySpan<(string, long?)>)[("sizeX", placement.SizeX), ("sizeY", placement.SizeY)])
        {
            if (value is < 0 or > int.MaxValue)
            {
                Range(context, name, "0 to 2147483647 EMU", SmartArtTargets.Number(value.Value));
            }
        }

        (string, double?)[] percents =
        [
            ("scaleX", placement.ScaleX), ("scaleY", placement.ScaleY), ("linearFactorX", placement.LinearFactorX), ("linearFactorY", placement.LinearFactorY),
            ("neighborFactorX", placement.NeighborFactorX), ("neighborFactorY", placement.NeighborFactorY), ("radialScale", placement.RadialScale), ("radialIncrement", placement.RadialIncrement),
        ];
        foreach ((string name, double? value) in percents)
        {
            if (value is { } percent && !(percent >= -10_000 && percent <= 10_000))
            {
                Range(context, name, "-10000 to 10000 percent", percent.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        if (placement.Degrees is { } degrees && !(degrees >= -3600 && degrees <= 3600))
        {
            Range(context, "angle", "-3600 to 3600 degrees", degrees.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private static void Range(ValidationContext context, string member, string expected, string found)
    {
        context.Report(PsaCodes.ValueOutOfRange, "/placement/" + member, member + " is out of range.", null, [expected], found, "Give a value in the range.");
    }
}

internal static class SetSmartArtNodePictureOperations
{
    public static void Validate(SetSmartArtNodePictureOperation operation, ValidationContext context)
    {
        if (SmartArtTargets.TryNode(context, operation.Target, out SmartArtNode? node)
            && (node.IsHidden || node.Diagram.Definitions?.Layout is not { } layout || SmartArtDiagram.NamesOf(layout.Root, static shown => shown.HoldsPicture).Count == 0))
        {
            SmartArtErrors.Report(context, SmartArtErrors.NoPictureShape, "/target", target: operation.Target);
        }

        _ = ImageSourceResolver.Resolve(context, operation.Image, "/image");
    }

    public static void Apply(SetSmartArtNodePictureOperation operation, ApplyContext context)
    {
        SmartArtNode node = context.ResolveReference<SmartArtNode>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, node);
        context.ReportChanged(ElementRef.Of(node));
        node.SetPicture(ImageSourceResolver.Add(context, ImageSourceResolver.Take(operation.Image)));
        changes.Report(context);
    }
}
