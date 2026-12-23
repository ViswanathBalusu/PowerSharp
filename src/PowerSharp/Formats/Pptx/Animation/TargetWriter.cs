// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Writes targets, conditions and the text iteration (SR-ANI-040 to SR-ANI-050, SR-ANI-090 to SR-ANI-094).</summary>
internal static class TargetWriter
{
    /// <summary>Writes the target of a behavior or a media node.</summary>
    /// <param name="target">The target.</param>
    /// <returns>The <c>p:tgtEl</c>, or <see langword="null"/> when there is none.</returns>
    public static XElement? Write(AnimationTarget? target)
    {
        return target switch
        {
            null => null,
            SlideTarget => TimingXml.Element("tgtEl", TimingXml.Element("sldTgt")),
            InkTarget ink => TimingXml.Element("tgtEl", TimingXml.Element("inkTgt", TimingXml.Attribute(TimingXml.ShapeId, ink.ShapeId))),
            SoundTarget sound => TimingXml.Element("tgtEl", WriteSound(sound)),
            ShapeTarget shape => TimingXml.Element("tgtEl", TimingXml.Element("spTgt", TimingXml.Attribute(TimingXml.ShapeId, shape.ShapeId), WritePart(shape.Sub))),
            _ => throw new ArgumentException("There is no markup for a target of the type " + target.GetType().Name + ".", nameof(target)),
        };
    }

    /// <summary>Writes a condition list.</summary>
    /// <param name="name">The local name of the list.</param>
    /// <param name="conditions">The list, or <see langword="null"/>.</param>
    /// <returns>The element, or <see langword="null"/> when the list is not declared.</returns>
    public static XElement? WriteConditions(string name, ConditionList? conditions)
    {
        if (conditions is not { IsDeclared: true })
        {
            return null;
        }

        XElement list = TimingXml.Element(name);
        foreach (TimeCondition condition in conditions)
        {
            list.Add(WriteCondition("cond", condition));
        }

        return list;
    }

    /// <summary>Writes a condition.</summary>
    /// <param name="name">The local name of the element.</param>
    /// <param name="condition">The condition, or <see langword="null"/>.</param>
    /// <returns>The element, or <see langword="null"/> when there is none.</returns>
    public static XElement? WriteCondition(string name, TimeCondition? condition)
    {
        return condition is null
            ? null
            : TimingXml.Element(name, TimingXml.Attribute("evt", condition.EventToken), TimingXml.Attribute("delay", condition.Delay), WriteReference(condition.Target));
    }

    /// <summary>Writes a text iteration.</summary>
    /// <param name="iteration">The iteration, or <see langword="null"/>.</param>
    /// <returns>The <c>p:iterate</c>, or <see langword="null"/> when there is none.</returns>
    public static XElement? WriteIteration(TextIteration? iteration)
    {
        if (iteration is null)
        {
            return null;
        }

        // The interval is written also where a file left it out: PowerPoint does not open a file with an iteration that has none.
        XElement interval = iteration.IntervalTime is { } time ? TimingXml.Element("tmAbs", TimingXml.Attribute("val", time)) : TimingXml.Element("tmPct", TimingXml.Attribute("val", iteration.IntervalFraction));
        return TimingXml.Element(
            "iterate",
            TimingXml.Attribute("type", TimingXml.IterationUnits[(int)iteration.Unit]),
            iteration.Backwards ? TimingXml.Attribute("backwards", true) : null,
            interval);
    }

    private static XElement? WriteReference(ConditionTarget? target)
    {
        return target switch
        {
            null => null,
            TimeNodeReference node => TimingXml.Element("tn", TimingXml.Attribute("val", node.TimeNodeId)),
            RuntimeNodeReference runtime => TimingXml.Element("rtn", TimingXml.Attribute("val", ConditionTokens.RuntimeNodeToken(runtime.Node))),
            ElementReference { Kind: ElementTargetKind.Slide } => TimingXml.Element("tgtEl", TimingXml.Element("sldTgt")),
            ElementReference { Kind: ElementTargetKind.Ink } ink => TimingXml.Element("tgtEl", TimingXml.Element("inkTgt", TimingXml.Attribute(TimingXml.ShapeId, ink.ShapeId))),
            ElementReference { BookmarkName: { } bookmark } media => TimingXml.Element("tgtEl", new XElement(TimingXml.BookmarkTarget, TimingXml.Attribute(TimingXml.ShapeId, media.ShapeId), TimingXml.Attribute("bmkName", bookmark))),
            ElementReference shape => TimingXml.Element("tgtEl", TimingXml.Element("spTgt", TimingXml.Attribute(TimingXml.ShapeId, shape.ShapeId))),
            _ => throw new ArgumentException("There is no markup for a condition target of the type " + target.GetType().Name + ".", nameof(target)),
        };
    }

    // The relationship is given when the part is written; until then the identity of the audio stands in its place.
    private static XElement WriteSound(SoundTarget sound)
    {
        XElement element = TimingXml.Element("sndTgt", TimingXml.Attribute(TimingXml.Embed, sound.Sound), TimingXml.Attribute("name", sound.Name), TimingXml.Attribute("builtIn", sound.BuiltIn));
        element.AddAnnotation(new TimingValue(sound.Sound));
        return element;
    }

    private static XElement? WritePart(ShapeSubTarget? part)
    {
        return part switch
        {
            null => null,
            BackgroundSubTarget => TimingXml.Element("bg"),
            SubShapeSubTarget shape => TimingXml.Element("subSp", TimingXml.Attribute(TimingXml.ShapeId, shape.SubShapeId)),
            OleChartSubTarget chart => TimingXml.Element("oleChartEl", TimingXml.Attribute("type", TimingXml.OleChartElements[(int)chart.Kind]), TimingXml.Attribute("lvl", chart.Level)),
            ParagraphRangeSubTarget range => TimingXml.Element("txEl", TimingXml.Element("pRg", TimingXml.Attribute("st", range.Start), TimingXml.Attribute("end", range.End))),
            CharacterRangeSubTarget range => TimingXml.Element("txEl", TimingXml.Element("charRg", TimingXml.Attribute("st", range.Start), TimingXml.Attribute("end", range.End))),
            DiagramElementSubTarget diagram => TimingXml.Element("graphicEl", new XElement(
                TimingXml.A + "dgm",
                TimingXml.Attribute("id", diagram.ModelId.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant()),
                TimingXml.Attribute("bldStep", diagram.Step is { } step ? TimingXml.DiagramSteps[(int)step] : null))),
            ChartElementSubTarget chart => TimingXml.Element("graphicEl", new XElement(
                TimingXml.A + "chart",
                TimingXml.Attribute("seriesIdx", chart.SeriesIndex),
                TimingXml.Attribute("categoryIdx", chart.CategoryIndex),
                TimingXml.Attribute("bldStep", chart.Step is { } step ? TimingXml.ChartSteps[(int)step] : null))),
            _ => throw new ArgumentException("There is no markup for a part of the type " + part.GetType().Name + ".", nameof(part)),
        };
    }
}
