// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Svg.Requests;

/// <summary>
/// Checks what the refs of the members <c>svg</c> and <c>emf</c> lead to, what a request sets on shapes, and whether the target takes the files (spec 29 section 12.2, FR-SVG-151 to
/// FR-SVG-154).
/// </summary>
internal static class SvgRequestValidator
{
    /// <summary>An item of <c>shapes</c> is not a shape on an exported slide.</summary>
    internal const string ShapeCode = "PSA2901";

    /// <summary>An item of <c>shapeAttributes</c> is not valid.</summary>
    internal const string AttributesCode = "PSA2902";

    /// <summary>Several files are written, and the target is one file.</summary>
    internal const string SingleFileCode = "PSA2903";

    /// <summary>The request has event handlers or scripts.</summary>
    internal const string HandlerCode = "PSA2904";

    private const int MaxNearest = 5;
    private const int MaxShownLength = 64;

    private static readonly HashSet<string> s_code = new(StringComparer.OrdinalIgnoreCase)
    {
        "allowEventAttributes", "callbacks", "eventAttributes", "eventHandler", "eventHandlers", "events", "handler", "handlers", "javascript", "onShape", "onTextSpan", "script", "scripts",
    };

    /// <summary>Finds a member that would bring code into the file. It is refused by its name, before anything reads it (FR-SVG-153).</summary>
    /// <param name="svg">The member <c>svg</c>.</param>
    /// <returns>The error, or <see langword="null"/> when there is none.</returns>
    public static OpError? FindHandler(JsonElement svg)
    {
        return Find(svg, "/svg");
    }

    /// <summary>Finds the shapes of the member <c>shapes</c>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="positions">The exported slides, from 1.</param>
    /// <param name="refs">The refs.</param>
    /// <param name="pointer">The place of the list in the request.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The shapes in the order of the request, each once.</returns>
    public static IReadOnlyList<Shape> FindShapes(Presentation presentation, IReadOnlyList<int> positions, IReadOnlyList<string>? refs, string pointer, ICollection<OpError> errors)
    {
        var shapes = new List<Shape>();
        HashSet<Slide> slides = [.. positions.Select(position => presentation.Slides[position - 1])];
        for (int i = 0; i < (refs?.Count ?? 0); i++)
        {
            if (Find(presentation, slides, refs![i]) is not { } shape)
            {
                errors.Add(NoShape(presentation, positions, refs[i], ShapeCode, pointer + "/" + MessageText.Invariant(i)));
            }
            else if (!shapes.Contains(shape))
            {
                shapes.Add(shape);
            }
        }

        return shapes;
    }

    /// <summary>Checks the member <c>shapeAttributes</c> and makes the callback that sets the attributes (FR-SVG-152).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="positions">The exported slides, from 1.</param>
    /// <param name="items">The items.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The callback, or <see langword="null"/> when nothing is set.</returns>
    public static SvgCallbacks? MakeCallbacks(Presentation presentation, IReadOnlyList<int> positions, IReadOnlyList<SvgShapeAttributesRequest>? items, ICollection<OpError> errors)
    {
        var attributes = new Dictionary<ElementRef, SvgShapeAttributesRequest>();
        var ids = new HashSet<(Slide Slide, string Id)>();
        HashSet<Slide> slides = [.. positions.Select(position => presentation.Slides[position - 1])];
        for (int i = 0; i < (items?.Count ?? 0); i++)
        {
            SvgShapeAttributesRequest item = items![i];
            string pointer = "/svg/shapeAttributes/" + MessageText.Invariant(i);
            if (Find(presentation, slides, item.Ref) is not { } shape)
            {
                errors.Add(NoShape(presentation, positions, item.Ref, AttributesCode, pointer + "/ref"));
                continue;
            }

            if (!attributes.TryAdd(ElementRef.Of(shape), item))
            {
                errors.Add(Error(pointer + "/ref", "The shape has another item in the list.", ["one item for each shape"]));
            }

            if (item.Id is { } id)
            {
                if (!SvgShapeGroup.IsXmlName(id))
                {
                    errors.Add(Error(pointer + "/id", "An ID is a name of XML without a colon.", ["a letter or _ and then letters, digits, _, - or ."]));
                }
                else if (!ids.Add((shape.FindAncestor<Slide>()!, id)))
                {
                    errors.Add(Error(pointer + "/id", "Another shape of the slide has the same ID in the list.", ["an ID that only one shape has"]));
                }
            }

            CheckNames(item, pointer, errors);
        }

        return attributes.Count == 0 ? null : new SvgCallbacks(context => Set(context, attributes));
    }

    /// <summary>Makes the error of several files for a target that is one file (FR-SVG-154).</summary>
    /// <param name="format">The name of the format.</param>
    /// <param name="hasExternalFiles">Whether pictures or fonts are files of their own.</param>
    public static OpError SeveralFiles(string format, bool hasExternalFiles)
    {
        return ExportRequestJson.Error(
            SingleFileCode, "/output/target", "The target is one file, and the export writes several.", ["a target that ends in .zip"],
            hint: hasExternalFiles
                ? "Use a target that ends in .zip, or keep everything in the file with images dataUri and fonts embedWoff2."
                : "Use a target that ends in .zip, or export one slide or one shape as " + format + ".");
    }

