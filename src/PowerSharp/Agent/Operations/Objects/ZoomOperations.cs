// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary>The kind of a new zoom.</summary>
[JsonConverter(typeof(ZoomKindConverter))]
public enum ZoomKind
{
    /// <summary>A zoom to a slide.</summary>
    Slide,

    /// <summary>A zoom to a section.</summary>
    Section,

    /// <summary>A grid of zooms to sections.</summary>
    Summary,
}

internal sealed class ZoomKindConverter() : JsonStringEnumConverter<ZoomKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ZoomImageKindJsonConverter() : JsonStringEnumConverter<ZoomImageKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class SummaryLayoutJsonConverter() : JsonStringEnumConverter<SummaryZoomLayout>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary><c>addZoom</c>: adds a slide, section or summary zoom (spec 15 section 12.3).</summary>
public sealed record AddZoomOperation() : DeckOperation("addZoom")
{
    /// <summary>Gets the slide or group the zoom goes on.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the kind.</summary>
    public required ZoomKind Kind { get; init; }

    /// <summary>Gets the slide ref or section ref, or for a summary zoom the array of section refs.</summary>
    public required JsonElement Target { get; init; }

    /// <summary>Gets the frame.</summary>
    public required BoundsJson Bounds { get; init; }

    /// <summary>Gets what the zoom shows.</summary>
    [JsonConverter(typeof(ZoomImageKindJsonConverter))]
    public ZoomImageKind? ImageKind { get; init; }

    /// <summary>Gets the chosen picture; it makes the image kind <c>cover</c>.</summary>
    public MediaSourceSpecJson? Image { get; init; }

    /// <summary>Gets whether the show returns after the target.</summary>
    public bool? ReturnToParent { get; init; }

    /// <summary>Gets whether the zoom shows the background of the target.</summary>
    public bool? ShowBackground { get; init; }

    /// <summary>Gets the duration of the transition in milliseconds.</summary>
    public int? TransitionDuration { get; init; }

    /// <summary>Gets the layout of a summary zoom.</summary>
    [JsonConverter(typeof(SummaryLayoutJsonConverter))]
    public SummaryZoomLayout? Layout { get; init; }
}

/// <summary><c>setZoomOptions</c>: changes a zoom, or one item of a summary zoom; without an item, every item (spec 15 section 12.3).</summary>
public sealed record SetZoomOptionsOperation() : DeckOperation("setZoomOptions")
{
    /// <summary>Gets the zoom.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the position of the item of a summary zoom, from 0.</summary>
    public int? Item { get; init; }

    /// <summary>Gets what the zoom shows.</summary>
    [JsonConverter(typeof(ZoomImageKindJsonConverter))]
    public ZoomImageKind? ImageKind { get; init; }

    /// <summary>Gets the chosen picture; it makes the image kind <c>cover</c>.</summary>
    public MediaSourceSpecJson? Image { get; init; }

    /// <summary>Gets whether the show returns after the target.</summary>
    public bool? ReturnToParent { get; init; }

    /// <summary>Gets whether the zoom shows the background of the target.</summary>
    public bool? ShowBackground { get; init; }

    /// <summary>Gets the duration of the transition in milliseconds.</summary>
    public int? TransitionDuration { get; init; }

    /// <summary>Gets whether the picture of the target is made again, which needs rendering services.</summary>
    public bool? RefreshImage { get; init; }
}

/// <summary><c>setZoomTarget</c>: points a zoom, or an item of a summary zoom, at another slide or section (spec 15 section 12.3).</summary>
public sealed record SetZoomTargetOperation() : DeckOperation("setZoomTarget")
{
    /// <summary>Gets the zoom.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the position of the item of a summary zoom, from 0.</summary>
    public int? Item { get; init; }

    /// <summary>Gets the new slide of a slide zoom.</summary>
    public string? Slide { get; init; }

    /// <summary>Gets the new section of a section zoom or of an item.</summary>
    public string? Section { get; init; }
}

/// <summary><c>setSummaryZoomSections</c>: sets the sections of a summary zoom and their order (spec 15 section 12.3). Items of sections that stay keep their settings.</summary>
public sealed record SetSummaryZoomSectionsOperation() : DeckOperation("setSummaryZoomSections")
{
    /// <summary>Gets the summary zoom.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the section refs in order.</summary>
    public required IReadOnlyList<string> Sections { get; init; }
}

