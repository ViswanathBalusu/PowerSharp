// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Package;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Operations.Themes;

/// <summary>Replaces literal colors near theme colors by theme references (FR-THM-203).</summary>
public sealed record ConvertColorsToThemeOperation() : DeckOperation("convertColorsToTheme")
{
    /// <summary>Gets the scope: <c>"deck"</c> (every slide, layout and master) or refs of pages and shapes.</summary>
    public required PreservedContentScopeJson Scope { get; init; }

    /// <summary>Gets how far, by CIEDE2000 from 0 to 10, a literal may be from a theme color; 2 by default.</summary>
    public double? MaxDeltaE { get; init; }
}

/// <summary>Validation and application of convertColorsToTheme.</summary>
internal static class ConvertColorsOps
{
    internal const double DefaultMaxDeltaE = 2;
    private const int MaxRefs = 1000;

    public static void Validate(ConvertColorsToThemeOperation operation, ValidationContext context)
    {
        if (operation.MaxDeltaE is { } delta && delta is not (>= 0 and <= 10))
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/maxDeltaE", "maxDeltaE is from 0 to 10.", null, ["0 to 10"], delta.ToString(CultureInfo.InvariantCulture), "Give a value from 0 to 10.");
        }

        if (operation.Scope.Refs is not { } refs)
        {
            return;
        }

        _ = context.CheckRange<int>(refs.Count, 1, MaxRefs, "/scope");
        for (int i = 0; i < refs.Count; i++)
        {
            string pointer = "/scope/" + i.ToString(CultureInfo.InvariantCulture);
            if (context.TryResolveTarget(refs[i], pointer, out ModelNode? node) && node is not (SlideBase or Shape))
            {
                context.Report(
                    PsaCodes.WrongTargetKind, pointer, "Colors are converted on pages and shapes.", refs[i], ["a page", "a shape"], node.GetType().Name, "Give a slide or shape ref, or the scope deck.");
            }
        }
    }

    public static void Apply(ConvertColorsToThemeOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        double maxDeltaE = operation.MaxDeltaE ?? DefaultMaxDeltaE;
        IEnumerable<object> scope = operation.Scope.Refs is { } refs
            ? [.. refs.Select(context.ResolveTarget<ModelNode>)]
            : [.. presentation.Masters, .. presentation.Masters.SelectMany(static master => master.Layouts), .. presentation.Slides];
        foreach (object target in scope)
        {
            SlideBase page = target as SlideBase ?? TextImport.PageOf((ModelNode)target)!;
            var converter = new ThemeColorConverter(page.GetEffectiveTheme(), maxDeltaE);
            var shapes = new List<Shape>(target is Shape single ? [single] : page.Shapes.Shapes);
            foreach (Shape shape in shapes)
            {
                converter.Convert(shape, item => context.ReportChanging(ElementRef.Of(item)), item => context.ReportChanged(ElementRef.Of(item)));
            }

            if (target is SlideBase && page.Background.Properties is { } background && converter.Convert(background.Fill) is { } fill)
            {
                var reference = ElementRef.Of(page);
                context.ReportChanging(reference);
                page.Background.Properties = background with { Fill = fill };
                context.ReportChanged(reference);
            }
        }
    }
}
