// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formats.Ppt.Timing;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>A main master that stands for a layout of another one (a content master).</summary>
/// <param name="MasterId">The identifier by which slides name it.</param>
/// <param name="OwnerId">The number that the main master with the layout has in its <c>RoundTripOriginalMainMasterId12Atom</c>, not its identifier.</param>
/// <param name="Number">The place of the layout in that master.</param>
/// <param name="Layout">The layout, as its XML says.</param>
/// <param name="Item">The container.</param>
internal sealed record ContentMaster(uint MasterId, uint OwnerId, int Number, SlideLayout Layout, PersistObject Item);

/// <summary>Makes the layouts of a PPT file that PowerPoint 2007 or later wrote (FR-PPT-068, FR-PPT-283, FR-PPT-284).</summary>
/// <remarks>
/// PowerPoint writes a layout that a slide uses as a main master of its own, which names the master it belongs to; an unused one is only a record of its master. When it
/// saves a file again, layouts can move from one form to the other, and slides then name theirs by the master and its number. Both forms have the layout as XML, without
/// its date, footer and slide number and without its other shapes: a content master has those as binary shapes, and a layout in a record has the items of its master.
/// </remarks>
internal static class ContentMasterReader
{
    private const string LayoutPart = "slideLayout";

    /// <summary>Finds the content masters among the main masters of a file, and reads the XML of their layouts.</summary>
    /// <param name="context">The load.</param>
    /// <param name="masters">The identifiers and the containers of the main masters.</param>
    /// <returns>The content masters by identifier. One whose content cannot be read is not among them and stays a master.</returns>
    internal static Dictionary<uint, ContentMaster> Find(PptLoadContext context, IReadOnlyList<(uint MasterId, PersistObject Item)> masters)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(masters);
        var result = new Dictionary<uint, ContentMaster>();
        if (context.RoundTrip is not { } payloads)
        {
            return result;
        }

        var found = new Dictionary<uint, (uint OwnerId, RoundTripRecordSet Records, RecordEntry Layout, PersistObject Item)>();
        var all = new HashSet<uint>();
        var owners = new HashSet<uint>();
        foreach ((uint masterId, PersistObject item) in masters)
        {
            var records = RoundTripRecordSet.Read(item.Reader, item.Record);
            if (!all.Add(masterId))
            {
                continue;
            }

            if (records.ReadUInt32(RecordType.RoundTripOriginalMainMasterId12Atom) is { } original)
            {
                _ = owners.Add(original);
            }
            else if (records.Find(RecordType.RoundTripContentMasterInfo12Atom) is { } layout
                && records.ReadUInt32(RecordType.RoundTripCompositeMasterId12Atom) is { } owner)
            {
                found.Add(masterId, (owner, records, layout, item));
            }
        }

        var counts = new Dictionary<uint, long>();
        foreach ((uint masterId, (uint owner, RoundTripRecordSet records, RecordEntry layout, PersistObject item)) in found)
        {
            if (!owners.Contains(owner))
            {
                continue;
            }

            long count = counts.GetValueOrDefault(owner) + 1;
            counts[owner] = count;
            PptLimits.Require(context.Reporter, LimitIds.MaxLayoutsPerMaster, context.MaxLayoutsPerMaster, count);
            if (ReadLayout(context.Presentation, payloads, records, layout) is { } read)
            {
                result.Add(masterId, new ContentMaster(masterId, owner, layout.Header.Instance, read, item));
            }
        }

