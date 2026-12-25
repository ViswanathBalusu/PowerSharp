// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>What a timing was read from. While the model still has what was read, the payload is written as the file has it (SR-ANI-004).</summary>
/// <param name="payload">The payload of the page, or <see langword="null"/> for the timing of a copied page, which has none.</param>
/// <param name="root">The <c>p:timing</c>, which the nodes refer to. It is never changed.</param>
/// <param name="requires">What the choice around it required (<see cref="AnimationXml.RequirementsOf"/>).</param>
internal sealed class LoadedTiming(PreservedPayload? payload, TimingElement root, string requires)
{
    /// <summary>Initializes what a timing is read from.</summary>
    /// <param name="payload">The payload of the page, or <see langword="null"/>.</param>
    /// <param name="element">The <c>p:timing</c>.</param>
    /// <param name="requires">What the choice around it required.</param>
    public LoadedTiming(PreservedPayload? payload, XElement element, string requires)
        : this(payload, new TimingElement(element), requires)
    {
    }

    /// <summary>Gets the payload of the page, or <see langword="null"/>.</summary>
    public PreservedPayload? Payload { get; } = payload;

    /// <summary>Gets the element that the readers read.</summary>
    public TimingElement Root { get; } = root;

    /// <summary>Gets the element as one of a tree. A timing that was read from a <see cref="TimingDocument"/> has none until it is asked for.</summary>
    public XElement Element => Root.Source!;

    /// <summary>Gets what the choice around it required.</summary>
    public string Requires { get; } = requires;
}

/// <summary>Reads <c>p:timing</c> (SR-ANI-001 to SR-ANI-005) and checks its limits (FR-ANI-800).</summary>
internal static class TimingReader
{
    /// <summary>Reads the timing of a page from the payload that the page keeps of it.</summary>
    /// <param name="page">The page: a slide, a layout or a master.</param>
    /// <param name="context">The read.</param>
    /// <param name="source">The element of the part and the payload that it became, when the part is still open and its text is in memory.</param>
    /// <returns>The timing, or <see langword="null"/> when the page has none.</returns>
    public static SlideTiming? Read(SlideBase page, TimingReadContext context, (PlainXmlElement Element, PreservedPayload Payload)? source = null)
    {
        if (AnimationXml.FindPayload(page, PptxNames.Timing) is { Kind: PreservedKind.Element } plain
            && TimingDocument.TryRead(plain, source is { } open && ReferenceEquals(open.Payload, plain) ? open.Element : null) is { } document)
        {
            return ReadElement(new LoadedTiming(plain, document.Root, string.Empty), context);
        }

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
        try
        {
            return ReadElement(loaded.Root, loaded, context);
        }
        finally
        {
            loaded.Root.Document?.Release(isReferredTo: true);
        }
    }

