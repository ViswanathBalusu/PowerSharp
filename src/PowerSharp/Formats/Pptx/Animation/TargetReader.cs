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
    public static AnimationTarget? Read(TimingElement? target, TimingReadContext context)
    {
        if (target?.FirstChild is not { } choice)
        {
            return null;
        }

        if (choice.Name == TimingNames.SldTgt)
        {
            return new SlideTarget();
        }

        if (choice.Name == TimingXml.SoundTarget)
        {
            return choice.GetNote() is BlobId sound ? new SoundTarget(sound, TimingReadContext.Text(choice, TimingAttributes.Name), context.Boolean(choice, TimingAttributes.BuiltIn)) : null;
        }

        if (choice.Name == TimingXml.InkTarget)
        {
            return context.Unsigned(choice, TimingXml.ShapeId) is { } ink ? new InkTarget(ink) : null;
        }

        if (choice.Name != TimingXml.ShapeTarget || context.Unsigned(choice, TimingXml.ShapeId) is not { } id)
        {
            return null;
        }

        if (choice.FirstChild is not { } part)
        {
            return choice.Document?.Values.Shape(id) ?? new ShapeTarget(id);
        }

        return ReadPart(part, context) is { } sub ? new ShapeTarget(id, sub) : null;
    }

    private static ShapeSubTarget? ReadPart(TimingElement part, TimingReadContext context)
    {
        if (part.Name.Namespace != TimingXml.P)
        {
            return null;
        }

        return part.Name.LocalName switch
        {
            "bg" => new BackgroundSubTarget(),
            "subSp" => context.Unsigned(part, TimingXml.ShapeId) is { } id ? new SubShapeSubTarget(id) : null,
            "oleChartEl" => context.Enum<OleChartElementKind>(part, TimingAttributes.Type, TimingXml.OleChartElements) is { } kind ? new OleChartSubTarget(kind, context.Unsigned(part, TimingAttributes.Lvl)) : null,
            "txEl" => ReadText(part.FirstChild, context),
            "graphicEl" => ReadGraphic(part.FirstChild, context),
            _ => null,
        };
    }

    private static ShapeSubTarget? ReadText(TimingElement? element, TimingReadContext context)
    {
        if (element is not { } range || (range.Name != TimingNames.PRg && range.Name != TimingNames.CharRg) || context.Unsigned(range, TimingAttributes.St) is not { } start || context.Unsigned(range, TimingAttributes.End) is not { } end)
        {
            return null;
        }

        if (end < start)
        {
            context.Invalid(range, TimingAttributes.End);
            return null;
        }

        return range.Name.LocalName == "pRg" ? new ParagraphRangeSubTarget(start, end) : new CharacterRangeSubTarget(start, end);
    }

    private static ShapeSubTarget? ReadGraphic(TimingElement? choice, TimingReadContext context)
    {
        if (choice is not { } element)
        {
            return null;
        }

        if (element.Name == TimingXml.A + "dgm")
        {
            Guid id = Guid.Empty;
            if (context.Token(element, TimingAttributes.Id) is { } text && !Guid.TryParse(text, out id))
            {
                context.Invalid(element, TimingAttributes.Id);
                return null;
            }

            return new DiagramElementSubTarget(id, context.Enum<DiagramBuildStep>(element, TimingAttributes.BldStep, TimingXml.DiagramSteps));
        }

        // Every negative index means that the index does not apply; the element keeps the one that the file has.
        return element.Name == TimingXml.A + "chart"
            ? new ChartElementSubTarget(Index(TimingAttributes.SeriesIdx), Index(TimingAttributes.CategoryIdx), context.Enum<ChartBuildStep>(element, TimingAttributes.BldStep, TimingXml.ChartSteps))
            : null;

        int? Index(XName name)
        {
            return context.Integer(element, name) is { } index and >= 0 ? index : null;
        }
    }
}