        return result;
    }

    /// <summary>Gives a master its layouts, in the order that it had.</summary>
    /// <param name="context">The load.</param>
    /// <param name="owner">The master, which has been read.</param>
    /// <param name="item">Its container.</param>
    /// <param name="contents">The content masters of the file.</param>
    internal static void AddLayouts(PptLoadContext context, PptMaster owner, in PersistObject item, IReadOnlyDictionary<uint, ContentMaster> contents)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(contents);
        if (context.RoundTrip is not { } payloads)
        {
            return;
        }

        // Two masters with one number are a damaged file; the first one has the layouts.
        var records = RoundTripRecordSet.Read(item.Reader, item.Record);
        uint? masterId = records.ReadUInt32(RecordType.RoundTripOriginalMainMasterId12Atom);
        if (masterId is { } known && !context.TryAddOriginalMaster(known))
        {
            masterId = null;
        }

        var layouts = new List<(int Number, SlideLayout Layout, ContentMaster? Content)>();
        foreach (ContentMaster content in contents.Values)
        {
            if (content.OwnerId == masterId)
            {
                layouts.Add((content.Number, content.Layout, content));
            }
        }

        foreach (RecordEntry record in records.FindAll(RecordType.RoundTripContentMasterInfo12Atom))
        {
            PptLimits.Require(context.Reporter, LimitIds.MaxLayoutsPerMaster, context.MaxLayoutsPerMaster, layouts.Count + 1L);
            if (ReadLayout(context.Presentation, payloads, records, record) is { } read)
            {
                PageRecords.Preserve(item.Reader, record, read);
                layouts.Add((record.Header.Instance, read, null));
            }
        }

        // A sort that keeps the order of equal numbers. All layouts are there before the first one gets shapes.
        layouts = [.. layouts.OrderBy(static layout => layout.Number)];
        foreach ((int number, SlideLayout layout, _) in layouts)
        {
            _ = context.Presentation.PageIds.AssignNewId(layout);
            context.Layouts.Attach(owner.Master, layout);
            context.AddRoundTripLayout(masterId, number, layout);
            payloads.Use.Layouts++;
        }

        foreach ((_, SlideLayout layout, ContentMaster? content) in layouts)
        {
            if (content is null)
            {
                context.Layouts.AddHeaderFooterItems(owner.Master, layout);
            }
            else
            {
                ReadContent(context, payloads, owner, content);
            }
        }
    }

    // What the XML of the layout leaves out is in the shapes of the content master.
    private static void ReadContent(PptLoadContext context, RoundTripPayloads payloads, PptMaster owner, ContentMaster content)
    {
        RecordReader reader = content.Item.Reader;
        RecordEntry container = content.Item.Record;
        SlideLayout layout = content.Layout;
        var records = RoundTripRecordSet.Read(reader, container);
        MasterTextStyleSet styles = MainMasterReader.ReadStyles(context, reader, container);
        styles.CompleteTable(context.Text, context.Defaults.Pictures);
        PptColorScheme? scheme = PageRecords.ReadScheme(reader, container) ?? owner.Scheme;
        layout.ThemeOverride ??= RoundTripThemeReader.ReadOverride(payloads, records, context.Presentation);
        if (layout.ThemeOverride is null && layout.ColorMapOverride is null && scheme is not null && !scheme.Equals(owner.Scheme))
        {
            layout.ThemeOverride = ThemeSynthesis.CreateOverride(owner.Master, scheme);
        }

        var sink = new PageShapeSink(
            context, PageKind.Layout, styles, new TextPageContext(context.SlideHeadersFooters, TextPageContext.AnyNumber, context.Now))
        {
            Master = owner.Master,
            RoundTripLayout = layout,
        };
        DrawingResult drawing = context.Drawings.Read(reader, container, layout, sink);
        sink.RestoreLayoutOrder();
        sink.DropInheritedFrames();
        _ = TransitionReader.Read(reader, container, layout, context.Sounds, context.Reporter, owner.TransitionAtom);
        TimingSourceSelector.Apply(context, reader, container, layout, drawing.Shapes, sink.Animated);
        PageRecords.PreserveUnknown(context, reader, container, layout);
        context.AddLayoutTarget(content.MasterId, new PptMasterTarget(new PptMaster(owner.Master, styles) { Scheme = owner.Scheme }, layout, scheme));
    }

    /// <summary>Reads the layout of a <c>RoundTripContentMasterInfo12Atom</c>.</summary>
    /// <param name="presentation">The presentation that gets the layout.</param>
    /// <param name="payloads">Reads the packages.</param>
    /// <param name="records">The records of the content master.</param>
    /// <param name="record">The record.</param>
    /// <returns>The layout without a master, or <see langword="null"/> for a payload that cannot be read.</returns>
    internal static SlideLayout? ReadLayout(Presentation presentation, RoundTripPayloads payloads, RoundTripRecordSet records, RecordEntry record)
    {
        return payloads.Read(record.Offset, "slide layout", () =>
        {
            RoundTripPackage package = payloads.Open(records.GetContent(record));
            if (package.Find(LayoutPart) is not { } part)
            {
                return null;
            }

            SlideLayout? result = null;
            package.ReadPart(part, (options, shapes) => result = ThemePartWiring.ScanThenRead(
                payloads.Context,
                part,
                reader =>
                {
                    // In a damaged file the relationship can lead to another part.
                    if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "sldLayout" || reader.NamespaceURI != PptxNames.PresentationMl)
                    {
                        return null;
                    }

                    var layout = new SlideLayout(presentation);
                    _ = SlideLayoutPartMapper.Read(payloads.Context, reader, layout, part, options);
                    shapes.Complete(layout);
                    return layout;
                },
                out _,
                out _,
                out _));
            return result;
        });
    }
}
