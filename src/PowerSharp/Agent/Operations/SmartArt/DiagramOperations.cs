// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class SetSmartArtStyleOperations
{
    public static void Validate(SetSmartArtStyleOperation operation, ValidationContext context)
    {
        _ = SmartArtTargets.TryFrame(context, operation.Target, out _);
        if (operation.ColorStyle is null && operation.QuickStyle is null)
        {
            context.Report(PsaCodes.SchemaViolation, "", "setSmartArtStyle needs colorStyle, quickStyle or both.", null, ["colorStyle", "quickStyle"], "none", "Give at least one of them.");
        }

        _ = SmartArtTargets.ColorStyle(context, operation.ColorStyle);
        _ = SmartArtTargets.QuickStyle(context, operation.QuickStyle);
    }

    public static void Apply(SetSmartArtStyleOperation operation, ApplyContext context)
    {
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, frame);
        if (operation.ColorStyle is { } colors)
        {
            frame.Diagram.SetColorStyle(Enum.Parse<SmartArtColorStyle>(colors));
        }

        if (operation.QuickStyle is { } quick)
        {
            frame.Diagram.SetQuickStyle(Enum.Parse<SmartArtQuickStyle>(quick));
        }

        changes.Report(context);
    }
}

internal static class SetSmartArtLayoutOperations
{
    public static void Validate(SetSmartArtLayoutOperation operation, ValidationContext context)
    {
        _ = SmartArtTargets.TryFrame(context, operation.Target, out _);
        if (operation.Layout != SmartArtTargets.Auto)
        {
            _ = SmartArtTargets.Layout(context, operation.Layout, "/layout");
        }
    }

    public static void Apply(SetSmartArtLayoutOperation operation, ApplyContext context)
    {
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        SmartArtLayout layout;
        if (operation.Layout == SmartArtTargets.Auto)
        {
            var options = new LayoutRecommendationOptions();
            IReadOnlyList<LayoutRecommendation> ranked = LayoutRecommender.Recommend(SmartArtLibrary.BuiltIn, LayoutRecommender.FeaturesOf(frame.Diagram), options);
            layout = LayoutRecommender.First(ranked, options).Layout;
            context.ReportData(SmartArtTargets.Data(ranked));
        }
        else
        {
            layout = SmartArtTargets.Layout(new ValidationContext(context.Presentation, context.OperationIndex), operation.Layout, "/layout");
        }

        var changes = SmartArtChangeReporter.Before(context, frame);
        frame.Diagram.SetLayout(layout, new LayoutChangeOptions(operation.KeepNodeFormatting != false));
        changes.Report(context);
    }
}

internal static class SetSmartArtReversedOperations
{
    public static void Validate(SetSmartArtReversedOperation operation, ValidationContext context)
    {
        _ = SmartArtTargets.TryFrame(context, operation.Target, out _);
    }

    public static void Apply(SetSmartArtReversedOperation operation, ApplyContext context)
    {
        SmartArtFrame frame = context.ResolveReference<SmartArtFrame>(operation.Target);
        var changes = SmartArtChangeReporter.Before(context, frame);
        frame.Diagram.SetReversed(operation.Reversed);
        changes.Report(context);
    }
}