internal static class ZoomTargets
{
    private static Section? FindSection(Presentation presentation, string reference)
    {
        const string Prefix = "section:";
        return reference.StartsWith(Prefix, StringComparison.Ordinal)
            && int.TryParse(reference.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            ? presentation.Sections.FirstOrDefault(section => section.RefNumber == number)
            : null;
    }

    internal static Section Section(ApplyContext context, string reference)
    {
        return context.ResolveReference<Section>(reference);
    }

    /// <summary>Finds the section of a ref, which can start with a batch alias, and reports when there is none.</summary>
    internal static Section? CheckSection(string reference, string pointer, ValidationContext context)
    {
        if (context.Aliases.Expand(reference, context.OperationIndex, context.JsonPointerFor(pointer), out string expanded) is { } error)
        {
            context.Add(error);
            return null;
        }

        Section? found = FindSection(context.Presentation, expanded);
        if (found is null)
        {
            NotFound(context, pointer, reference, context.Presentation.Sections.Select(section => "section:" + ObjectOperationSupport.Number(section.RefNumber)));
        }

        return found;
    }

    internal static void CheckSlide(string reference, string pointer, ValidationContext context)
    {
        if (!ObjectOperationSupport.TryFind(context, reference, out Slide? _))
        {
            NotFound(context, pointer, reference, context.Presentation.Slides.Select(slide => ElementRef.Of(slide).ToString()));
        }
    }

    internal static void CheckSections(IReadOnlyList<string> sections, string pointer, ValidationContext context)
    {
        if (sections.Count == 0)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.SummaryNeedsSection, pointer, "Give sections of the deck; add sections first if it has none.");
            return;
        }

        if (sections.Count > global::PowerSharp.Media.MediaLimits.MaxSummaryZoomItems)
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "A summary zoom has at most 1000 items.", null, null, ObjectOperationSupport.Number(sections.Count), "Name fewer sections.");
            return;
        }

        var seen = new HashSet<object>();
        for (int i = 0; i < sections.Count; i++)
        {
            string at = pointer + "/" + ObjectOperationSupport.Number(i);
            if (!seen.Add((object?)CheckSection(sections[i], at, context) ?? sections[i]))
            {
                context.Report(PsaCodes.ValueOutOfRange, at, "A section has one item.", null, null, sections[i], "Name each section once.");
            }
        }
    }

    internal static void CheckDuration(int? milliseconds, ValidationContext context)
    {
        if (milliseconds is < 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/transitionDuration", "A duration is not negative.", null, ["0 or more milliseconds"], ObjectOperationSupport.Number(milliseconds.Value), null);
        }
    }

    // The summary item of a position, reported as PSA1514 when the zoom has no such item.
    internal static void CheckItem(Shape? zoom, int? item, ValidationContext context)
    {
        if (item is { } index && zoom is not null && (zoom is not SummaryZoomFrame summary || index < 0 || index >= summary.Items.Count))
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/item", "Only a summary zoom has items; give one of its positions.", null, null, ObjectOperationSupport.Number(index));
        }
    }

    internal static Shape? Zoom(string target, ValidationContext context)
    {
        Shape? shape = ObjectOperationSupport.Target<Shape>(target, context, "a zoom");
        if (shape is null or ZoomFrame or SummaryZoomFrame)
        {
            return shape;
        }

        ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/target", "Give the ref of a zoom.", target, ["a zoom"], shape.GetType().Name);
        return null;
    }

    private static void NotFound(ValidationContext context, string pointer, string found, IEnumerable<string> nearby)
    {
        ObjectOperationSupport.Report(context, ObjectOperationSupport.ZoomTargetNotFound, pointer, "Give one of the slides or sections of the deck.", null, [.. nearby.Take(8)], found);
    }
}

internal static class AddZoomOperations
{
    internal static void Validate(AddZoomOperation operation, ValidationContext context)
    {
        _ = AddShapeOperations.CheckParent(operation.Parent, "/parent", context);
        _ = ObjectOperationSupport.ResolveBounds(operation.Bounds, context, out _);
        ZoomTargets.CheckDuration(operation.TransitionDuration, context);
        ObjectOperationSupport.CheckImage(operation.Image, "/image", context);
        if (operation.ImageKind == ZoomImageKind.Cover && operation.Image is null)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/image", "A cover needs its picture.", null, ["image"], null, "Give image, or imageKind preview.");
        }

