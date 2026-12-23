// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// Puts what the model changed into the element that a node was read from, so that everything the model does not know stays where it is (FR-ANI-009, SR-ANI-070). It compares two elements that the writer made:
/// one of the values that were read and one of the values of today. Where they agree, the text of the file is kept.
/// </summary>
internal static class TimingMerge
{
    private static readonly HashSet<XName> s_valueLists = [TimingXml.KeyframeList, TimingXml.AttributeNameList, TimingXml.P + "stCondLst", TimingXml.P + "endCondLst", TimingXml.P + "prevCondLst", TimingXml.P + "nextCondLst"];

    private static readonly HashSet<XName> s_nodeLists = [TimingXml.NodeList, TimingXml.ChildList, TimingXml.SubNodeList, TimingXml.BuildList, TimingXml.TemplateList];

    /// <summary>Merges an element.</summary>
    /// <param name="origin">The element that was read.</param>
    /// <param name="old">What the writer makes of the values that were read, without the items of the lists of nodes.</param>
    /// <param name="fresh">What the writer makes of the values of today, which is used up: its parts move into the result. Items of lists of nodes are final and carry the element they were read from (<see cref="TimingSource"/>).</param>
    /// <returns>The merged element.</returns>
    public static XElement Merge(XElement origin, XElement old, XElement fresh)
    {
        // A color is one of several elements with content of their own, so it is replaced as a whole.
        if (old.Element(TimingXml.Color) is not null || fresh.Element(TimingXml.Color) is not null)
        {
            return XNode.DeepEquals(old, fresh) ? TimingXml.Copy(origin) : TimingXml.Detach(fresh);
        }

        var result = new XElement(origin.Name, MergeAttributes(origin, old, fresh));
        if ((fresh.Annotation<TimingValue>() ?? origin.Annotation<TimingValue>()) is { } value)
        {
            result.AddAnnotation(value);
        }

        if (!origin.HasElements && !fresh.HasElements)
        {
            string text = old.Value == fresh.Value ? origin.Value : fresh.Value;
            if (text.Length > 0)
            {
                result.Value = text;
            }

            return result;
        }

        // The parts of the new element move into the result, so its order is noted first.
        XElement[] freshChildren = [.. fresh.Elements()];
        var written = new Dictionary<XName, XElement?>();
        foreach (XElement child in origin.Elements())
        {
            // The schema has every child once; a second one is kept like an unknown element.
            XElement? merged = written.ContainsKey(child.Name) ? TimingXml.Copy(child) : MergeChild(child, old.Element(child.Name), fresh.Element(child.Name));
            _ = written.TryAdd(child.Name, merged);
            if (merged is not null)
            {
                result.Add(merged);
            }
        }

        XElement? previous = null;
        foreach (XElement child in freshChildren)
        {
            if (written.TryGetValue(child.Name, out XElement? existing))
            {
                previous = existing ?? previous;
                continue;
            }

            // What the model says of an element that the file does not have, or not in a known form, and that nobody has set.
            if (old.Element(child.Name) is { } before && XNode.DeepEquals(before, child))
            {
                continue;
            }

            XElement added = TimingXml.Detach(child);
            if (previous is null)
            {
                result.AddFirst(added);
            }
            else
            {
                previous.AddAfterSelf(added);
            }

            previous = added;
        }

        return result;
    }

    /// <summary>Merges a list whose items are final.</summary>
    /// <param name="origin">The list that was read, or <see langword="null"/>.</param>
    /// <param name="name">The name of the list.</param>
    /// <param name="items">The items.</param>
    /// <returns>The list, or <see langword="null"/> when it is left out.</returns>
    public static XElement? MergeItems(XElement? origin, XName name, IReadOnlyList<XElement> items)
    {
        if (origin is null)
        {
            return items.Count == 0 ? null : new XElement(name, items);
        }

        bool hadItems = origin.Elements().Any(TimingXml.IsItem);
        bool hasOther = origin.Elements().Any(static child => !TimingXml.IsItem(child));
        if (items.Count == 0 && hadItems && !hasOther)
        {
            return null;
        }

        var result = new XElement(origin.Name, origin.Attributes());

        // What the model does not know stays behind the item that it followed, or the last one before it that is still there.
        var place = new Dictionary<XElement, XElement>(ReferenceEqualityComparer.Instance);
        foreach (XElement item in items)
        {
            result.Add(item);
            var placed = (XElement)result.LastNode!;
            if (item.Annotation<TimingSource>() is { } source)
            {
                place[source.Element] = placed;
                placed.RemoveAnnotations<TimingSource>();
            }
        }

        XElement? behind = null;
        foreach (XElement child in origin.Elements())
        {
            if (TimingXml.IsItem(child))
            {
                behind = place.GetValueOrDefault(child) ?? behind;
                continue;
            }

            XElement kept = TimingXml.Copy(child);
            if (behind is null)
            {
                result.AddFirst(kept);
            }
            else
            {
                behind.AddAfterSelf(kept);
            }

            behind = kept;
        }

        return result;
    }

    private static IEnumerable<XAttribute> MergeAttributes(XElement origin, XElement old, XElement fresh)
    {
        foreach (XAttribute attribute in origin.Attributes())
        {
            string? before = old.Attribute(attribute.Name)?.Value;
            string? now = fresh.Attribute(attribute.Name)?.Value;
            if (before == now)
            {
                yield return attribute;
            }
            else if (now is not null)
            {
                yield return new XAttribute(attribute.Name, now);
            }
        }

        foreach (XAttribute attribute in fresh.Attributes())
        {
            if (origin.Attribute(attribute.Name) is null && old.Attribute(attribute.Name)?.Value != attribute.Value)
            {
                yield return attribute;
            }
        }
    }

    private static XElement? MergeChild(XElement origin, XElement? old, XElement? fresh)
    {
        if (s_nodeLists.Contains(origin.Name))
        {
            // The writer has merged it.
            return fresh is not null ? TimingXml.Detach(fresh) : origin.Elements().Any(TimingXml.IsItem) ? null : TimingXml.Copy(origin);
        }

        if (fresh is null)
        {
            return old is null ? TimingXml.Copy(origin) : null;
        }

        if (old is null)
        {
            return TimingXml.Detach(fresh);
        }

        return s_valueLists.Contains(origin.Name) ? MergeValues(origin, old, fresh) : Merge(origin, old, fresh);
    }

    // The items of these lists have no identity: an item that is equal to one that was read is that one.
    private static XElement MergeValues(XElement origin, XElement old, XElement fresh)
    {
        if (XNode.DeepEquals(old, fresh))
        {
            return TimingXml.Copy(origin);
        }

        XElement[] sources = [.. origin.Elements().Where(TimingXml.IsItem)];
        XElement[] before = [.. old.Elements()];
        XElement[] now = [.. fresh.Elements()];
        bool byPosition = before.Length == now.Length;
        var items = new List<XElement>(now.Length);
        int next = 0;
        for (int i = 0; i < now.Length; i++)
        {
            int match = byPosition ? i : Array.FindIndex(before, next, item => XNode.DeepEquals(item, now[i]));
            XElement item;
            if (match < 0)
            {
                item = TimingXml.Detach(now[i]);
            }
            else
            {
                item = Merge(sources[match], before[match], now[i]);
                item.AddAnnotation(new TimingSource(sources[match]));
                next = match + 1;
            }

            items.Add(item);
        }

        return MergeItems(origin, origin.Name, items) ?? new XElement(origin.Name);
    }
}

/// <summary>Notes the element that a written item was read from.</summary>
/// <param name="Element">The element.</param>
internal sealed record TimingSource(XElement Element);
