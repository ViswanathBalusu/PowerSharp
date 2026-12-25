// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>One item of a summary zoom as it was read.</summary>
/// <param name="Item">The item.</param>
/// <param name="Index">The position of its element among the <c>summaryZmObj</c> elements.</param>
/// <param name="Values">The section and the zoom properties.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Bounds">The place in the frame.</param>
/// <param name="ImageDetails">The details of the picture.</param>
/// <param name="Format">What the read kept beside the formatting.</param>
internal sealed record SummaryZoomItemRead(SummaryZoomItem Item, int Index, ZoomReadState Values, string? Title, string? Description, Rect2D Bounds, FillReadDetails? ImageDetails, ShapeFormatReadDetails Format);

/// <summary>A summary zoom that was read.</summary>
/// <param name="Layout">The layout.</param>
/// <param name="Items">The items whose section is in the presentation.</param>
internal sealed record SummaryZoomRead(SummaryZoomLayout Layout, ImmutableArray<SummaryZoomItemRead> Items);

/// <summary>Maps summary zooms (<c>psuz:summaryZm</c>, [MS-PPTX] sections 2.11 and 5.10) to <see cref="SummaryZoomFrame"/> and back (spec 15 SR-MED-062).</summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> An item whose section is not in the presentation is reported with PS1508 and stays in the kept element, where every save writes it back; a summary zoom without any item that has its section
/// stays an <see cref="UnknownGraphicFrame"/>. The bounds of an item are the <c>a:xfrm</c> of its shape properties.
/// </para>
/// <para>
/// <b>Writing.</b> The changed values are patched into the element as it was read, so extensions and what the model does not hold stay (<see cref="KeptGraphicData{TState}"/>); that includes the offset and
/// scale factors of an item, which [MS-PPTX] states against a default layout that it does not define. A new summary zoom is written in <c>mc:AlternateContent</c> with a group as its fallback
/// (<see cref="ZoomFallbackGenerator"/>).
/// </para>
/// </remarks>
internal sealed class SummaryZoomMapping
{
    private const string Uri = GraphicDataUriTable.SummaryZoomUri;
    private const string Prefix = "psuz";
    private const string A = PptxNames.DrawingMl;
    private const string GridName = "gridLayout";
    private const string FixedName = "fixedLayout";

    private static readonly XName s_object = XName.Get("summaryZmObj", Uri);

    private readonly IBlipReadHost? _blips;
    private readonly ObjectReadBindings? _bindings;
    private readonly KeptGraphicData<SummaryZoomRead> _kept;
    private IBlipWriteHost? _images;
    private ZoomFallbackGenerator? _fallback;
    private bool _isCanonical;

    /// <summary>Initializes the mapping of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part.</param>
    /// <param name="transforms">The transforms of the part.</param>
    /// <param name="blips">What resolves the images of the part.</param>
    /// <param name="bindings">The presentation that is loaded, or <see langword="null"/> to keep every zoom as it is in the file.</param>
    public SummaryZoomMapping(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, IBlipReadHost? blips, ObjectReadBindings? bindings)
    {
        _kept = new KeptGraphicData<SummaryZoomRead>(nonVisual, transforms);
        _blips = blips;
        _bindings = bindings;
    }

