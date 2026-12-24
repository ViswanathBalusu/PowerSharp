// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>
/// Puts a changed timing that needs PowerPoint 2010 or later into alternate content: PowerPoint has the whole <c>p:timing</c> in a choice then, and in the fallback the same one without what the choice requires
/// (a bookmark trigger with its sequence and its build entries, bounce attributes).
/// </summary>
internal static class TimingAlternateContent
{
    /// <summary>Wraps a timing where it needs it.</summary>
    /// <param name="timing">The written <c>p:timing</c>.</param>
    /// <param name="requires">What the choice of the file required.</param>
    /// <returns>The element, or the alternate content around it.</returns>
    public static XElement Apply(XElement timing, string requires)
    {
        var needed = new List<(string Prefix, string Uri)>();
        if (requires.Length > 0)
        {
            HashSet<string> used = [.. timing.DescendantsAndSelf().Where(static element => !IsInExtension(element)).SelectMany(NamespacesOf)];
            foreach ((string prefix, string uri) in TimingXml.ParseRequirements(requires))
            {
                if (used.Contains(uri))
                {
                    needed.Add((prefix, uri));
                }
            }
        }

        if (needed.All(static pair => pair.Uri != AnimationXml.PowerPoint2010) && timing.Descendants(TimingXml.BookmarkTarget).Any())
        {
            needed.Add(("p14", AnimationXml.PowerPoint2010));
        }

        if (needed.Count == 0)
        {
            return timing;
        }

        var fallback = new XElement(timing);
        RemoveUses(fallback, [.. needed.Select(static pair => pair.Uri)]);
        AnimationXml.TrimDeclarations(fallback, forPage: true);
        return AnimationXml.Wrap(timing, needed, fallback);
    }

    private static void RemoveUses(XElement timing, HashSet<string> namespaces)
    {
        HashSet<(string?, string?)> before = GroupsOf(timing);
        foreach (XElement element in timing.Descendants().Where(element => namespaces.Contains(element.Name.NamespaceName) && !IsInExtension(element)).ToArray())
        {
            // A trigger that is not known leaves nothing to do for its sequence.
            XElement? sequence = element.Ancestors(TimingXml.P + "cond").Any()
                ? element.Ancestors(TimingXml.P + "seq").FirstOrDefault(static node => node.Element(TimingXml.CommonNode)?.Attribute("nodeType")?.Value == "interactiveSeq") ?? element.Ancestors().FirstOrDefault(static node => TimingXml.IsTimeNode(node.Name) && node.Parent?.Name != TimingXml.NodeList)
                : null;
            if (sequence?.Parent is { } list)
            {
                sequence.Remove();
                RemoveEmpty(list);
            }
            else if (element.Parent is not null)
            {
                element.Remove();
            }
        }

        timing.DescendantsAndSelf().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && namespaces.Contains(attribute.Name.NamespaceName)).Remove();
        before.ExceptWith(GroupsOf(timing));
        if (timing.Element(TimingXml.BuildList) is { } builds)
        {
            builds.Elements().Where(entry => before.Contains((entry.Attribute(TimingXml.ShapeId)?.Value, entry.Attribute("grpId")?.Value ?? "0"))).Remove();
            RemoveEmpty(builds);
        }
    }

    // The shapes and groups that the effects name, which their build entries belong to.
    private static HashSet<(string?, string?)> GroupsOf(XElement timing)
    {
        return [.. timing.Descendants(TimingXml.CommonNode)
            .Where(static node => node.Attribute("grpId") is not null)
            .SelectMany(static node => node.Descendants(TimingXml.ShapeTarget).Select(target => (target.Attribute(TimingXml.ShapeId)?.Value, node.Attribute("grpId")?.Value)))];
    }

    private static void RemoveEmpty(XElement list)
    {
        if (!list.HasElements)
        {
            list.Remove();
        }
    }

    private static bool IsInExtension(XElement element)
    {
        return element.AncestorsAndSelf(TimingXml.P + PptxNames.ExtLst).Any();
    }

    private static IEnumerable<string> NamespacesOf(XElement element)
    {
        return element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => attribute.Name.NamespaceName).Append(element.Name.NamespaceName);
    }
}
