// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>What the reader noted on an element of the timing tree, so that the writer need not resolve it again: a <see cref="ColorSpec"/>, or the <c>BlobId</c> of a sound.</summary>
/// <param name="Value">The value.</param>
internal sealed record TimingValue(object Value);

/// <summary>Marks an element of a list that the model has an item for; all other elements of the list are kept.</summary>
internal sealed class TimingItem
{
    public static readonly TimingItem Instance = new();

    private TimingItem()
    {
    }
}

/// <summary>The names, the tokens and the texts of the timing tree (spec 20 sections 5.1 to 5.6).</summary>
internal static class TimingXml
{
    public static readonly XNamespace P = AnimationXml.P;
    public static readonly XNamespace A = AnimationXml.A;
    public static readonly XName CommonNode = P + "cTn";
    public static readonly XName CommonBehavior = P + "cBhvr";
    public static readonly XName CommonMedia = P + "cMediaNode";
    public static readonly XName NodeList = P + "tnLst";
    public static readonly XName ChildList = P + "childTnLst";
    public static readonly XName SubNodeList = P + "subTnLst";
    public static readonly XName BuildList = P + "bldLst";
    public static readonly XName TemplateList = P + "tmplLst";
    public static readonly XName KeyframeList = P + "tavLst";
    public static readonly XName AttributeNameList = P + "attrNameLst";
    public static readonly XName Target = P + "tgtEl";
    public static readonly XName ShapeTarget = P + "spTgt";
    public static readonly XName InkTarget = P + "inkTgt";
    public static readonly XName SoundTarget = P + "sndTgt";
    public static readonly XName BookmarkTarget = AnimationXml.P14 + "bmkTgt";
    public static readonly XName ShapeId = "spid";
    public static readonly XName Embed = AnimationXml.R + "embed";

    /// <summary>The element that stands for a color until the part is written; its annotation has the color.</summary>
    public static readonly XName Color = XName.Get("color", "urn:powersharp:timing");

    /// <summary>The element that stands for one of the <see cref="TimingDocument"/> that is written as the file has it, by its place in the attribute <c>n</c> (<see cref="TimingPatch"/>).</summary>
    public static readonly XName Place = XName.Get("place", "urn:powersharp:timing");

    public static readonly string[] IterationUnits = ["el", "wd", "lt"];
    public static readonly string[] OleChartElements = ["gridLegend", "series", "category", "ptInSeries", "ptInCategory"];
    public static readonly string[] DiagramSteps = ["sp", "bg"];
    public static readonly string[] ChartSteps = ["category", "ptInCategory", "series", "ptInSeries", "allPts", "gridLegend"];
    public static readonly string[] ParagraphBuilds = ["whole", "allAtOnce", "p", "cust"];
    public static readonly string[] ChartBuilds = ["allAtOnce", "series", "category", "seriesEl", "categoryEl"];
    public static readonly string[] DiagramBuilds = ["allAtOnce", "one", "lvlOne", "lvlAtOnce"];
    public static readonly string[] LegacyDiagramBuilds =
    [
        "whole", "depthByNode", "depthByBranch", "breadthByNode", "breadthByLvl", "cw", "cwIn", "cwOut", "ccw", "ccwIn", "ccwOut", "inByRing", "outByRing", "up", "down", "allAtOnce", "cust",
    ];

    /// <summary>Notes that the model has an item for an element.</summary>
    /// <param name="element">The element.</param>
    public static void MarkItem(XElement element)
    {
        if (!IsItem(element))
        {
            element.AddAnnotation(TimingItem.Instance);
        }
    }

    /// <summary>Tells whether the model has an item for an element.</summary>
    /// <param name="element">The element.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public static bool IsItem(XElement element)
    {
        return element.Annotation<TimingItem>() is not null;
    }

    /// <summary>Copies an element with what the reader noted on it.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The copy.</returns>
    public static XElement Copy(XElement element)
    {
        var copy = new XElement(element);
        using IEnumerator<XElement> copies = copy.DescendantsAndSelf().GetEnumerator();
        foreach (XElement original in element.DescendantsAndSelf())
        {
            _ = copies.MoveNext();
            if (original.Annotation<TimingValue>() is { } value)
            {
                copies.Current.AddAnnotation(value);
            }
        }

        return copy;
    }

    /// <summary>Takes an element out of its parent, so that it can be put elsewhere without a copy.</summary>
    /// <param name="element">The element, which its maker does not need any more.</param>
    /// <returns>The element.</returns>
    public static XElement Detach(XElement element)
    {
        if (element.Parent is not null)
        {
            element.Remove();
        }

        return element;
    }

