// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>What a timing was read from. While the model still has what was read, the payload is written as the file has it (SR-ANI-004).</summary>
/// <param name="Payload">The payload of the page, or <see langword="null"/> for the timing of a copied page, which has none.</param>
/// <param name="Element">The <c>p:timing</c>, which the nodes refer to. It is never changed.</param>
/// <param name="Requires">What the choice around it required (<see cref="AnimationXml.RequirementsOf"/>).</param>
internal sealed record LoadedTiming(PreservedPayload? Payload, XElement Element, string Requires);

/// <summary>Reads <c>p:timing</c> (SR-ANI-001 to SR-ANI-005) and checks its limits (FR-ANI-800).</summary>
internal static class TimingReader
{
    /// <summary>Reads the timing of a page from the payload that the page keeps of it.</summary>
    /// <param name="page">The page: a slide, a layout or a master.</param>
    /// <param name="context">The read.</param>
    /// <returns>The timing, or <see langword="null"/> when the page has none.</returns>
    public static SlideTiming? Read(SlideBase page, TimingReadContext context)
    {
        if (AnimationXml.Find(page, PptxNames.Timing) is not { } found
            || AnimationXml.Select(found.Payload, found.Xml, PptxNames.Timing, out bool isResolved) is not { } element)
        {
            return null;
        }

        if (!isResolved)
        {
            context.Report?.Invoke(DiagnosticDescriptors.AlternateContentWithNoSupportedChoice, PptxNames.Timing);
        }

        return ReadElement(new LoadedTiming(found.Payload, element, AnimationXml.RequirementsOf(found.Payload, found.Xml)), context);
    }

    /// <summary>Reads a timing.</summary>
    /// <param name="loaded">What it is read from. The timing refers to it, so the element is not changed any more.</param>
    /// <param name="context">The read.</param>
    /// <returns>The timing.</returns>
    public static SlideTiming ReadElement(LoadedTiming loaded, TimingReadContext context)
    {
        XElement element = loaded.Element;
        XElement[] roots = [.. element.Element(TimingXml.NodeList)?.Elements() ?? []];
        XElement? rootElement = roots.FirstOrDefault(static node => node.Name == TimingXml.P + "par" && node.Element(TimingXml.CommonNode) is not null);
        bool isCanonical = roots.Length <= (rootElement is null ? 0 : 1);
        if (!isCanonical)
        {
            context.Report?.Invoke(DiagnosticDescriptors.TimingTreeIsNotCanonical, "tnLst");
        }

        bool isBeyondLimit = IsBeyondLimit(element, context.Limits);
        if (isBeyondLimit)
        {
            context.Report?.Invoke(DiagnosticDescriptors.TimingTreeExceedsLimitOfSection, PptxNames.Timing);
        }

        ResolveReferences(element, context);
        if (isBeyondLimit || (roots.Length > 0 && rootElement is null))
        {
            return new SlideTiming { IsReadOnly = true, Loaded = loaded };
        }

        var timing = new SlideTiming { Loaded = loaded };
        if (rootElement is not null)
        {
            timing.SetRoot((ParallelTimeNode)TimeNodeReader.Read(rootElement, context)!);
            ReportPresets(timing, context);
        }

        if (isCanonical && context.Report is not null && !timing.IsCanonical)
        {
            context.Report(DiagnosticDescriptors.TimingTreeIsNotCanonical, "tnLst");
        }

        foreach (XElement build in element.Element(TimingXml.BuildList)?.Elements() ?? [])
        {
            if (BuildListReader.Read(build, context) is { } entry)
            {
                timing.Builds.Add(entry);
            }
        }

        return timing;
    }

