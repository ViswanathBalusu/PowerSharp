// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.AgentInterface.Operations.SmartArt;

internal static class AddSmartArtOperations
{
    private const int MaxName = 255;
    private const int MaxAltText = 2_000;

    public static void Validate(AddSmartArtOperation operation, ValidationContext context)
    {
        _ = AddShapeOperations.CheckParent(operation.Target, "/target", context);
        _ = operation.Bounds.TryResolve(context, "/bounds", context.Presentation.SlideSize, out _);
        if (operation.Layout != SmartArtTargets.Auto)
        {
            _ = SmartArtTargets.Layout(context, operation.Layout, "/layout");
        }
        _ = SmartArtTargets.ColorStyle(context, operation.ColorStyle);
        _ = SmartArtTargets.QuickStyle(context, operation.QuickStyle);
        _ = SmartArtTargets.Tree(context, operation.Nodes, operation.Outline, null, out _);

        _ = SmartArtTargets.CheckText(context, operation.Name, "/name", MaxName, PsaCodes.ValueOutOfRange);
        _ = SmartArtTargets.CheckText(context, operation.AltText, "/altText", MaxAltText, PsaCodes.ValueOutOfRange);
    }

    public static void Apply(AddSmartArtOperation operation, ApplyContext context)
    {
        ShapeCollection parent = AddShapeOperations.ParentOf(context.ResolveReference<object>(operation.Target))!;
        SlideSize slide = context.Presentation.SlideSize;
        BoundsJson box = operation.Bounds;
        var bounds = new Rect2D(box.X.Resolve(slide.Width), box.Y.Resolve(slide.Height), box.Width.Resolve(slide.Width), box.Height.Resolve(slide.Height));
        var validation = new ValidationContext(context.Presentation, context.OperationIndex);
        var options = new SmartArtCreateOptions
        {
            Nodes = SmartArtTargets.Tree(validation, operation.Nodes, operation.Outline, null, out _) is { } nodes ? SmartArtTargets.SpecsOf(nodes) : null,
            Reversed = operation.Reversed == true,
            ColorStyle = operation.ColorStyle is { } colors ? System.Enum.Parse<SmartArtColorStyle>(colors) : SmartArtColorStyle.ColoredFillAccent1,
            QuickStyle = operation.QuickStyle is { } quick ? System.Enum.Parse<SmartArtQuickStyle>(quick) : SmartArtQuickStyle.SimpleFill,
        };

        // Validation resolved the same text, so nothing is reported here.
        SmartArtLayout layout;
        if (operation.Layout == SmartArtTargets.Auto)
        {
            IReadOnlyList<LayoutRecommendation> ranked = SmartArtLibrary.BuiltIn.RecommendLayouts(options.Nodes ?? []);
            layout = ranked[0].Layout;
            context.ReportData(SmartArtTargets.Data(ranked));
        }
        else
        {
            layout = SmartArtTargets.Layout(validation, operation.Layout, "/layout");
        }

        SmartArtFrame frame = parent.AddSmartArt(bounds, layout, options);
        if (operation.Name is { } name)
        {
            frame.Name = name;
        }

        if (operation.AltText is { } altText)
        {
            frame.AltText = altText;
        }

        context.ReportCreated(ElementRef.Of(frame));
        List<(ElementRef Reference, bool Hidden)> created = SmartArtChangeReporter.Nodes(frame);
        foreach ((ElementRef reference, _) in created)
        {
            context.ReportCreated(reference);
        }

        SmartArtChangeReporter.WarnHidden(context, frame, [.. created.Where(static node => node.Hidden).Select(static node => node.Reference)]);
    }
}
