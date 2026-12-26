// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.RoundTrip;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Media;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Timing;

/// <summary>A shape that counts in the hash of the animation of a page.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="ShapeId">Its identifier in the drawing.</param>
/// <param name="Atom">The content of its <c>AnimationInfoAtom</c>, or <see langword="null"/> for media without one.</param>
internal sealed record AnimatedShape(Shape Shape, uint ShapeId, byte[]? Atom);

/// <summary>
/// Chooses what the animation of a page is read from (FR-PPT-203, T22.14.04): the timing XML that PowerPoint 2007 and later keep, the timing tree of PowerPoint 2002, or the
/// animation settings of PowerPoint 97.
/// </summary>
/// <remarks>
/// An older program changes the settings of PowerPoint 97 only. The newer two count while the hash of the settings is the stored one; otherwise PowerPoint converts the settings.
/// </remarks>
internal static class TimingSourceSelector
{
    private const int HashLength = 4;
    private const uint ShapesPerCluster = 1024;
    private const string TimingElement = "timing";

    /// <summary>Reads the animation of a page whose shapes and texts have been read.</summary>
    /// <param name="context">The load.</param>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container of the page.</param>
    /// <param name="page">The page: a slide, a layout or a master.</param>
    /// <param name="shapes">The shapes by their identifiers in the drawing.</param>
    /// <param name="animated">The shapes with settings of PowerPoint 97, in the order of the drawing.</param>
    internal static void Apply(
        PptLoadContext context, RecordReader reader, in RecordEntry container, SlideBase page, IReadOnlyDictionary<uint, Shape>? shapes, IReadOnlyList<AnimatedShape> animated)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(animated);
        if (context.LegacyAnimation == LegacyAnimationMode.Ignore)
        {
            return;
        }

        SlideTiming? timing = null;
        if (context.LegacyAnimation == LegacyAnimationMode.PreferExtendedTiming)
        {
            timing = ReadRoundTrip(context, reader, container, page, shapes, animated);
            if (timing is not null)
            {
                context.RoundTrip!.Use.Timings++;
            }

            timing ??= ReadExtended(context, reader, container, shapes, animated);
        }

