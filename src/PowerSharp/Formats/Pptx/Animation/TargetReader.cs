// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads <c>p:tgtEl</c> (SR-ANI-090 to SR-ANI-093).</summary>
internal static class TargetReader
{
    /// <summary>Reads the target of a behavior or a media node.</summary>
    /// <param name="target">The <c>p:tgtEl</c>, or <see langword="null"/> when there is none.</param>
    /// <param name="context">The read.</param>
    /// <returns>The target, or <see langword="null"/> when there is none or it is not known.</returns>
    public static AnimationTarget? Read(XElement? target, TimingReadContext context)
    {
        if (target?.Elements().FirstOrDefault() is not { } choice)
        {
            return null;
        }

        if (choice.Name == TimingXml.P + "sldTgt")
        {
            return new SlideTarget();
        }

        if (choice.Name == TimingXml.SoundTarget)
        {
            return choice.Annotation<TimingValue>()?.Value is BlobId sound ? new SoundTarget(sound, TimingReadContext.Text(choice, "name"), context.Boolean(choice, "builtIn")) : null;
        }

        if (choice.Name == TimingXml.InkTarget)
        {
            return context.Unsigned(choice, TimingXml.ShapeId) is { } ink ? new InkTarget(ink) : null;
        }

        if (choice.Name != TimingXml.ShapeTarget || context.Unsigned(choice, TimingXml.ShapeId) is not { } id)
        {
            return null;
        }

        if (choice.Elements().FirstOrDefault() is not { } part)
        {
            return new ShapeTarget(id);
        }

        return ReadPart(part, context) is { } sub ? new ShapeTarget(id, sub) : null;
    }

    private static ShapeSubTarget? ReadPart(XElement part, TimingReadContext context)
    {
        if (part.Name.Namespace != TimingXml.P)
        {
            return null;
        }

        return part.Name.LocalName switch
        {
            "bg" => new BackgroundSubTarget(),
            "subSp" => context.Unsigned(part, TimingXml.ShapeId) is { } id ? new SubShapeSubTarget(id) : null,
            "oleChartEl" => context.Enum<OleChartElementKind>(part, "type", TimingXml.OleChartElements) is { } kind ? new OleChartSubTarget(kind, context.Unsigned(part, "lvl")) : null,
            "txEl" => ReadText(part.Elements().FirstOrDefault(), context),
            "graphicEl" => ReadGraphic(part.Elements().FirstOrDefault(), context),
            _ => null,
        };
    }

    private static ShapeSubTarget? ReadText(XElement? range, TimingReadContext context)
    {
        if (range is null || (range.Name != TimingXml.P + "pRg" && range.Name != TimingXml.P + "charRg") || context.Unsigned(range, "st") is not { } start || context.Unsigned(range, "end") is not { } end)
        {
            return null;
        }

        if (end < start)
        {
            context.Invalid(range, "end");
            return null;
        }

        return range.Name.LocalName == "pRg" ? new ParagraphRangeSubTarget(start, end) : new CharacterRangeSubTarget(start, end);
    }

    private static ShapeSubTarget? ReadGraphic(XElement? element, TimingReadContext context)
    {
        if (element is null)
        {
            return null;
        }

        if (element.Name == TimingXml.A + "dgm")
        {
            Guid id = Guid.Empty;
            if (context.Token(element, "id") is { } text && !Guid.TryParse(text, out id))
            {
                context.Invalid(element, "id");
                return null;
            }

            return new DiagramElementSubTarget(id, context.Enum<DiagramBuildStep>(element, "bldStep", TimingXml.DiagramSteps));
        }

        // Every negative index means that the index does not apply; the element keeps the one that the file has.
        return element.Name == TimingXml.A + "chart"
            ? new ChartElementSubTarget(Index("seriesIdx"), Index("categoryIdx"), context.Enum<ChartBuildStep>(element, "bldStep", TimingXml.ChartSteps))
            : null;

        int? Index(string name)
        {
            return context.Integer(element, name) is { } index and >= 0 ? index : null;
        }
    }
}
