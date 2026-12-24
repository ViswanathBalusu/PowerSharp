// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Knows the drawing part that the user shapes of a chart were read from: what each shape looked like then, and how to read the part again. A save and a copy of the chart use it.</summary>
internal sealed class ChartDrawingSource
{
    // What messages call a drawing that has no part yet.
    private const string NewPartName = "/ppt/drawings/new";

    private readonly LatePartReads _late;
    private readonly Func<PptxReadContext, XElement> _loadRoot;
    private readonly IBlipReadHost _images;
    private readonly IHyperlinkReadHost _hyperlinks;
    private readonly ImmutableArray<(ImmutableArray<byte> Content, ChartShapeAnchor Anchor)> _read;
    private readonly Dictionary<Shape, int> _slots = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the source of shapes that were just read.</summary>
    /// <param name="partName">The name of the part.</param>
    /// <param name="late">Reads the part again.</param>
    /// <param name="loadRoot">Loads the XML of the part.</param>
    /// <param name="images">The image host of the part.</param>
    /// <param name="hyperlinks">The hyperlink host of the part.</param>
    /// <param name="readers">What the readers kept of the shapes.</param>
    /// <param name="shapes">The shapes.</param>
    public ChartDrawingSource(
        string partName,
        LatePartReads late,
        Func<PptxReadContext, XElement> loadRoot,
        IBlipReadHost images,
        IHyperlinkReadHost hyperlinks,
        PageShapeReaders readers,
        ChartUserShapes shapes)
        : this(partName, late, loadRoot, images, hyperlinks, readers, [])
    {
        IReadOnlyList<ImmutableArray<byte>> contents = late.RunSilently(context => ChartDrawingWriter.GetContents(shapes, readers, context.Scope, partName));
        _read = [.. shapes.Shapes.Select((shape, i) => (contents[i], shapes.GetAnchor(shape)))];
        for (int i = 0; i < shapes.Shapes.Count; i++)
        {
            _slots.Add(shapes.Shapes[i], i);
        }
    }

    private ChartDrawingSource(
        string partName,
        LatePartReads late,
        Func<PptxReadContext, XElement> loadRoot,
        IBlipReadHost images,
        IHyperlinkReadHost hyperlinks,
        PageShapeReaders readers,
        ImmutableArray<(ImmutableArray<byte> Content, ChartShapeAnchor Anchor)> read)
    {
        PartName = partName;
        _late = late;
        _loadRoot = loadRoot;
        _images = images;
        _hyperlinks = hyperlinks;
        Readers = readers;
        _read = read;
    }

    /// <summary>Makes the source of the shapes of a chart that has no drawing part yet: an empty drawing, which a save writes as a new part once there are shapes.</summary>
    /// <param name="limits">The limits of the presentation.</param>
    /// <returns>The source.</returns>
    public static ChartDrawingSource CreateNew(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        HyperlinkTargets.NoTargets none = HyperlinkTargets.None;
        var late = new LatePartReads(limits, ConformanceClass.Transitional);
        return new ChartDrawingSource(NewPartName, late, static _ => ChartDrawingWriter.CreateRoot(), none, none, new PageShapeReaders(none, none), []);
    }

    /// <summary>Gets a value indicating whether there is no part yet, so that a save makes one when there are shapes.</summary>
    public bool IsNew => PartName == NewPartName;

    /// <summary>Gets the name of the part.</summary>
    public string PartName { get; }

    /// <summary>Gets what the readers kept of the shapes.</summary>
    public PageShapeReaders Readers { get; }

    /// <summary>Loads the XML of the part as it was read.</summary>
    /// <returns>The root, which the caller may change.</returns>
    public XElement LoadRoot()
    {
        return _late.RunSilently(_loadRoot);
    }

    /// <summary>Finds what differs from the part.</summary>
    /// <param name="shapes">The shapes of the chart now.</param>
    /// <returns>The state of each top-level shape, in their order.</returns>
    public ChartDrawingChanges FindChanges(ChartUserShapes shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        IReadOnlyList<ImmutableArray<byte>> contents = _late.RunSilently(context => ChartDrawingWriter.GetContents(shapes, Readers, context.Scope, PartName));
        var states = new ChartDrawingShapeState[shapes.Shapes.Count];
        bool isChanged = states.Length != _read.Length;
        for (int i = 0; i < states.Length; i++)
        {
            Shape shape = shapes.Shapes[i];
            int slot = _slots.GetValueOrDefault(shape, -1);
            states[i] = slot < 0
                ? new ChartDrawingShapeState(slot, HasNewContent: true, HasNewAnchor: true)
                : new ChartDrawingShapeState(slot, !contents[i].AsSpan().SequenceEqual(_read[slot].Content.AsSpan()), shapes.GetAnchor(shape) != _read[slot].Anchor);
            isChanged |= slot != i || states[i].HasNewContent || states[i].HasNewAnchor;
        }

        return new ChartDrawingChanges(isChanged, [.. states]);
    }

    /// <summary>Copies the shapes with their changes, by writing and reading them.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <param name="cloner">What the copy translates.</param>
    /// <returns>The detached copy, which knows the same part.</returns>
    public ChartUserShapes Copy(ChartUserShapes shapes, ChartCloner cloner)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(cloner);
        ChartDrawingChanges changes = FindChanges(shapes);
        var host = new ChartDrawingCopyHost(_images, _hyperlinks, cloner.Text);
        return _late.RunSilently(context =>
        {
            XElement root = _loadRoot(context);

            // The presentation of the original can be closed before the copy in another one is saved.
            XElement? own = cloner.Text is null ? null : new XElement(root);
            ChartDrawingWriter.Update(root, shapes, changes, Readers, context.Scope, PartName, host, host, size: null, isResized: false);
            ChartUserShapes copy = ChartDrawingReader.Read(context, root, PartName, host, host, out PageShapeReaders readers);
            copy.Source = new ChartDrawingSource(PartName, _late, own is null ? _loadRoot : _ => new XElement(own), host, host, readers, _read);
            for (int i = 0; i < copy.Shapes.Count; i++)
            {
                if (changes.Shapes[i].Slot is >= 0 and int slot)
                {
                    copy.Source._slots.Add(copy.Shapes[i], slot);
                }
            }

            return copy;
        });
    }
}

/// <summary>What changed in a chart drawing since it was read.</summary>
/// <param name="IsChanged">Whether anything did.</param>
/// <param name="Shapes">The state of each top-level shape.</param>
internal sealed record ChartDrawingChanges(bool IsChanged, ImmutableArray<ChartDrawingShapeState> Shapes);

/// <summary>What changed in a top-level shape of a chart drawing.</summary>
/// <param name="Slot">The number of its anchor in the part, or -1 for a new shape.</param>
/// <param name="HasNewContent">Whether the shape differs from the part.</param>
/// <param name="HasNewAnchor">Whether its place differs.</param>
internal readonly record struct ChartDrawingShapeState(int Slot, bool HasNewContent, bool HasNewAnchor);