        if (timing is not null)
        {
            // The tree of a page without animation is a root without children.
            if (timing.RootOrNull is { Children.Count: > 0 })
            {
                PageAnimationMapper.SetTiming(page, timing);
            }
        }
        else
        {
            LegacyAnimationConverter.Convert(context, page, animated);
        }
    }

    // The hash that a program computed over the settings. PowerPoint counts media without settings as well.
    private static bool IsCurrent(uint hash, IReadOnlyList<AnimatedShape> animated)
    {
        return hash == RoundTripHashes.ComputeAnimationHash(animated.Select(static item => (item.ShapeId, new ReadOnlyMemory<byte>(item.Atom ?? []))))
            || hash == RoundTripHashes.ComputeAnimationHash(animated.Where(static item => item.Atom is not null).Select(static item => (item.ShapeId, new ReadOnlyMemory<byte>(item.Atom))));
    }

    private static SlideTiming? ReadRoundTrip(
        PptLoadContext context, RecordReader reader, in RecordEntry container, SlideBase page, IReadOnlyDictionary<uint, Shape>? shapes, IReadOnlyList<AnimatedShape> animated)
    {
        if (context.RoundTrip is not { } payloads)
        {
            return null;
        }

        var records = RoundTripRecordSet.Read(reader, container);
        if (records.Find(RecordType.RoundTripAnimationAtom12Atom) is not { } record
            || records.ReadUInt32(RecordType.RoundTripAnimationHashAtom12Atom) is not { } hash
            || !IsCurrent(hash, animated))
        {
            return null;
        }

        return payloads.Read(record.Offset, "timing", () =>
        {
            RoundTripPackage package = payloads.Open(records.GetContent(record));
            return package.Find(TimingElement + "Info") is { } part && package.ReadXml(part) is { } element && element.Name == TimingXml.P + TimingElement
                && TryMapShapes(element, shapes)
                ? Read(element, context, page, record.Offset, id => package.FindBinary(part, id), color => PageAnimationMapper.ReadColor(color, payloads.Context, null))
                : null;
        });
    }

    // The XML has the numbers that PowerPoint gives the shapes of a page, which are the low bits of those in the file. The number of a chart is another one, but its shape is an OLE
    // object here, which has no animated parts.
    private static bool TryMapShapes(XElement timing, IReadOnlyDictionary<uint, Shape>? shapes)
    {
        var numbers = new Dictionary<uint, Shape>();
        foreach ((uint shapeId, Shape shape) in shapes ?? new Dictionary<uint, Shape>())
        {
            _ = shape.HasId && numbers.TryAdd(shapeId % ShapesPerCluster, shape);
        }

        foreach (XAttribute attribute in timing.Descendants().Attributes(TimingXml.ShapeId))
        {
            if (!uint.TryParse(attribute.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint number) || !numbers.TryGetValue(number, out Shape? shape))
            {
                return false;
            }

            attribute.Value = shape.Id.ToString(CultureInfo.InvariantCulture);
        }

        return true;
    }

    private static SlideTiming? ReadExtended(
        PptLoadContext context, RecordReader reader, in RecordEntry container, IReadOnlyDictionary<uint, Shape>? shapes, IReadOnlyList<AnimatedShape> animated)
    {
        if (FindTag(context, reader, container) is not { } data)
        {
            return null;
        }

        RecordEntry? tree = null;
        RecordEntry? builds = null;
        foreach (RecordEntry record in reader.Walk(data.BodyOffset, data.EndOffset))
        {
            switch ((RecordType)record.Header.Type)
            {
                case RecordType.HashCodeAtom when TimeAtom.TryRead(reader, record, HashLength, out TimeAtom atom) && !IsCurrent(atom.UInt32(0), animated):
                    return null;
                case RecordType.TimeExtTimeNodeContainer:
                    tree ??= record;
                    break;
                case RecordType.BuildList:
                    builds ??= record;
                    break;
                default:
                    break;
            }
        }

        if (tree is not { } root)
        {
            return null;
        }

        var records = new TimeRecordContext(reader, shapes ?? new Dictionary<uint, Shape>(), context.Sounds, context.TimingLimits);
        XElement? element = ExtTimeNodeReader.Read(records, root);
        XElement? list = element is not null && builds is { } buildList ? BuildListReader.Read(records, buildList) : null;
        if (records.Failure is null && element is not null)
        {
            Check(records, root, element, list);
        }

        SlideTiming? timing = records.Failure is null && element is not null
            ? TimingReader.ReadElement(new LoadedTiming(null, TimingXml.Element(TimingElement, new XElement(TimingXml.NodeList, element), list), string.Empty), new TimingReadContext { Limits = context.TimingLimits })
            : null;
        if (timing is null or { IsReadOnly: true })
        {
            DocumentReports.Report(
                context.Reporter,
                DiagnosticDescriptors.ExtendedTimingInvalid,
                records.Failure is null ? root.Offset : records.FailureOffset,
                records.Failure ?? "beyond the limits of a timing");
            return null;
        }

        return timing;
    }

    // The root is one parallel node, and every node that a condition names is in the tree.
    private static void Check(TimeRecordContext records, in RecordEntry root, XElement element, XElement? builds)
    {
        if (element.Name != TimingXml.P + "par")
        {
            records.Fail(root, "root that is not a parallel node");
            return;
        }

        foreach (XElement reference in element.Descendants(TimingXml.P + "tn").Concat(builds?.Descendants(TimingXml.P + "tn") ?? []))
        {
            if (!uint.TryParse(reference.Attribute("val")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) || id == 0 || id > records.NodeCount)
            {
                records.Fail(root, "condition that names no time node");
                return;
            }
        }
    }

    private static RecordEntry? FindTag(PptLoadContext context, RecordReader reader, in RecordEntry container)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.ProgTags && child.Header.IsContainer)
            {
                var list = new DocInfoList();
                DocInfoListReader.ReadProgTags(reader, child, list, context.Reporter);
                if (list.FindTag(ProgTagMapper.Tag10)?.Data is { } data)
                {
                    return data;
                }
            }
        }

        return null;
    }

    private static SlideTiming Read(
        XElement element, PptLoadContext context, SlideBase page, long offset, Func<string, Primitives.Blobs.BlobId?> findSound, Func<XElement, Primitives.Colors.ColorSpec?> readColor)
    {
        HashSet<uint> ids = [.. page.Shapes.Descendants().Where(static shape => shape.HasId).Select(static shape => shape.Id)];
        return TimingReader.ReadElement(new LoadedTiming(null, element, string.Empty), new TimingReadContext
        {
            FindSound = findSound,
            ReadColor = readColor,
            HasShape = ids.Contains,
            IsMediaFrame = id => page.Shapes.FindById(id) is MediaFrame,
            Report = (descriptor, what) => DocumentReports.Report(context.Reporter, descriptor, offset, what),
            Limits = context.TimingLimits,
        });
    }
}