    /// <summary>Registers the reader.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_bindings is not null && _blips is not null)
        {
            _ = seams.GraphicData.Register(GraphicDataKind.SummaryZoom, Read);
        }
    }

    /// <summary>Registers the writers.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <param name="images">What creates the image relationships of the part.</param>
    /// <param name="isCanonical">Whether the output is hashed, so that a zoom is written without its fallback.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams, IBlipWriteHost images, bool isCanonical)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ArgumentNullException.ThrowIfNull(images);
        _images = images;
        _isCanonical = isCanonical;
        _fallback = new ZoomFallbackGenerator(images);
        _ = seams.FallbackGenerators.Register(ShapeKind.SummaryZoom, _fallback);
        ShapeChildWriter? data = seams.GraphicData;
        seams.GraphicData = data is null ? WriteGraphicData : (services, shape) => data(services, shape) || WriteGraphicData(services, shape);
        ShapeChildWriter? element = seams.Element;
        seams.Element = element is null ? WriteNew : (services, shape) => element(services, shape) || WriteNew(services, shape);
    }

    /// <summary>Completes the zooms of a page after its part was read.</summary>
    public void CompleteFrames()
    {
        _kept.CompleteFrames();
    }

    /// <summary>Plans what was kept for the zooms of a tree.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The shape tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        _kept.Plan(emitter, tree);
    }

    /// <summary>Copies what was kept for a zoom.</summary>
    /// <param name="from">The zoom that was read.</param>
    /// <param name="to">The same zoom, or its clone, whose items are copies in the same order.</param>
    /// <param name="target">The mapping that gets the entry.</param>
    public void CopyPreservation(Shape from, Shape to, SummaryZoomMapping target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
    }

    // ---- reading ----

    private GraphicFrame? Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        var images = new KeptImageReadHost(_blips!);
        GraphicFrame frame = _kept.Read(services, reader, staging, uri, (context, content) => ReadSummary(context, content, images));
        images.RecordFor(frame);
        return frame;
    }

    private (GraphicFrame Frame, SummaryZoomRead State)? ReadSummary(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images)
    {
        if (!ZoomMapping.Enter(reader, static name => name == "summaryZm"))
        {
            return null;
        }

        var frame = new SummaryZoomFrame();
        ImmutableArray<SummaryZoomItemRead>.Builder items = ImmutableArray.CreateBuilder<SummaryZoomItemRead>();
        int index = 0;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (reader.NamespaceURI == Uri && reader.LocalName == s_object.LocalName)
                {
                    if (ReadItem(context, reader, images, index++) is { } item)
                    {
                        items.Add(item);
                        frame.AttachForRead(item.Item);
                    }

                    continue;
                }

                if (reader.NamespaceURI == Uri && reader.LocalName == FixedName)
                {
                    frame.Layout = SummaryZoomLayout.Fixed;
                }

                _ = reader.ReadRawElement(out _);
            }
        }

        return items.Count == 0 ? null : (frame, new SummaryZoomRead(frame.Layout, items.ToImmutable()));
    }

    // Ends at the end of the element.
    private SummaryZoomItemRead? ReadItem(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images, int index)
    {
        if (!Guid.TryParse(reader.GetAttribute("sectionId"), out Guid id) || _bindings!.Presentation.Sections.FirstOrDefault(section => section.Id == id) is not { } section)
        {
            reader.Report(DiagnosticDescriptors.ZoomTargetMissing);
            _ = reader.ReadRawElement(out _);
            return null;
        }

        var item = new SummaryZoomItem(section) { Title = ReadText(reader, "title"), Description = ReadText(reader, "descr"), ReturnToParent = true };
        FillReadDetails? imageDetails = null;
        ShapeFormatReadDetails format = ShapeFormatReadDetails.Empty;
        bool isRead = false;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (isRead || reader.NamespaceURI != Uri || reader.LocalName != ZoomMapping.PropertiesName)
                {
                    _ = reader.ReadRawElement(out _);
                    continue;
                }

                isRead = true;
                ZoomObjectRead read = ZoomMapping.ReadObject(context, reader, images, () => format = ZoomMapping.ReadProperties(context, reader, () => item.FrameFormat, images, () => ReadBounds(context, reader, item)));
                item.ReturnToParent = read.ReturnToParent;
                item.ShowBackground = read.ShowBackground;
                item.ImageKind = read.ImageKind;
                item.TransitionDuration = read.TransitionDuration ?? item.TransitionDuration;
                item.Image = read.Image;
                imageDetails = read.ImageDetails;
            }
        }

        return new SummaryZoomItemRead(item, index, Capture(item), item.Title, item.Description, item.Bounds, imageDetails, format);
    }

    private static string? ReadText(PptxPartReader reader, string attribute)
    {
        return reader.GetAttribute(attribute) is { Length: > 0 } text ? OoxmlValues.DecodeXstring(text).Value : null;
    }

    // The reader is on a:xfrm.
    private static void ReadBounds(PptxReadContext context, PptxPartReader reader, SummaryZoomItem item)
    {
        DeclaredTransform transform = TransformReader.ReadTransform(context, reader).Transform;
        item.Bounds = new Rect2D(transform.Offset ?? default, transform.Extent ?? default);
    }
    // ---- writing ----

    private static ZoomReadState Capture(SummaryZoomItem item)
    {
        ShapeFormat? format = item.FormatOrNull;
        return new ZoomReadState
        {
            Fill = format?.Fill,
            Line = format?.Line,
            Effects = format?.Effects,
            Scene3D = format?.Scene3D,
            Shape3D = format?.Shape3D,
            TargetId = ZoomMapping.FormatId(item.Target.Id),
            ImageKind = item.ImageKind,
            ReturnToParent = item.ReturnToParent,
            ShowBackground = item.ShowBackground,
            TransitionDuration = item.TransitionDuration,
            Image = item.Image,
        };
    }

    private static bool IsUnchanged(SummaryZoomItem item, SummaryZoomItemRead read)
    {
        return item.Title == read.Title && item.Description == read.Description && item.Bounds == read.Bounds && Capture(item) == read.Values;
    }

    private bool WriteGraphicData(ShapeWriteServices services, Shape shape)
    {
        if (shape is not SummaryZoomFrame zoom)
        {
            return false;
        }

        if (!_kept.TryGet(shape, out PreservedPayload? payload, out SummaryZoomRead? read))
        {
            XElement created = Create();
            Patch(services, created, zoom, read: null);
            GraphicDataXml.Write(services, created);
            return true;
        }

        if (zoom.Layout == read.Layout && zoom.Items.Count == read.Items.Length && zoom.Items.Zip(read.Items).All(static pair => IsUnchanged(pair.First, pair.Second)))
        {
            return services.Emitter.WritePayload(services.Writer.Writer, payload);
        }

        XElement element = GraphicDataXml.Load(services, payload);
        Patch(services, element, zoom, read);
        GraphicDataXml.Write(services, element);
        return true;
    }

    private void Patch(ShapeWriteServices services, XElement data, SummaryZoomFrame zoom, SummaryZoomRead? read)
    {
        XElement summary = data.Element(XName.Get("summaryZm", Uri))!;
        if (read is null || read.Layout != zoom.Layout)
        {
            var layout = new XElement(XName.Get(zoom.Layout == SummaryZoomLayout.Fixed ? FixedName : GridName, Uri));
            if (summary.Elements().FirstOrDefault(static element => element.Name.NamespaceName == Uri && element.Name.LocalName is GridName or FixedName) is { } before)
            {
                before.ReplaceWith(layout);
            }
            else if (summary.Elements(s_object).LastOrDefault() is { } last)
            {
                last.AddAfterSelf(layout);
            }
            else
            {
                summary.AddFirst(layout);
            }
        }

        XElement[] elements = [.. summary.Elements(s_object)];
        SummaryZoomItemRead?[] sources = FindSources(zoom, read);
        var written = new XElement[zoom.Items.Count];
        for (int i = 0; i < written.Length; i++)
        {
            SummaryZoomItem item = zoom.Items[i];
            written[i] = sources[i] is { } source ? elements[source.Index] : CreateItem(zoom, item);
            if (sources[i] is null || !IsUnchanged(item, sources[i]!))
            {
                PatchItem(services, written[i], zoom, item, sources[i]);
            }
        }

        // The items that the model does not hold stay in front, because their sections are not known here.
        if (read is null || !sources.Select(static source => source?.Index).SequenceEqual(read.Items.Select(static item => (int?)item.Index)))
        {
            foreach (SummaryZoomItemRead item in read?.Items ?? [])
            {
                elements[item.Index].Remove();
            }

            if (summary.Elements(s_object).LastOrDefault() is { } kept)
            {
                kept.AddAfterSelf(written);
            }
            else
            {
                summary.AddFirst(written);
            }
        }
    }

    // The element that each item was read from; a clone has copies of the items, which are found by their place or their section.
    private static SummaryZoomItemRead?[] FindSources(SummaryZoomFrame zoom, SummaryZoomRead? read)
    {
        var sources = new SummaryZoomItemRead?[zoom.Items.Count];
        if (read is null)
        {
            return sources;
        }

        var free = read.Items.ToList();
        Take(static (item, _, candidate) => ReferenceEquals(candidate.Item, item));
        Take(static (item, _, candidate) => candidate.Values.TargetId == ZoomMapping.FormatId(item.Target.Id));
        return sources;

        void Take(Func<SummaryZoomItem, int, SummaryZoomItemRead, bool> matches)
        {
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] is null && free.Find(candidate => matches(zoom.Items[i], i, candidate)) is { } found)
                {
                    sources[i] = found;
                    _ = free.Remove(found);
                }
            }
        }
    }

    private void PatchItem(ShapeWriteServices services, XElement element, SummaryZoomFrame zoom, SummaryZoomItem item, SummaryZoomItemRead? read)
    {
        ZoomReadState values = Capture(item);
        if (read?.Values.TargetId != values.TargetId)
        {
            element.SetAttributeValue("sectionId", values.TargetId);
        }

        if (read?.Title != item.Title)
        {
            element.SetAttributeValue("title", item.Title is null ? null : OoxmlValues.EncodeXstring(item.Title));
        }

        if (read?.Description != item.Description)
        {
            element.SetAttributeValue("descr", item.Description is null ? null : OoxmlValues.EncodeXstring(item.Description));
        }

        var name = XName.Get(ZoomMapping.PropertiesName, Uri);
        if (element.Element(name) is not { } properties)
        {
            properties = new XElement(name, new XAttribute("id", ZoomMapping.FormatId(ZoomMapping.CreateId(zoom, item.Target.Id))));
            element.AddFirst(properties);
        }

        ZoomMapping.PatchObject(services, properties, values, read?.Values, KeptImageWriteHost.For(_images!, zoom), read?.ImageDetails);
        XElement shape = ZoomMapping.GetOrAdd(properties, "spPr", isFirst: false);
        if (read is null || read.Bounds != item.Bounds)
        {
            var transformName = XName.Get("xfrm", A);
            if (shape.Element(transformName) is not { } transform)
            {
                transform = new XElement(transformName);
                shape.AddFirst(transform);
            }

            SetPair(transform, "ext", "cx", item.Bounds.Width, "cy", item.Bounds.Height);
            SetPair(transform, "off", "x", item.Bounds.X, "y", item.Bounds.Y);
        }

        if (read is null)
        {
            shape.Add(new XElement(XName.Get("prstGeom", A), new XAttribute("prst", "rect"), new XElement(XName.Get("avLst", A))));
        }

        ZoomMapping.PatchFormat(services, properties, values, read?.Values, KeptImageWriteHost.For(_images!, zoom), read?.Format ?? ShapeFormatReadDetails.Empty);
    }

    private static void SetPair(XElement transform, string child, string first, Primitives.Length firstValue, string second, Primitives.Length secondValue)
    {
        var name = XName.Get(child, A);
        if (transform.Element(name) is not { } element)
        {
            element = new XElement(name);
            transform.AddFirst(element);
        }

        element.SetAttributeValue(first, firstValue.Emu.ToString(CultureInfo.InvariantCulture));
        element.SetAttributeValue(second, secondValue.Emu.ToString(CultureInfo.InvariantCulture));
    }

    private static XElement CreateItem(SummaryZoomFrame zoom, SummaryZoomItem item)
    {
        return new XElement(s_object, new XElement(XName.Get(ZoomMapping.PropertiesName, Uri), new XAttribute("id", ZoomMapping.FormatId(ZoomMapping.CreateId(zoom, item.Target.Id)))));
    }

    private static XElement Create()
    {
        return new XElement(
            XName.Get("graphicData", A),
            new XAttribute(XNamespace.Xmlns + "a", A),
            new XAttribute("uri", Uri),
            new XElement(XName.Get("summaryZm", Uri), new XAttribute(XNamespace.Xmlns + Prefix, Uri)));
    }

    private bool WriteNew(ShapeWriteServices services, Shape shape)
    {
        if (_isCanonical || shape is not SummaryZoomFrame zoom || shape.AlternateContent is not null || _kept.TryGet(shape, out _, out _))
        {
            return false;
        }

        ZoomMapping.WriteBlock(services, zoom, Prefix, Uri, _fallback!);
        return true;
    }
}