        if (operation.Layout is not null && operation.Kind != ZoomKind.Summary)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/layout", "Leave layout out.", null, ["a summary zoom"], operation.Kind.ToString());
        }

        if (operation.Kind == ZoomKind.Summary)
        {
            if (Sections(operation.Target) is { } sections)
            {
                ZoomTargets.CheckSections(sections, "/target", context);
            }
            else
            {
                ObjectOperationSupport.Report(context, ObjectOperationSupport.SummaryNeedsSection, "/target", "Give an array of section refs.", null, null, operation.Target.ValueKind.ToString());
            }
        }
        else if (operation.Target.ValueKind != JsonValueKind.String)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.ZoomTargetNotFound, "/target", "Give a ref.", null, null, operation.Target.ValueKind.ToString());
        }
        else if (operation.Kind == ZoomKind.Slide)
        {
            ZoomTargets.CheckSlide(operation.Target.GetString()!, "/target", context);
        }
        else
        {
            _ = ZoomTargets.CheckSection(operation.Target.GetString()!, "/target", context);
        }
    }

    internal static void Apply(AddZoomOperation operation, ApplyContext context)
    {
        object parent = context.ResolveReference<object>(operation.Parent);
        ShapeCollection shapes = AddShapeOperations.ParentOf(parent)!;
        Rect2D bounds = ObjectOperationSupport.Bounds(context, operation.Bounds);
        PictureFill? image = ObjectOperationSupport.Picture(context, operation.Image);
        Shape zoom;
        if (operation.Kind == ZoomKind.Summary)
        {
            SummaryZoomFrame summary = shapes.AddSummaryZoom([.. Sections(operation.Target)!.Select(reference => ZoomTargets.Section(context, reference))], bounds);
            summary.Layout = operation.Layout ?? SummaryZoomLayout.Grid;
            foreach (SummaryZoomItem item in summary.Items)
            {
                item.ImageKind = operation.ImageKind ?? (image is null ? item.ImageKind : ZoomImageKind.Cover);
                item.Image = image ?? item.Image;
                item.ReturnToParent = operation.ReturnToParent ?? item.ReturnToParent;
                item.ShowBackground = operation.ShowBackground ?? item.ShowBackground;
                item.TransitionDuration = operation.TransitionDuration is { } time ? TimeSpan.FromMilliseconds(time) : item.TransitionDuration;
            }

            zoom = summary;
        }
        else
        {
            string target = operation.Target.GetString()!;
            ZoomFrame frame = operation.Kind == ZoomKind.Slide
                ? shapes.AddSlideZoom(context.ResolveReference<Slide>(target), bounds)
                : shapes.AddSectionZoom(ZoomTargets.Section(context, target), bounds);
            frame.ImageKind = operation.ImageKind ?? (image is null ? frame.ImageKind : ZoomImageKind.Cover);
            frame.Image = image ?? frame.Image;
            frame.ReturnToParent = operation.ReturnToParent ?? frame.ReturnToParent;
            frame.ShowBackground = operation.ShowBackground ?? frame.ShowBackground;
            frame.TransitionDuration = operation.TransitionDuration is { } time ? TimeSpan.FromMilliseconds(time) : frame.TransitionDuration;
            zoom = frame;
        }

        context.ReportCreated(ElementRef.Of(zoom));
    }

    private static List<string>? Sections(JsonElement target)
    {
        return target.ValueKind == JsonValueKind.Array && target.EnumerateArray().All(element => element.ValueKind == JsonValueKind.String)
            ? [.. target.EnumerateArray().Select(element => element.GetString()!)]
            : null;
    }
}

internal static class SetZoomOptionsOperations
{
    internal static void Validate(SetZoomOptionsOperation operation, ValidationContext context)
    {
        Shape? zoom = ZoomTargets.Zoom(operation.Target, context);
        ZoomTargets.CheckItem(zoom, operation.Item, context);
        ZoomTargets.CheckDuration(operation.TransitionDuration, context);
        ObjectOperationSupport.CheckImage(operation.Image, "/image", context);
    }