    private static void Set(SvgShapeContext context, Dictionary<ElementRef, SvgShapeAttributesRequest> attributes)
    {
        if (!attributes.TryGetValue(context.Ref, out SvgShapeAttributesRequest? item))
        {
            return;
        }

        if (item.Id is { } id)
        {
            context.Id = id;
        }

        foreach (string name in item.Classes ?? [])
        {
            context.AddClass(name);
        }

        // In the order of the names, so that the file does not depend on the order of a request.
        foreach ((string name, string value) in (item.Data ?? new Dictionary<string, string>()).OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            context.SetData(name, value);
        }

        if (item.AriaLabel is { } label)
        {
            context.SetAriaLabel(label);
        }
    }

    private static void CheckNames(SvgShapeAttributesRequest item, string pointer, ICollection<OpError> errors)
    {
        for (int i = 0; i < (item.Classes?.Count ?? 0); i++)
        {
            if (item.Classes![i] is not { } name || !IsAccepted(name, SvgCallbackValues.ValidateClass))
            {
                errors.Add(Error(pointer + "/classes/" + MessageText.Invariant(i), "A class starts with a letter or _ and has letters, digits, _ and -.", ["^[A-Za-z_][A-Za-z0-9_-]*$"]));
            }
        }

        foreach ((string name, string value) in item.Data ?? new Dictionary<string, string>())
        {
            if (!IsAccepted(name, SvgCallbackValues.ValidateDataName) || value is null)
            {
                errors.Add(Error(
                    pointer + "/data", "The name of a data attribute starts with a lowercase letter, has lowercase letters, digits and -, and is not ref. Its value is a text.", ["^[a-z][a-z0-9-]*$"], Shown(name)));
            }
        }
    }

    private static bool IsAccepted(string value, Action<string, string> validate)
    {
        try
        {
            validate(value, nameof(value));
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static Shape? Find(Presentation presentation, HashSet<Slide> slides, string? text)
    {
        return RefAliases.TryNormalize(presentation, text, out ElementRef? reference) && RefResolver.Default.TryResolve(presentation, reference, out object? node, out _)
            && node is Shape shape && shape.FindAncestor<Slide>() is { } slide && slides.Contains(slide) && ElementRef.TryOf(shape, out _)
            ? shape
            : null;
    }

    // The shapes with the nearest identifiers on the same slide, or on the first one that is exported.
    private static OpError NoShape(Presentation presentation, IReadOnlyList<int> positions, string? text, string code, string pointer)
    {
        Slide? slide = null;
        uint wanted = 0;
        bool isHidden = false;
        if (ElementRef.TryParse(text, out ElementRef? reference))
        {
            Slide? named = presentation.Slides.FirstOrDefault(item => reference.Scope.Kind == RefScopeKind.Slide && item.Id == reference.Scope.Id);
            isHidden = named?.Hidden == true && !positions.Contains(named.Index + 1);
            slide = named is not null && positions.Contains(named.Index + 1) ? named : null;
            wanted = reference.Steps.Count > 0 ? reference.Steps[^1].Id : 0;
        }

        slide ??= positions.Count > 0 ? presentation.Slides[positions[0] - 1] : null;
        string[] nearest = slide is null
            ? []
            : [.. slide.Shapes.Descendants()
                .Where(static shape => ElementRef.TryOf(shape, out _))
                .OrderBy(shape => Math.Abs((long)shape.Id - wanted))
                .ThenBy(static shape => shape.Id)
                .Take(MaxNearest)
                .Select(static shape => ElementRef.Of(shape).ToString())];
        return ExportRequestJson.Error(
            code, pointer, "The ref is not the one of a shape on an exported slide.", nearest.Length > 0 ? nearest : ["slide:<id>/shape:<id>"], Shown(text ?? string.Empty),
            isHidden ? "The slide is hidden. Set includeHidden to true, or use a shape of another slide." : "Use one of the refs that are listed, or read the deck again.");
    }

    private static OpError Error(string pointer, string detail, IReadOnlyList<string> expected, string? found = null)
    {
        return ExportRequestJson.Error(AttributesCode, pointer, detail, expected, found);
    }

    private static string Shown(string text)
    {
        return MessageText.Sanitize(text.Length > MaxShownLength ? text[..MaxShownLength] : text);
    }

    private static OpError? Find(JsonElement json, string pointer)
    {
        if (json.ValueKind == JsonValueKind.Array)
        {
            int index = 0;
            foreach (JsonElement item in json.EnumerateArray())
            {
                if (Find(item, pointer + "/" + index.ToString(CultureInfo.InvariantCulture)) is { } inside)
                {
                    return inside;
                }

                index++;
            }
        }

        if (json.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (JsonProperty member in json.EnumerateObject())
        {
            string place = pointer + "/" + member.Name;
            if (s_code.Contains(member.Name) || Enum.GetNames<SvgEvent>().Contains(member.Name, StringComparer.OrdinalIgnoreCase))
            {
                return ExportRequestJson.Error(
                    HandlerCode, place, "Event handlers and scripts are code, which a request cannot bring.", ["no " + member.Name],
                    hint: "Leave the member out. Only a program that calls the library can set event handlers, with callbacks and AllowEventAttributes.");
            }

            // The names of data attributes are free: data-onclick is not an event.
            if (member.Name != "data" && Find(member.Value, place) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
