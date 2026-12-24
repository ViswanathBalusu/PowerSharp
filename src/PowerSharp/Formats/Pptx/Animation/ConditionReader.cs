// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads conditions and the text iteration (SR-ANI-040 to SR-ANI-050).</summary>
internal static class ConditionReader
{
    /// <summary>Reads a condition list into the list of a node.</summary>
    /// <param name="source">The element, or <see langword="null"/> when there is none.</param>
    /// <param name="target">The list of the node.</param>
    /// <param name="context">The read.</param>
    public static void ReadList(TimingElement? source, ConditionList target, TimingReadContext context)
    {
        if (source is not { } list)
        {
            return;
        }

        target.DeclareEmpty();
        foreach (TimingElement condition in list.Elements(TimingNames.Cond))
        {
            condition.MarkItem();
            target.Add(Read(condition, context));
        }
    }

    /// <summary>Reads the condition of a list that has one, as nearly all lists do.</summary>
    /// <param name="list">The element of the list.</param>
    /// <param name="context">The read.</param>
    /// <returns>The condition, or <see langword="null"/> when there are none or several.</returns>
    public static TimeCondition? ReadOnly(TimingElement list, TimingReadContext context)
    {
        if (list.FirstChild is not { } condition || condition.Name != TimingNames.Cond || condition.Next is not null)
        {
            return null;
        }

        condition.MarkItem();
        return Read(condition, context);
    }

    /// <summary>Reads a <c>p:cond</c> or a <c>p:endSync</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="context">The read.</param>
    /// <returns>The condition. A target that is not known stays in the element.</returns>
    public static TimeCondition Read(TimingElement element, TimingReadContext context)
    {
        string? trigger = context.Token(element, TimingAttributes.Evt);
        TimeValue? delay = context.Time(element, TimingAttributes.Delay);
        return ReadTarget(element, context) is { } target ? TimeCondition.FromFile(trigger, delay, target)
            : element.Document is { } document ? document.Values.Condition(trigger, delay)
            : TimeCondition.FromFile(trigger, delay, null);
    }

    /// <summary>Reads a <c>p:iterate</c>.</summary>
    /// <param name="source">The element, or <see langword="null"/> when there is none.</param>
    /// <param name="context">The read.</param>
    /// <returns>The iteration.</returns>
    public static TextIteration? ReadIteration(TimingElement? source, TimingReadContext context)
    {
        if (source is not { } element)
        {
            return null;
        }

        IterationUnit unit = context.Enum<IterationUnit>(element, TimingAttributes.Type, TimingXml.IterationUnits) ?? IterationUnit.Element;
        bool backwards = context.Boolean(element, TimingAttributes.Backwards) ?? false;
        if (element.Element(TimingNames.TmAbs) is { } absolute && context.Time(absolute, TimingAttributes.Val) is { } time)
        {
            return new TextIteration(unit, backwards, time);
        }

        if (element.Element(TimingNames.TmPct) is { } relative && context.Percentage(relative, TimingAttributes.Val) is { } fraction)
        {
            if (fraction.Units >= 0)
            {
                return new TextIteration(unit, backwards, fraction);
            }

            context.Invalid(relative, TimingAttributes.Val);
        }

        return TextIteration.WithDefaultInterval(unit, backwards);
    }

    private static ConditionTarget? ReadTarget(TimingElement element, TimingReadContext context)
    {
        if (element.Element(TimingNames.Tn) is { } node)
        {
            return context.Unsigned(node, TimingAttributes.Val) is { } id ? new TimeNodeReference(id) : null;
        }

        if (element.Element(TimingNames.Rtn) is { } runtime)
        {
            if (context.Token(runtime, TimingAttributes.Val) is { } token)
            {
                if (ConditionTokens.TryParseRuntimeNode(token, out RuntimeNode value))
                {
                    return new RuntimeNodeReference(value);
                }

                context.Invalid(runtime, TimingAttributes.Val);
            }

            return null;
        }

        if (element.Element(TimingXml.Target) is not { } target)
        {
            return null;
        }

        if (target.Element(TimingNames.SldTgt) is not null)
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
            && TimingReadContext.Text(bookmark, TimingAttributes.BmkName) is { Length: > 0 } name
                ? ElementReference.ForShape(media, name)
                : null;
    }
}
