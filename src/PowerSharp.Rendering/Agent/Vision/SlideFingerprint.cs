// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Hashing;
using System.Text;
using System.Xml;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Vision;

/// <summary>What one shape is.</summary>
/// <param name="Hash">The hash of the shape.</param>
/// <param name="Group">The ref of the group that the shape is in, or <see langword="null"/>.</param>
internal readonly record struct ShapeFingerprint(UInt128 Hash, ElementRef? Group);

/// <summary>
/// What the shapes of a slide are, as one hash for each, so that two states of a slide can be compared after the first is gone (FR-AIX-175). A hash covers what
/// a save writes for the shape and, for charts and other frames whose content is in parts of its own, its <see cref="DeckView"/>.
/// </summary>
internal static class SlideFingerprint
{
    /// <summary>Hashes the shapes of a slide, those of groups included.</summary>
    internal static Dictionary<ElementRef, ShapeFingerprint> Of(Slide slide)
    {
        var hashes = new Dictionary<ElementRef, ShapeFingerprint>();
        SourcePage? loaded = null;
        _ = slide.HomePresentation.SourcePackage?.Pages.TryGetValue(slide, out loaded);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var canonical = CanonicalNodeWriter.ForSave(loaded?.Readers, scope);
        using var text = new MemoryStream();
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            if (!ElementRef.TryOf(shape, out ElementRef? reference))
            {
                continue;
            }

            text.SetLength(0);
            using (var writer = XmlWriter.Create(text, new XmlWriterSettings { ConformanceLevel = ConformanceLevel.Fragment, CheckCharacters = false }))
            {
                canonical.Write(writer, shape);
            }

            if (shape is GraphicFrame)
            {
                text.Write(Encoding.UTF8.GetBytes(DeckViewContributors.Default.Describe(shape, reference, DetailLevel.Full, RefResolver.Default).ToString()));
            }

            UInt128 hash = XxHash128.HashToUInt128(text.GetBuffer().AsSpan(0, (int)text.Length));
            hashes[reference] = new ShapeFingerprint(hash, shape.Parent is GroupShape group && ElementRef.TryOf(group, out ElementRef? groupRef) ? groupRef : null);
        }

        return hashes;
    }

    /// <summary>
    /// Lists the shapes that differ: those of the later state in its order, then those that only the earlier one has. A group is left out when a member of it
    /// is in the list.
    /// </summary>
    /// <remarks>Refs are compared below their slide, so that a slide can be compared with its copy.</remarks>
    internal static List<ElementRef> Compare(IReadOnlyDictionary<ElementRef, ShapeFingerprint> before, IReadOnlyDictionary<ElementRef, ShapeFingerprint> after)
    {
        var earlier = new Dictionary<string, UInt128>(before.Count);
        foreach ((ElementRef reference, (UInt128 hash, _)) in before)
        {
            earlier[PathOf(reference)] = hash;
        }

        var changed = new List<ElementRef>();
        var later = new HashSet<string>(after.Count);
        foreach ((ElementRef reference, (UInt128 hash, _)) in after)
        {
            string path = PathOf(reference);
            _ = later.Add(path);
            if (!earlier.TryGetValue(path, out UInt128 old) || old != hash)
            {
                changed.Add(reference);
            }
        }

        foreach (ElementRef reference in before.Keys)
        {
            if (!later.Contains(PathOf(reference)))
            {
                changed.Add(reference);
            }
        }

        var holders = new HashSet<string>();
        foreach (ElementRef reference in changed)
        {
            for (ElementRef? group = GetGroup(reference); group is not null; group = GetGroup(group))
            {
                _ = holders.Add(PathOf(group));
            }
        }

        _ = changed.RemoveAll(reference => holders.Contains(PathOf(reference)));
        return changed;

        ElementRef? GetGroup(ElementRef reference)
        {
            return after.TryGetValue(reference, out ShapeFingerprint now) ? now.Group : before.TryGetValue(reference, out ShapeFingerprint then) ? then.Group : null;
        }
    }

    private static string PathOf(ElementRef reference)
    {
        return string.Join('/', reference.Steps);
    }
}