    internal static void Apply(SetZoomOptionsOperation operation, ApplyContext context)
    {
        Shape zoom = context.ResolveTarget<Shape>(operation.Target);
        PictureFill? image = ObjectOperationSupport.Picture(context, operation.Image);
        ZoomImageKind? kind = operation.ImageKind ?? (image is null ? null : ZoomImageKind.Cover);
        TimeSpan? duration = operation.TransitionDuration is { } time ? TimeSpan.FromMilliseconds(time) : null;
        if (zoom is ZoomFrame frame)
        {
            frame.ImageKind = kind ?? frame.ImageKind;
            frame.Image = image ?? frame.Image;
            frame.ReturnToParent = operation.ReturnToParent ?? frame.ReturnToParent;
            frame.ShowBackground = operation.ShowBackground ?? frame.ShowBackground;
            frame.TransitionDuration = duration ?? frame.TransitionDuration;
        }
        else
        {
            var summary = (SummaryZoomFrame)zoom;
            foreach (SummaryZoomItem item in operation.Item is { } index ? [summary.Items[index]] : summary.Items)
            {
                item.ImageKind = kind ?? item.ImageKind;
                item.Image = image ?? item.Image;
                item.ReturnToParent = operation.ReturnToParent ?? item.ReturnToParent;
                item.ShowBackground = operation.ShowBackground ?? item.ShowBackground;
                item.TransitionDuration = duration ?? item.TransitionDuration;
            }
        }

        if (operation.RefreshImage == true)
        {
            OleSources.WarnNoPreview(context);
        }

        context.ReportChanged(ElementRef.Of(zoom));
    }
}

internal static class SetZoomTargetOperations
{
    internal static void Validate(SetZoomTargetOperation operation, ValidationContext context)
    {
        Shape? zoom = ZoomTargets.Zoom(operation.Target, context);
        ZoomTargets.CheckItem(zoom, operation.Item, context);
        bool takesSlide = zoom is SlideZoomFrame;
        if (zoom is SummaryZoomFrame && operation.Item is null)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/item", "A summary zoom has a target per item.", operation.Target, ["item"]);
        }

        string? given = takesSlide ? operation.Slide : operation.Section;
        string member = takesSlide ? "slide" : "section";
        if (zoom is not null && (given is null || (takesSlide ? operation.Section : operation.Slide) is not null))
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/" + member, "Give " + member + " only.", operation.Target, [member], given);
        }
        else if (zoom is not null)
        {
            if (takesSlide)
            {
                ZoomTargets.CheckSlide(given!, "/slide", context);
            }
            else
            {
                if (ZoomTargets.CheckSection(given!, "/section", context) is { } section && zoom is SummaryZoomFrame summary && operation.Item is { } index && index >= 0 && index < summary.Items.Count
                    && summary.Find(section) is { } other && other != summary.Items[index])
                {
                    context.Report(PsaCodes.ValueOutOfRange, "/section", "A section has one item.", null, null, given, "Choose a section that has no item.");
                }
            }
        }
    }

    internal static void Apply(SetZoomTargetOperation operation, ApplyContext context)
    {
        Shape zoom = context.ResolveTarget<Shape>(operation.Target);
        switch (zoom)
        {
            case SlideZoomFrame slide:
                slide.Target = context.ResolveReference<Slide>(operation.Slide!);
                break;
            case SectionZoomFrame section:
                section.Target = ZoomTargets.Section(context, operation.Section!);
                break;
            default:
                ((SummaryZoomFrame)zoom).Items[operation.Item!.Value].Target = ZoomTargets.Section(context, operation.Section!);
                break;
        }

        context.ReportChanged(ElementRef.Of(zoom));
    }
}

internal static class SetSummaryZoomSectionsOperations
{
    internal static void Validate(SetSummaryZoomSectionsOperation operation, ValidationContext context)
    {
        _ = ObjectOperationSupport.Target<SummaryZoomFrame>(operation.Target, context, "a summary zoom");
        ZoomTargets.CheckSections(operation.Sections, "/sections", context);
    }

    internal static void Apply(SetSummaryZoomSectionsOperation operation, ApplyContext context)
    {
        SummaryZoomFrame zoom = context.ResolveTarget<SummaryZoomFrame>(operation.Target);
        Section[] sections = [.. operation.Sections.Select(reference => ZoomTargets.Section(context, reference))];

        // Add first, so that the zoom never runs out of items.
        foreach (Section section in sections.Where(section => zoom.Find(section) is null))
        {
            _ = zoom.Attach(section);
        }

        foreach (SummaryZoomItem item in zoom.Items.Where(item => Array.IndexOf(sections, item.Target) < 0).ToArray())
        {
            zoom.RemoveItem(item);
        }

        for (int i = 0; i < sections.Length; i++)
        {
            zoom.MoveItem(zoom.Find(sections[i])!, i);
        }

        context.ReportChanged(ElementRef.Of(zoom));
    }
}