    private static SlideTiming ReadElement(TimingElement element, LoadedTiming loaded, TimingReadContext context)
    {
        TimingElement? rootElement = null;
        int roots = 0;
        foreach (TimingElement node in element.Element(TimingXml.NodeList)?.Elements() ?? default)
        {
            roots++;
            if (rootElement is null && node.Name == TimingNames.Par && node.Element(TimingXml.CommonNode) is not null)
            {
                rootElement = node;
            }
        }

        bool isCanonical = roots <= (rootElement is null ? 0 : 1);
        if (!isCanonical)
        {
            context.Report?.Invoke(DiagnosticDescriptors.TimingTreeIsNotCanonical, "tnLst");
        }

        bool isBeyondLimit = CheckElements(element, context);
        if (isBeyondLimit || (roots > 0 && rootElement is null))
        {
            return new SlideTiming { IsReadOnly = true, Loaded = loaded };
        }

        var timing = new SlideTiming { Loaded = loaded };
        if (rootElement is { } root)
        {
            timing.SetRoot((ParallelTimeNode)TimeNodeReader.Read(root, context)!);
            ReportPresets(timing, context);
        }

        if (isCanonical && context.Report is not null && !timing.IsCanonical)
        {
            context.Report(DiagnosticDescriptors.TimingTreeIsNotCanonical, "tnLst");
        }

        foreach (TimingElement build in element.Element(TimingXml.BuildList)?.Elements() ?? default)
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

        foreach (TimeNode effect in timing.RootOrNull is { } root ? SlideTiming.Subtree(root) : [])
        {
            if (!BehaviorTargets.IsEffect(effect))
            {
                continue;
            }

            CommonTimeNode node = effect.Timing;
            if (node.PresetClass is { } effectClass && node.PresetId is { } id && EffectPresets.Find(effectClass, id) is null)
            {
                context.Report(DiagnosticDescriptors.EffectPreset, "preset " + node.PresetClassToken + " " + id.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    // Goes through all elements once, for the limits and for what the elements refer to. Tells whether the timing exceeds a limit, which is reported before what the references lead to.
    private static bool CheckElements(TimingElement timing, TimingReadContext context)
    {
        ReferenceCheck? references = context.Report is null && context.FindSound is null ? null : new ReferenceCheck(context);
        long nodes = 0;
        bool isBeyondLimit = false;
        var walk = new TimingWalk(timing);
        while (walk.MoveNext())
        {
            XName name = walk.Current.Name;
            if (!isBeyondLimit && IsBeyondLimit(walk, name, context.Limits, ref nodes))
            {
                isBeyondLimit = true;
                if (references is null)
                {
                    break;
                }
            }

            references?.Check(walk, name);
        }

        if (isBeyondLimit)
        {
            context.Report?.Invoke(DiagnosticDescriptors.TimingTreeExceedsLimitOfSection, PptxNames.Timing);
        }

        references?.Finish();
        return isBeyondLimit;
    }

    private static bool IsBeyondLimit(TimingWalk walk, XName name, TimingLimits limits, ref long nodes)
    {
        TimingElement element = walk.Current;
        if (name == TimingXml.CommonNode)
        {
            return ++nodes > limits.MaxNodes || IsDeeperThan(walk, limits.MaxDepth);
        }

        if (name == TimingXml.KeyframeList)
        {
            return HasMoreThan(element, limits.MaxKeyframes);
        }

        if (name == TimingNames.Tav)
        {
            return element.TryGetAttribute(TimingAttributes.Fmla, out ReadOnlySpan<char> formula) && formula.Length > limits.MaxFormulaLength;
        }

        if (name == TimingNames.AnimMotion)
        {
            return element.Attribute(TimingAttributes.Path) is { } path && !MotionPath.TryParse(path, limits.MaxPathPoints, out _, out MotionPathParseError error) && error.IsLimitExceeded;
        }

        return name == TimingXml.BuildList && HasMoreThan(element, limits.MaxBuildEntries);
    }

    private static bool IsDeeperThan(TimingWalk walk, int depth)
    {
        if (walk.Around.Count < depth)
        {
            return false;
        }

        int above = 0;
        foreach (TimingElement element in walk.Around)
        {
            above += element.Name == TimingXml.CommonNode ? 1 : 0;
        }

        return above >= depth;
    }

    private static bool HasMoreThan(TimingElement list, int count)
    {
        TimingElement? item = list.FirstChild;
        for (int i = 0; i < count && item is not null; i++)
        {
            item = item.Value.Next;
        }

        return item is not null;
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

/// <summary>
/// Notes the audio of every sound target of a timing, and reports what leads nowhere: sounds (PS2012), shapes (PS2001) and time nodes (PS2011), and IDs that two nodes have (PS2002).
/// </summary>
/// <param name="context">The read, which wants reports or sounds.</param>
internal sealed class ReferenceCheck(TimingReadContext context)
{
    private readonly TimeNodeIdSet _ids = new();
    private readonly HashSet<uint> _references = [];
    private List<(DiagnosticDescriptor Descriptor, string Detail)>? _findings;

    /// <summary>Looks at an element.</summary>
    /// <param name="walk">The walk that is on it.</param>
    /// <param name="name">Its name.</param>
    public void Check(TimingWalk walk, XName name)
    {
        TimingElement element = walk.Current;
        if (name == TimingXml.SoundTarget)
        {
            if (element.GetNote() is null && context.FindSound is { } findSound)
            {
                if (element.Attribute(TimingXml.Embed) is { Length: > 0 } relationship && findSound(relationship) is { } sound && sound != default)
                {
                    element.SetNote(sound);
                }
                else
                {
                    Add(DiagnosticDescriptors.SoundOrMediaRelationshipMissing, "sndTgt");
                }
            }
        }
        else if (context.Report is null)
        {
            return;
        }
        else if (name == TimingXml.CommonNode)
        {
            if (IdOf(element, TimingAttributes.Id) is { } id && !_ids.Add(id))
            {
                Add(DiagnosticDescriptors.DuplicateTimeNodeIDs, "cTn " + id.ToString(CultureInfo.InvariantCulture));
            }
        }
        else if (name == TimingNames.Tn)
        {
            if (IdOf(element, TimingAttributes.Val) is { } reference)
            {
                _ = _references.Add(reference);
            }
        }
        else if (context.HasShape is { } hasShape && TimingXml.NamesShape(name, walk.Parent.Name) && IdOf(element, TimingXml.ShapeId) is { } shape && !hasShape(shape))
        {
            Add(DiagnosticDescriptors.TargetNamesShapeIDThatDoes, "spid " + shape.ToString(CultureInfo.InvariantCulture));
        }
        else if (context.IsMediaFrame is { } isMediaFrame && name == TimingXml.ShapeTarget && walk.Around.Count > 1 && walk.Around[^2].Name == TimingXml.CommonMedia && IdOf(element, TimingXml.ShapeId) is { } frame && !isMediaFrame(frame))
        {
            Add(DiagnosticDescriptors.TargetNamesShapeIDThatDoes, "media " + frame.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Reports what was found, in the order of the document, and then the nodes that conditions refer to and that are not there.</summary>
    public void Finish()
    {
        foreach ((DiagnosticDescriptor descriptor, string detail) in _findings ?? [])
        {
            context.Report?.Invoke(descriptor, detail);
        }

        foreach (uint missing in _references.Where(reference => !_ids.Contains(reference)).Order())
        {
            context.Report?.Invoke(DiagnosticDescriptors.ConditionReferencesMissingTimeNode, "tn " + missing.ToString(CultureInfo.InvariantCulture));
        }
    }

    private void Add(DiagnosticDescriptor descriptor, string detail)
    {
        (_findings ??= []).Add((descriptor, detail));
    }

    private static uint? IdOf(TimingElement element, XName name)
    {
        return element.TryGetAttribute(name, out ReadOnlySpan<char> text) && uint.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint id) ? id : null;
    }
}

/// <summary>A set of the IDs of time nodes, which nearly always count up from 1, so that a bit for each is enough.</summary>
internal sealed class TimeNodeIdSet
{
    private const uint MaxDense = 1 << 20;

    private ulong[] _dense = new ulong[32];
    private HashSet<uint>? _others;

    /// <summary>Adds an ID.</summary>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="false"/> when the set has it already.</returns>
    public bool Add(uint id)
    {
        if (id >= MaxDense)
        {
            return (_others ??= []).Add(id);
        }

        int word = (int)(id / 64);
        if (word >= _dense.Length)
        {
            Array.Resize(ref _dense, Math.Max(word + 1, _dense.Length * 2));
        }

        ulong bit = 1UL << (int)(id % 64);
        bool isNew = (_dense[word] & bit) == 0;
        _dense[word] |= bit;
        return isNew;
    }

    /// <summary>Tells whether an ID was added.</summary>
    /// <param name="id">The ID.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool Contains(uint id)
    {
        return id >= MaxDense ? _others?.Contains(id) == true : id / 64 < _dense.Length && (_dense[id / 64] & (1UL << (int)(id % 64))) != 0;
    }
}
