// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>A background style of the theme.</summary>
public sealed record ThemeStyleJson
{
    /// <summary>Gets the background fill style from 1.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the color the style takes for its placeholder color.</summary>
    public ColorValueJson? Color { get; init; }
}

/// <summary>Sets or removes the background of a slide, layout, master, notes slide, notes master or handout master (spec 10 section 12.4, FR-FMT-414).</summary>
public sealed record SetBackgroundOperation() : DeckOperation("setBackground")
{
    /// <summary>Gets the ref of the page.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the fill, or <c>inherit</c> to remove the own background.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets a background style of the theme, instead of a fill.</summary>
    public ThemeStyleJson? ThemeStyle { get; init; }

    /// <summary>Gets the effects of the background.</summary>
    public EffectsSpecJson? Effects { get; init; }

    /// <summary>Gets whether the background shades to the title.</summary>
    public bool? ShadeToTitle { get; init; }
}

internal static class SetBackgroundOperations
{
    private static readonly ConditionalWeakTable<SetBackgroundOperation, Request> s_parsed = [];

    private sealed record Request(FillRequest? Fill, EffectsRequest? Effects);

    public static void Validate(SetBackgroundOperation operation, ValidationContext context)
    {
        var reader = new SpecReader(context);
        int errors = context.Errors.Count;
        FillRequest? fill = operation.Fill is { } fillSpec ? FillRequest.Parse(reader, fillSpec.Value, "/fill", FillUse.Background) : null;
        EffectsRequest? effects = operation.Effects is { } effectsSpec ? EffectsRequest.Parse(reader, effectsSpec.Value, "/effects") : null;
        if (operation.Fill is not null && operation.ThemeStyle is not null)
        {
            context.Report(PsaCodes.SchemaViolation, "/themeStyle", "fill and themeStyle both set the background.", null, ["fill", "themeStyle"], null, "Give one of fill and themeStyle.");
        }
        else if (operation.Fill is null && operation.ThemeStyle is null && operation.Effects is null && operation.ShadeToTitle is null)
        {
            context.Report(PsaCodes.SchemaViolation, "", "setBackground changes nothing.", null, ["fill", "themeStyle", "effects", "shadeToTitle"], null, "Give a fill such as \"accent1\".");
        }

        SlideBase? page = null;
        if (context.TryResolveTarget(operation.Target, "/target", out object? node))
        {
            page = node as SlideBase;
            if (page is null)
            {
                context.Report(
                    "PSA1011", "/target", PsaCodes.Format("PSA1011", "Use setFill for shapes."), operation.Target,
                    ["slide", "layout", "master", "notes slide", "notes master", "handout master"], node.GetType().Name, "Give a ref such as slide:257 or master:2147483648.");
            }
        }

        if (page is not null && operation.ThemeStyle is { } style)
        {
            int count = page.GetEffectiveTheme().BackgroundFillStyleCount;
            if (style.Index < 1 || style.Index > count)
            {
                string range = "1 to " + count.ToString(CultureInfo.InvariantCulture);
                context.Report(
                    "PSA1012", "/themeStyle/index", PsaCodes.Format("PSA1012", "The theme has " + count.ToString(CultureInfo.InvariantCulture) + " background styles."), operation.Target,
                    [range], style.Index.ToString(CultureInfo.InvariantCulture), "Give an index from " + range + ".");
            }
        }

        if (page is not null && operation.Fill is null && operation.ThemeStyle is null && (operation.Effects is not null || operation.ShadeToTitle is not null)
            && page.BackgroundOrNull?.Properties is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/effects", "The page has no background fill of its own to change.", operation.Target, ["fill"], null, "Give fill in the same operation.");
        }

        if (context.Errors.Count == errors)
        {
            s_parsed.AddOrUpdate(operation, new Request(fill, effects));
        }
    }

    public static void Apply(SetBackgroundOperation operation, ApplyContext context)
    {
        Request request = s_parsed.TryGetValue(operation, out Request? parsed) ? parsed : throw new InvalidOperationException("The background was not parsed.");
        SlideBase page = context.ResolveReference<SlideBase>(operation.Target);
        var reference = ElementRef.Of(page);
        context.ReportChanging(reference);
        SlideBackground background = page.Background;
        if (request.Fill is { Inherit: true })
        {
            background.Clear();
        }
        else if (request.Fill is { } fill)
        {
            Presentation presentation = context.Presentation;
            Size2D size = page is Slide or SlideLayout or SlideMaster ? new Size2D(presentation.SlideSize.Width, presentation.SlideSize.Height) : presentation.NotesSize;
            background.SetFill(fill.Resolve(context, size)!);
        }
        else if (operation.ThemeStyle is { } style)
        {
            background.SetThemeStyle(style.Index, style.Color?.Color);
        }

        if (background.Properties is { } properties)
        {
            background.Properties = properties with
            {
                Effects = request.Effects is { } effects ? effects.Apply(properties.Effects, static () => EffectList.Empty, true) : properties.Effects,
                ShadeToTitle = operation.ShadeToTitle ?? properties.ShadeToTitle,
            };
        }

        context.ReportChanged(reference);
    }
}