    /// <summary>Tells whether two elements have the same names, attributes, child elements and texts. White space between elements and comments do not count.</summary>
    /// <param name="left">An element.</param>
    /// <param name="right">Another element.</param>
    /// <returns><see langword="true"/> when they have.</returns>
    public static bool IsSameMarkup(XElement left, XElement right)
    {
        if (left.Name != right.Name || left.HasElements != right.HasElements || (!left.HasElements && left.Value != right.Value))
        {
            return false;
        }

        XAttribute? leftAttribute = left.FirstAttribute;
        XAttribute? rightAttribute = right.FirstAttribute;
        for (; leftAttribute is not null && rightAttribute is not null; leftAttribute = leftAttribute.NextAttribute, rightAttribute = rightAttribute.NextAttribute)
        {
            if (leftAttribute.Name != rightAttribute.Name || leftAttribute.Value != rightAttribute.Value)
            {
                return false;
            }
        }

        if (leftAttribute is not null || rightAttribute is not null)
        {
            return false;
        }

        XElement? leftChild = ElementFrom(left.FirstNode);
        XElement? rightChild = ElementFrom(right.FirstNode);
        for (; leftChild is not null && rightChild is not null; leftChild = ElementFrom(leftChild.NextNode), rightChild = ElementFrom(rightChild.NextNode))
        {
            if (!IsSameMarkup(leftChild, rightChild))
            {
                return false;
            }
        }

        return leftChild is null && rightChild is null;

        static XElement? ElementFrom(XNode? node)
        {
            while (node is not null and not XElement)
            {
                node = node.NextNode;
            }

            return node as XElement;
        }
    }

    /// <summary>Makes the element that stands for a color.</summary>
    /// <param name="color">The color.</param>
    /// <param name="number">A number that equal colors share.</param>
    /// <returns>The element.</returns>
    public static XElement ColorPlaceholder(ColorSpec color, int number)
    {
        var element = new XElement(Color, new XAttribute("n", number.ToString(CultureInfo.InvariantCulture)));
        element.AddAnnotation(new TimingValue(color));
        return element;
    }

    /// <summary>Tells whether an element is a time node of the schema.</summary>
    /// <param name="name">The name of the element.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsTimeNode(XName name)
    {
        return name.Namespace == P
            && name.LocalName is "par" or "seq" or "excl" or "anim" or "animClr" or "animEffect" or "animMotion" or "animRot" or "animScale" or "cmd" or "set" or "audio" or "video";
    }

    /// <summary>Makes an attribute, or nothing for a value that is not declared.</summary>
    /// <param name="name">The name.</param>
    /// <param name="value">The value.</param>
    /// <returns>The attribute.</returns>
    public static XAttribute? Attribute(XName name, object? value)
    {
        string? text = value switch
        {
            null => null,
            string token => token,
            bool flag => flag ? "1" : "0",
            Ratio ratio => ratio.Units.ToString(CultureInfo.InvariantCulture),
            Angle angle => angle.Units.ToString(CultureInfo.InvariantCulture),
            float number => number.ToString("R", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => throw new ArgumentException("There is no attribute text for a value of the type " + value.GetType().Name + ".", nameof(value)),
        };
        return text is null ? null : new XAttribute(name, text);
    }

    /// <summary>Makes an element of the timing tree; parts that are <see langword="null"/> are left out.</summary>
    /// <param name="name">The local name in the namespace of PresentationML.</param>
    /// <param name="content">The attributes and children.</param>
    /// <returns>The element.</returns>
    public static XElement Element(string name, params object?[] content)
    {
        return new XElement(P + name, content);
    }

    /// <summary>Tells whether an element is a target or a build entry that names a shape.</summary>
    /// <param name="name">The name of the element.</param>
    /// <param name="parent">The name of its parent.</param>
    /// <returns><see langword="true"/> for an element that names a shape by <c>spid</c>.</returns>
    public static bool NamesShape(XName name, XName parent)
    {
        return name == ShapeTarget || name == InkTarget || name == BookmarkTarget || parent == BuildList;
    }

    /// <summary>Gets the namespaces that a <see cref="AnimationXml.RequirementsOf"/> text names.</summary>
    /// <param name="requires">The text.</param>
    /// <returns>The prefixes and their namespaces.</returns>
    public static IEnumerable<(string Prefix, string Uri)> ParseRequirements(string requires)
    {
        return requires.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static pair => (pair[..pair.IndexOf('=', StringComparison.Ordinal)], pair[(pair.IndexOf('=', StringComparison.Ordinal) + 1)..]));
    }
}