    // An effect whose preset is not in the catalog stays as it is and is named once (FR-ANI-179).
    private static void ReportPresets(SlideTiming timing, TimingReadContext context)
    {
        if (context.Report is null)
        {
            return;
        }

        foreach (TimeNode effect in EffectNodes.Of(timing))
        {
            CommonTimeNode node = effect.Timing;
            if (node.PresetClass is { } effectClass && node.PresetId is { } id && EffectPresets.Find(effectClass, id) is null)
            {
                context.Report(DiagnosticDescriptors.EffectPreset, "preset " + node.PresetClassToken + " " + id.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    private static bool IsBeyondLimit(XElement timing, TimingLimits limits)
    {
        long nodes = 0;
        foreach (XElement element in timing.Descendants())
        {
            if (element.Name == TimingXml.CommonNode)
            {
                if (++nodes > limits.MaxNodes || element.Ancestors(TimingXml.CommonNode).Count() >= limits.MaxDepth)
                {
                    return true;
                }
            }
            else if (element.Name == TimingXml.KeyframeList)
            {
                if (element.Elements().Skip(limits.MaxKeyframes).Any())
                {
                    return true;
                }
            }
            else if (element.Name == TimingXml.P + "tav")
            {
                if (element.Attribute("fmla")?.Value.Length > limits.MaxFormulaLength)
                {
                    return true;
                }
            }
            else if (element.Name == TimingXml.P + "animMotion")
            {
                if (element.Attribute("path") is { } path && !MotionPath.TryParse(path.Value, limits.MaxPathPoints, out _, out MotionPathParseError error) && error.IsLimitExceeded)
                {
                    return true;
                }
            }
            else if (element.Name == TimingXml.BuildList && element.Elements().Skip(limits.MaxBuildEntries).Any())
            {
                return true;
            }
        }

        return false;
    }

    // Notes the audio of every sound target, and reports what leads nowhere: sounds (PS2012), shapes (PS2001) and time nodes (PS2011), and IDs that two nodes have (PS2002).
    private static void ResolveReferences(XElement timing, TimingReadContext context)
    {
        var ids = new HashSet<uint>();
        var references = new HashSet<uint>();
        foreach (XElement element in timing.Descendants())
        {
            if (element.Name == TimingXml.SoundTarget)
            {
                if (element.Annotation<TimingValue>() is null && context.FindSound is { } findSound)
                {
                    if (element.Attribute(TimingXml.Embed)?.Value is { Length: > 0 } relationship && findSound(relationship) is { } sound && sound != default)
                    {
                        element.AddAnnotation(new TimingValue(sound));
                    }
                    else
                    {
                        context.Report?.Invoke(DiagnosticDescriptors.SoundOrMediaRelationshipMissing, "sndTgt");
                    }
                }
            }
            else if (context.Report is null)
            {
                continue;
            }
            else if (element.Name == TimingXml.CommonNode)
            {
                if (IdOf(element, "id") is { } id && !ids.Add(id))
                {
                    context.Report(DiagnosticDescriptors.DuplicateTimeNodeIDs, "cTn " + id.ToString(CultureInfo.InvariantCulture));
                }
            }
            else if (element.Name == TimingXml.P + "tn")
            {
                if (IdOf(element, "val") is { } reference)
                {
                    _ = references.Add(reference);
                }
            }
            else if (context.HasShape is { } hasShape && TimingXml.NamesShape(element) && IdOf(element, TimingXml.ShapeId) is { } shape && !hasShape(shape))
            {
                context.Report(DiagnosticDescriptors.TargetNamesShapeIDThatDoes, "spid " + shape.ToString(CultureInfo.InvariantCulture));
            }
            else if (context.IsMediaFrame is { } isMediaFrame && element.Name == TimingXml.ShapeTarget && element.Parent?.Parent?.Name == TimingXml.CommonMedia && IdOf(element, TimingXml.ShapeId) is { } frame && !isMediaFrame(frame))
            {
                context.Report(DiagnosticDescriptors.TargetNamesShapeIDThatDoes, "media " + frame.ToString(CultureInfo.InvariantCulture));
            }
        }

        references.ExceptWith(ids);
        foreach (uint missing in references.Order())
        {
            context.Report?.Invoke(DiagnosticDescriptors.ConditionReferencesMissingTimeNode, "tn " + missing.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static uint? IdOf(XElement element, XName name)
    {
        return uint.TryParse(element.Attribute(name)?.Value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint id) ? id : null;
    }

    /// <summary>Gets the audio that the sounds of a timing need.</summary>
    /// <param name="timing">The timing.</param>
    /// <returns>The identities of the audio.</returns>
    public static IEnumerable<BlobId> SoundsOf(SlideTiming timing)
    {
        XElement? element = timing.IsReadOnly ? timing.Loaded?.Element : new TimingWriter().Write(timing);
        return element?.Descendants(TimingXml.SoundTarget).Select(static target => target.Annotation<TimingValue>()?.Value).OfType<BlobId>() ?? [];
    }
}
