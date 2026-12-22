// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads conditions and the text iteration (SR-ANI-040 to SR-ANI-050).</summary>
internal static class ConditionReader
{
    /// <summary>Reads a condition list into the list of a node.</summary>
    /// <param name="list">The element, or <see langword="null"/> when there is none.</param>
    /// <param name="target">The list of the node.</param>
    /// <param name="context">The read.</param>
    public static void ReadList(XElement? list, ConditionList target, TimingReadContext context)
    {
        if (list is null)
        {
            return;
        }

        target.DeclareEmpty();
        foreach (XElement condition in list.Elements(TimingXml.P + "cond"))
        {
            TimingXml.MarkItem(condition);
            target.Add(Read(condition, context));
        }
    }

    /// <summary>Reads a <c>p:cond</c> or a <c>p:endSync</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="context">The read.</param>
    /// <returns>The condition. A target that is not known stays in the element.</returns>
    public static TimeCondition Read(XElement element, TimingReadContext context)
    {
        return TimeCondition.FromFile(context.Token(element, "evt"), context.Time(element, "delay"), ReadTarget(element, context));
    }

    /// <summary>Reads a <c>p:iterate</c>.</summary>
    /// <param name="element">The element, or <see langword="null"/> when there is none.</param>
    /// <param name="context">The read.</param>
    /// <returns>The iteration.</returns>
    public static TextIteration? ReadIteration(XElement? element, TimingReadContext context)
    {
        if (element is null)
        {
            return null;
        }

        IterationUnit unit = context.Enum<IterationUnit>(element, "type", TimingXml.IterationUnits) ?? IterationUnit.Element;
        bool backwards = context.Boolean(element, "backwards") ?? false;
        if (element.Element(TimingXml.P + "tmAbs") is { } absolute && context.Time(absolute, "val") is { } time)
        {
            return new TextIteration(unit, backwards, time);
        }

        if (element.Element(TimingXml.P + "tmPct") is { } relative && context.Percentage(relative, "val") is { } fraction)
        {
            if (fraction.Units >= 0)
            {
                return new TextIteration(unit, backwards, fraction);
            }

            context.Invalid(relative, "val");
        }

        return TextIteration.WithDefaultInterval(unit, backwards);
    }

    private static ConditionTarget? ReadTarget(XElement element, TimingReadContext context)
    {
        if (element.Element(TimingXml.P + "tn") is { } node)
        {
            return context.Unsigned(node, "val") is { } id ? new TimeNodeReference(id) : null;
        }

        if (element.Element(TimingXml.P + "rtn") is { } runtime)
        {
            if (context.Token(runtime, "val") is { } token)
            {
                if (ConditionTokens.TryParseRuntimeNode(token, out RuntimeNode value))
                {
                    return new RuntimeNodeReference(value);
                }

                context.Invalid(runtime, "val");
            }

            return null;
        }

        if (element.Element(TimingXml.Target) is not { } target)
        {
            return null;
        }

        if (target.Element(TimingXml.P + "sldTgt") is not null)
        {
            return ElementReference.ForSlide();
        }

        if (target.Element(TimingXml.ShapeTarget) is { } shape)
        {
            return context.Unsigned(shape, TimingXml.ShapeId) is { } id ? ElementReference.ForShape(id) : null;
        }

        if (target.Element(TimingXml.InkTarget) is { } ink)
        {
            return context.Unsigned(ink, TimingXml.ShapeId) is { } id ? ElementReference.ForInk(id) : null;
        }

        return target.Element(TimingXml.BookmarkTarget) is { } bookmark
            && context.Unsigned(bookmark, TimingXml.ShapeId) is { } media
            && TimingReadContext.Text(bookmark, "bmkName") is { Length: > 0 } name
                ? ElementReference.ForShape(media, name)
                : null;
    }
}
