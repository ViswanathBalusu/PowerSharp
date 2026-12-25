// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class ConvertTextToSmartArtOperations
{
    public static void Validate(ConvertTextToSmartArtOperation operation, ValidationContext context)
    {
        if (operation.Layout is not (null or SmartArtTargets.Auto))
        {
            _ = SmartArtTargets.Layout(context, operation.Layout, "/layout");
        }

        _ = SmartArtTargets.ColorStyle(context, operation.ColorStyle);
        _ = SmartArtTargets.QuickStyle(context, operation.QuickStyle);
        if (!context.TryResolveTarget(operation.Target, "/target", out ElementRef? reference, out object? value))
        {
            return;
        }

        if (value is not AutoShape shape)
        {
            context.Report(
                PsaCodes.WrongTargetKind, "/target", "Only a shape with text becomes a diagram.", reference.ToString(), ["a text box or shape"],
                value is Shape other ? other.Kind.ToString() : value.GetType().Name, "Target a shape that has text.");
            return;
        }

        Paragraph[] paragraphs = [.. TextToSmartArtConverter.TextParagraphs(shape)];
        if (paragraphs.Length == 0)
        {
            SmartArtErrors.Report(context, SmartArtErrors.NoParagraphs, "/target", target: reference.ToString());
        }
        else if (paragraphs.Length > SmartArtTargets.MaxNodes)
        {
            SmartArtErrors.Report(context, SmartArtErrors.InvalidTree, "/target", "A diagram has at most " + SmartArtTargets.Number(SmartArtTargets.MaxNodes) + " nodes.");
        }
    }

    public static void Apply(ConvertTextToSmartArtOperation operation, ApplyContext context)
    {
        AutoShape shape = context.ResolveReference<AutoShape>(operation.Target);
        SmartArtLayout layout;
        if (operation.Layout is null or SmartArtTargets.Auto)
        {
            IReadOnlyList<LayoutRecommendation> ranked =
                SmartArtLibrary.BuiltIn.RecommendLayouts(TextToSmartArtConverter.SpecsOf([.. TextToSmartArtConverter.TextParagraphs(shape)]));
            layout = ranked[0].Layout;
            context.ReportData(SmartArtTargets.Data(ranked));
        }
        else
        {
            layout = SmartArtTargets.Layout(new ValidationContext(context.Presentation, context.OperationIndex), operation.Layout, "/layout");
        }

        var reference = ElementRef.Of(shape);
        context.ReportChanging(reference);
        SmartArtFrame frame = shape.ConvertTextToSmartArt(layout, new SmartArtCreateOptions
        {
            ColorStyle = operation.ColorStyle is { } colors ? Enum.Parse<SmartArtColorStyle>(colors) : SmartArtColorStyle.ColoredFillAccent1,
            QuickStyle = operation.QuickStyle is { } quick ? Enum.Parse<SmartArtQuickStyle>(quick) : SmartArtQuickStyle.SimpleFill,
        });
        context.ReportChanged(ElementRef.Of(frame));
        List<(ElementRef Reference, bool Hidden)> created = SmartArtChangeReporter.Nodes(frame);
        foreach ((ElementRef node, _) in created)
        {
            context.ReportCreated(node);
        }

        SmartArtChangeReporter.WarnHidden(context, frame, [.. created.Where(static node => node.Hidden).Select(static node => node.Reference)]);
    }
}
