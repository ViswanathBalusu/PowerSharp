// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Xml;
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

/// <summary>The values of a zoom as they were read.</summary>
internal sealed record ZoomReadState
{
    public required string TargetId { get; init; }

    public required ZoomImageKind ImageKind { get; init; }

    public required bool ReturnToParent { get; init; }

    public required bool ShowBackground { get; init; }

    public required TimeSpan TransitionDuration { get; init; }

    public PictureFill? Image { get; init; }

    public Fill? Fill { get; init; }

    public LineProperties? Line { get; init; }

    public EffectProperties? Effects { get; init; }

    public Scene3D? Scene3D { get; init; }

    public Shape3D? Shape3D { get; init; }
}

/// <summary>A zoom that was read: its values, and what the readers of its formatting kept beside them.</summary>
/// <param name="Values">The values.</param>
/// <param name="ImageDetails">The details of the picture.</param>
/// <param name="Format">The details of the formatting.</param>
internal sealed record ZoomRead(ZoomReadState Values, FillReadDetails? ImageDetails, ShapeFormatReadDetails Format);

/// <summary>The properties that every kind of zoom object has (<c>zmPr</c>, [MS-PPTX] section 2.8.3.1).</summary>
/// <param name="ImageKind">What the zoom shows.</param>
/// <param name="ReturnToParent">Whether the show returns.</param>
/// <param name="ShowBackground">Whether the background of the target shows.</param>
/// <param name="TransitionDuration">The duration, or <see langword="null"/> when the element states none.</param>
/// <param name="Image">The picture.</param>
/// <param name="ImageDetails">The details of the picture.</param>
internal readonly record struct ZoomObjectRead(ZoomImageKind ImageKind, bool ReturnToParent, bool ShowBackground, TimeSpan? TransitionDuration, PictureFill? Image, FillReadDetails? ImageDetails);

/// <summary>
/// Maps slide and section zooms (<c>pslz:sldZm</c>, <c>psez:sectionZm</c>; [MS-PPTX] sections 2.2.15 and 5.7 to 5.9) to <see cref="SlideZoomFrame"/> and <see cref="SectionZoomFrame"/> and back
/// (spec 15 sections 4.11 and 5.4, SR-MED-060, SR-MED-061).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The target is found by the slide identifier (<c>sldZmObj@sldId</c>) or the section GUID (<c>sectionZmObj@sectionId</c>). A zoom whose target is not in the presentation is reported
/// with PS1508 and stays an <see cref="UnknownGraphicFrame"/>, because the model always has a target. An absent <c>returnToParent</c> or <c>showBg</c> is true, the default of the schema; an absent
/// <c>transitionDur</c>, with which the show uses the transition of the target, reads as the default of the model and stays absent until the duration is set.
/// </para>
/// <para>
/// <b>Writing.</b> The element is written as it was read, with the changed values patched into it (<see cref="KeptGraphicData{TState}"/>). A new zoom is written in <c>mc:AlternateContent</c> that requires
/// the zoom namespace, with a picture that jumps to the target as its fallback (SR-MED-063). Its identifier is derived from the seed of the presentation and the slide and shape it is on
/// (SR-MED-064), so every save gives the same.
/// </para>
/// </remarks>
internal sealed class ZoomMapping
{
    /// <summary>The namespace of the zoom properties that every kind of zoom shares (<c>p166</c>).</summary>
    internal const string CommonUri = "http://schemas.microsoft.com/office/powerpoint/2016/6/main";

    private const string A = PptxNames.DrawingMl;
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string SlidePrefix = "pslz";
    private const string SectionPrefix = "psez";
    internal const string PropertiesName = "zmPr";
    private const string ExtentName = "ext";

    private static readonly ImmutableArray<(string Unit, decimal Ticks)> s_units =
    [
        ("min", TimeSpan.TicksPerMinute),
        ("ms", TimeSpan.TicksPerMillisecond),
        ("\u00B5s", TimeSpan.TicksPerMicrosecond),
        ("\u03BCs", TimeSpan.TicksPerMicrosecond),
        ("ns", 0.01m),
        ("h", TimeSpan.TicksPerHour),
        ("s", TimeSpan.TicksPerSecond),
    ];

    private readonly IBlipReadHost? _blips;
    private readonly ObjectReadBindings? _bindings;
    private readonly KeptGraphicData<ZoomRead> _kept;
    private IBlipWriteHost? _images;
    private ZoomFallbackGenerator? _fallback;
    private bool _isCanonical;

    /// <summary>Initializes the mapping of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part.</param>
    /// <param name="transforms">The transforms of the part.</param>
    /// <param name="blips">What resolves the images of the part.</param>
    /// <param name="bindings">The presentation that is loaded, or <see langword="null"/> to keep every zoom as it is in the file.</param>
    public ZoomMapping(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, IBlipReadHost? blips, ObjectReadBindings? bindings)
    {
        _kept = new KeptGraphicData<ZoomRead>(nonVisual, transforms);
        _blips = blips;
        _bindings = bindings;
    }

    /// <summary>Gets the namespaces of the zooms, summary zooms included (<see cref="SummaryZoomMapping"/>).</summary>
    public static ImmutableArray<string> Namespaces { get; } = [GraphicDataUriTable.SlideZoomUri, GraphicDataUriTable.SectionZoomUri, GraphicDataUriTable.SummaryZoomUri, CommonUri];

    /// <summary>Registers the readers.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_bindings is null || _blips is null)
        {
            return;
        }

        _ = seams.GraphicData.Register(GraphicDataKind.SlideZoom, Read);
        _ = seams.GraphicData.Register(GraphicDataKind.SectionZoom, Read);
    }

    /// <summary>Registers the writers.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <param name="images">What creates the image relationships of the part.</param>
    /// <param name="isCanonical">Whether the output is hashed, so that a zoom is written alone and its size, which every branch of a block repeats, is not repeated in it.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams, IBlipWriteHost images, bool isCanonical)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ArgumentNullException.ThrowIfNull(images);
        _images = images;
        _isCanonical = isCanonical;
        _fallback = new ZoomFallbackGenerator(images);
        _ = seams.FallbackGenerators.Register(ShapeKind.SlideZoom, _fallback).Register(ShapeKind.SectionZoom, _fallback);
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
    /// <param name="to">The same zoom, or its clone.</param>
    /// <param name="target">The mapping that gets the entry.</param>
    public void CopyPreservation(Shape from, Shape to, ZoomMapping target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
    }

    /// <summary>Reads an <c>ST_UniversalTimeOffset</c> ([MS-PPTX]): a number with an optional unit, milliseconds without one.</summary>
    /// <param name="text">The value.</param>
    /// <param name="value">The time.</param>
    /// <returns><see langword="false"/> for text that is not a time or a time out of range.</returns>
    internal static bool TryParseTimeOffset(string? text, out TimeSpan value)
    {
        value = default;
        ReadOnlySpan<char> number = text.AsSpan().Trim();
        decimal scale = TimeSpan.TicksPerMillisecond;
        foreach ((string unit, decimal ticks) in s_units)
        {
            if (number.EndsWith(unit, StringComparison.Ordinal))
            {
                number = number[..^unit.Length];
                scale = ticks;
                break;
            }
        }

        if (number.IsEmpty
            || !char.IsAsciiDigit(number[0])
            || !decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount)
            || amount > TimeSpan.MaxValue.Ticks / scale)
        {
            return false;
        }

        value = TimeSpan.FromTicks((long)Math.Min(amount * scale, TimeSpan.MaxValue.Ticks));
        return true;
    }

    // ---- reading ----

    private GraphicFrame? Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        var images = new KeptImageReadHost(_blips!);
        GraphicFrame frame = _kept.Read(services, reader, staging, uri, (context, content) => ReadZoom(context, content, images));
        images.RecordFor(frame);
        return frame;
    }

    private (GraphicFrame Frame, ZoomRead State)? ReadZoom(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images)
    {
        // a:graphicData, then sldZm and sldZmObj, or sectionZm and sectionZmObj.
        if (!Enter(reader, static name => name is "sldZm" or "sectionZm") || !Enter(reader, static name => name is "sldZmObj" or "sectionZmObj"))
        {
            return null;
        }

        Presentation presentation = _bindings!.Presentation;
        ZoomFrame frame;
        string targetId;
        if (reader.LocalName == "sldZmObj")
        {
            if (!uint.TryParse(reader.GetAttribute("sldId"), NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out uint id)
                || presentation.Slides.FirstOrDefault(slide => slide.Id == id) is not { } slide)
            {
                reader.Report(DiagnosticDescriptors.ZoomTargetMissing);
                return null;
            }

            frame = new SlideZoomFrame(slide);
            targetId = GetTargetId(frame);
        }
        else
        {
            if (!Guid.TryParse(reader.GetAttribute("sectionId"), out Guid id) || presentation.Sections.FirstOrDefault(section => section.Id == id) is not { } section)
            {
                reader.Report(DiagnosticDescriptors.ZoomTargetMissing);
                return null;
            }

            frame = new SectionZoomFrame(section);
            targetId = GetTargetId(frame);
        }

        if (!Enter(reader, static name => name == PropertiesName))
        {
            return null;
        }

        ShapeFormatReadDetails format = ShapeFormatReadDetails.Empty;
        ZoomObjectRead read = ReadObject(context, reader, images, () => format = ReadProperties(context, reader, () => frame.FrameFormat, images));
        frame.ReturnToParent = read.ReturnToParent;
        frame.ShowBackground = read.ShowBackground;
        frame.ImageKind = read.ImageKind;
        frame.TransitionDuration = read.TransitionDuration ?? frame.TransitionDuration;
        frame.Image = read.Image;
        return (frame, new ZoomRead(Capture(frame, targetId), read.ImageDetails, format));
    }

    /// <summary>Reads the properties of a zoom object; the reader ends at the end of the element.</summary>
    /// <param name="context">The context of the read.</param>
    /// <param name="reader">The reader, on the start tag of <c>zmPr</c>.</param>
    /// <param name="images">What resolves the images.</param>
    /// <param name="readShapeProperties">Reads <c>p166:spPr</c>, on whose start tag the reader is, to its end.</param>
    /// <returns>The properties.</returns>
    internal static ZoomObjectRead ReadObject(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images, Action readShapeProperties)
    {
        var values = new PptxValueReader(context, reader);
        bool returnsToParent = !values.TryReadBoolean("returnToParent", out bool returns) || returns;
        bool showsBackground = !values.TryReadBoolean("showBg", out bool shows) || shows;
        ZoomImageKind kind = reader.GetAttribute("imageType") == "cover" ? ZoomImageKind.Cover : ZoomImageKind.Preview;
        TimeSpan? duration = TryParseTimeOffset(reader.GetAttribute("transitionDur"), out TimeSpan time) ? time : null;
        PictureFill? image = null;
        FillReadDetails? imageDetails = null;
        bool hasShapeProperties = false;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                if (reader.NamespaceURI == CommonUri && reader.LocalName == "blipFill" && imageDetails is null)
                {
                    var details = new FillReadDetails.Builder { Host = images };
                    image = BlipReader.ReadBlipFillCore(context, reader, values, images, details);
                    imageDetails = details.Build();
                }
                else if (reader.NamespaceURI == CommonUri && reader.LocalName == "spPr" && !hasShapeProperties)
                {
                    hasShapeProperties = true;
                    readShapeProperties();
                }
                else
                {
                    _ = reader.ReadRawElement(out _);
                }
            }
        }

        return new ZoomObjectRead(kind, returnsToParent, showsBackground, duration, image, imageDetails);
    }

    // Moves to the first child in a zoom namespace that has the name.
    internal static bool Enter(PptxPartReader reader, Func<string, bool> isWanted)
    {
        if (reader.IsEmptyElement)
        {
            return false;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI is GraphicDataUriTable.SlideZoomUri or GraphicDataUriTable.SectionZoomUri or GraphicDataUriTable.SummaryZoomUri && isWanted(reader.LocalName))
            {
                return true;
            }

            _ = reader.ReadRawElement(out _);
        }

        return false;
    }

    // p166:spPr: the formatting goes to the model; the geometry, and the transform unless the caller reads it, stay in the kept element.
    internal static ShapeFormatReadDetails ReadProperties(PptxReadContext context, PptxPartReader reader, Func<ShapeFormat> format, KeptImageReadHost images, Action? readTransform = null)
    {
        ShapeFormatReadDetails details = ShapeFormatReadDetails.Empty;
        if (reader.IsEmptyElement)
        {
            return details;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (readTransform is not null && reader.NamespaceURI == A && reader.LocalName == "xfrm")
            {
                readTransform();
            }
            else if (FillReader.IsFillChoice(reader) && !details.Has(ShapeFormatParts.Fill))
            {
                FillReadResult read = FillReader.Read(context, reader, images);
                format().Fill = read.Fill;
                details = details with { Fill = read.Details, Parts = details.Parts | ShapeFormatParts.Fill };
            }
            else if (LineReader.IsLine(reader) && !details.Has(ShapeFormatParts.Line))
            {
                (LineProperties line, LineReadDetails lineDetails) = LineReader.Read(context, reader, images);
                format().Line = line;
                details = details with { Line = lineDetails, Parts = details.Parts | ShapeFormatParts.Line };
            }
            else if (EffectDagMapping.IsEffectDag(reader) && !details.Has(ShapeFormatParts.Effects))
            {
                format().Effects = EffectDagMapping.Read(context, reader, images);
                details = details with { Parts = details.Parts | ShapeFormatParts.Effects };
            }
            else if (EffectListReader.IsEffectList(reader) && !details.Has(ShapeFormatParts.Effects))
            {
                (EffectList effects, EffectListReadDetails effectDetails) = EffectListReader.Read(context, reader, images);
                format().Effects = effects;
                details = details with { Effects = effectDetails, Parts = details.Parts | ShapeFormatParts.Effects };
            }
            else if (ThreeDReader.IsScene3D(reader) && !details.Has(ShapeFormatParts.Scene3D))
            {
                (Scene3D scene, ThreeDReadDetails sceneDetails) = ThreeDReader.ReadScene(context, reader, images);
                format().Scene3D = scene;
                details = details with { Scene3D = sceneDetails, Parts = details.Parts | ShapeFormatParts.Scene3D };
            }
            else if (ThreeDReader.IsShape3D(reader) && !details.Has(ShapeFormatParts.Shape3D))
            {
                (Shape3D shape, ThreeDReadDetails shapeDetails) = ThreeDReader.ReadShape(context, reader, images);
                format().Shape3D = shape;
                details = details with { Shape3D = shapeDetails, Parts = details.Parts | ShapeFormatParts.Shape3D };
            }
            else
            {
                _ = reader.ReadRawElement(out _);
            }
        }

        return details;
    }

    // ---- writing ----

    private static ZoomReadState Capture(ZoomFrame frame, string targetId)
    {
        ShapeFormat? format = frame.FormatOrNull;
        return new ZoomReadState
        {
            TargetId = targetId,
            ImageKind = frame.ImageKind,
            ReturnToParent = frame.ReturnToParent,
            ShowBackground = frame.ShowBackground,
            TransitionDuration = frame.TransitionDuration,
            Image = frame.Image,
            Fill = format?.Fill,
            Line = format?.Line,
            Effects = format?.Effects,
            Scene3D = format?.Scene3D,
            Shape3D = format?.Shape3D,
        };
    }

    private static string GetTargetId(ZoomFrame frame)
    {
        return frame switch
        {
            SlideZoomFrame slide => slide.Target.Id.ToString(CultureInfo.InvariantCulture),
            SectionZoomFrame section => FormatId(section.Target.Id),
            _ => throw new InvalidOperationException("The zoom " + frame.DiagnosticName + " has no single target."),
        };
    }

    /// <summary>Formats an identifier as <c>s:ST_Guid</c>.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The text.</returns>
    internal static string FormatId(Guid id)
    {
        return id.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant();
    }

    private bool WriteGraphicData(ShapeWriteServices services, Shape shape)
    {
        if (shape is not ZoomFrame zoom)
        {
            return false;
        }

        ZoomReadState values = Capture(zoom, GetTargetId(zoom));
        if (!_kept.TryGet(shape, out PreservedPayload? payload, out ZoomRead? read))
        {
            XElement created = Create(services, zoom);
            Patch(services, created, zoom, values, read: null);
            GraphicDataXml.Write(services, created);
            return true;
        }

        Size2D? size = _isCanonical ? null : zoom.DeclaredTransform?.Extent;
        bool isResized = size is not null && services.State.Transforms is { } transforms && transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? entry) && entry.ReadTransform?.Extent != size;
        if (values == read.Values && !isResized)
        {
            return services.Emitter.WritePayload(services.Writer.Writer, payload);
        }

        XElement element = GraphicDataXml.Load(services, payload);
        Patch(services, element, zoom, values, read);
        if (isResized)
        {
            SetSize(element, size!.Value);
        }

        GraphicDataXml.Write(services, element);
        return true;
    }

    private void Patch(ShapeWriteServices services, XElement data, ZoomFrame zoom, ZoomReadState values, ZoomRead? read)
    {
        ZoomReadState? before = read?.Values;
        XElement properties = data.Descendants().First(static element => element.Name.LocalName == PropertiesName && Namespaces.Contains(element.Name.NamespaceName));
        if (before?.TargetId != values.TargetId)
        {
            XElement target = properties.Parent!;
            if (zoom is SlideZoomFrame slide)
            {
                target.SetAttributeValue("sldId", values.TargetId);
                target.SetAttributeValue("cId", slide.Target.CreationId?.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                target.SetAttributeValue("sectionId", values.TargetId);
            }
        }

        IBlipWriteHost images = KeptImageWriteHost.For(_images!, zoom);
        PatchObject(services, properties, values, before, images, read?.ImageDetails);
        PatchFormat(services, properties, values, before, images, read?.Format ?? ShapeFormatReadDetails.Empty);
    }

    /// <summary>Patches the changed formatting of a zoom object into its <c>spPr</c>.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="properties">The <c>zmPr</c> element.</param>
    /// <param name="values">The values.</param>
    /// <param name="before">The values as read, or <see langword="null"/> for a new object.</param>
    /// <param name="images">The images of the part.</param>
    /// <param name="details">What the read kept beside the formatting.</param>
    internal static void PatchFormat(ShapeWriteServices services, XElement properties, ZoomReadState values, ZoomReadState? before, IBlipWriteHost images, ShapeFormatReadDetails details)
    {
        if (!Equals(before?.Fill, values.Fill))
        {
            Replace("solidFill", ns => FillWriter.RegisterNamespaces(ns, values.Fill, details.Fill), writer => FillWriter.Write(writer, values.Fill, images, details.Fill));
        }

        if (!Equals(before?.Line, values.Line))
        {
            Replace("ln", ns => LineWriter.RegisterNamespaces(ns, values.Line, details.Line), writer => LineWriter.Write(writer, values.Line, details.Line, blipHost: images));
        }

        if (!Equals(before?.Effects, values.Effects))
        {
            if (values.Effects is EffectDag dag)
            {
                Replace("effectDag", ns => EffectDagMapping.RegisterNamespaces(ns, dag.Root), writer => EffectDagMapping.Write(writer, dag, images));
            }
            else
            {
                var list = values.Effects as EffectList;
                Replace("effectLst", ns => EffectListWriter.RegisterNamespaces(ns, list, details.Effects), writer => EffectListWriter.Write(writer, list, images, details.Effects));
            }
        }

        if (!Equals(before?.Scene3D, values.Scene3D))
        {
            Replace("scene3d", ThreeDWriter.RegisterNamespaces, writer => ThreeDWriter.WriteScene(writer, values.Scene3D, details.Scene3D, blipHost: images));
        }

        if (!Equals(before?.Shape3D, values.Shape3D))
        {
            Replace("sp3d", ThreeDWriter.RegisterNamespaces, writer => ThreeDWriter.WriteShape(writer, values.Shape3D, details.Shape3D, blipHost: images));
        }

        void Replace(string name, Action<NamespaceOrder> register, Func<PptxXmlWriter, bool> write)
        {
            GraphicDataXml.ReplaceProperty(GetOrAdd(properties, "spPr", isFirst: false), name, GraphicDataXml.Render(services.Writer, register, writer => _ = write(writer)));
        }
    }

    /// <summary>Patches the changed properties of a zoom object into its element.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="properties">The <c>zmPr</c> element.</param>
    /// <param name="values">The values.</param>
    /// <param name="before">The values as read, or <see langword="null"/> for a new object.</param>
    /// <param name="images">The images of the part.</param>
    /// <param name="imageDetails">What the read kept beside the picture.</param>
    internal static void PatchObject(ShapeWriteServices services, XElement properties, ZoomReadState values, ZoomReadState? before, IBlipWriteHost images, FillReadDetails? imageDetails)
    {
        if (before?.ReturnToParent != values.ReturnToParent)
        {
            properties.SetAttributeValue("returnToParent", values.ReturnToParent ? "1" : "0");
        }

        if (before is null ? values.ImageKind != ZoomImageKind.Preview : before.ImageKind != values.ImageKind)
        {
            properties.SetAttributeValue("imageType", values.ImageKind == ZoomImageKind.Cover ? "cover" : "preview");
        }

        if (before?.TransitionDuration != values.TransitionDuration)
        {
            properties.SetAttributeValue("transitionDur", (values.TransitionDuration.Ticks / (decimal)TimeSpan.TicksPerMillisecond).ToString("0.####", CultureInfo.InvariantCulture));
        }

        if (before is null ? !values.ShowBackground : before.ShowBackground != values.ShowBackground)
        {
            properties.SetAttributeValue("showBg", values.ShowBackground ? "1" : "0");
        }

        if (before is null || !Equals(before.Image, values.Image))
        {
            GraphicDataXml.SetPictureFill(services.Writer, GetOrAdd(properties, "blipFill", isFirst: true), values.Image, images, imageDetails);
        }
    }

    // blipFill and spPr are the first and the second child of the zoom properties; both are required.
    internal static XElement GetOrAdd(XElement properties, string name, bool isFirst)
    {
        var full = XName.Get(name, CommonUri);
        if (properties.Element(full) is { } existing)
        {
            return existing;
        }

        var created = new XElement(full, new XAttribute(XNamespace.Xmlns + "p166", CommonUri));
        if (isFirst)
        {
            properties.AddFirst(created);
        }
        else
        {
            (properties.Element(XName.Get("blipFill", CommonUri)) ?? GetOrAdd(properties, "blipFill", isFirst: true)).AddAfterSelf(created);
        }

        return created;
    }

    // The size inside the zoom is that of the frame, as PowerPoint writes it.
    private static void SetSize(XElement data, Size2D size)
    {
        XElement? extent = data.Descendants(XName.Get("spPr", CommonUri)).FirstOrDefault()?.Element(XName.Get("xfrm", A))?.Element(XName.Get(ExtentName, A));
        extent?.SetAttributeValue("cx", size.Width.Emu.ToString(CultureInfo.InvariantCulture));
        extent?.SetAttributeValue("cy", size.Height.Emu.ToString(CultureInfo.InvariantCulture));
    }

    private static XElement Create(ShapeWriteServices services, ZoomFrame zoom)
    {
        bool isSlide = zoom is SlideZoomFrame;
        string uri = isSlide ? GraphicDataUriTable.SlideZoomUri : GraphicDataUriTable.SectionZoomUri;
        Size2D size = zoom.DeclaredTransform?.Extent ?? default;
        XNamespace a = A;
        XNamespace z = uri;
        XNamespace common = CommonUri;
        var data = new XElement(
            a + "graphicData",
            new XAttribute(XNamespace.Xmlns + "a", A),
            new XAttribute("uri", uri),
            new XElement(
                z + (isSlide ? "sldZm" : "sectionZm"),
                new XAttribute(XNamespace.Xmlns + (isSlide ? SlidePrefix : SectionPrefix), uri),
                new XElement(
                    z + (isSlide ? "sldZmObj" : "sectionZmObj"),
                    new XElement(
                        z + PropertiesName,
                        new XAttribute("id", FormatId(CreateId(zoom, null))),
                        new XElement(common + "blipFill", new XAttribute(XNamespace.Xmlns + "p166", CommonUri)),
                        new XElement(
                            common + "spPr",
                            new XAttribute(XNamespace.Xmlns + "p166", CommonUri),
                            new XElement(a + "xfrm", new XElement(a + "off", new XAttribute("x", "0"), new XAttribute("y", "0")), new XElement(a + ExtentName)),
                            new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst")))))));
        SetSize(data, size);
        return data;
    }

    /// <summary>
    /// Gives a version 8 GUID from the seed of the presentation, the page, the shape and, for an item of a summary zoom, its section (SR-MED-064). It does not count, so a save changes nothing in the model.
    /// </summary>
    /// <param name="zoom">The frame.</param>
    /// <param name="section">The section of the item, or <see langword="null"/> for a zoom with one target.</param>
    /// <returns>The identifier.</returns>
    internal static Guid CreateId(GraphicFrame zoom, Guid? section)
    {
        Span<byte> input = stackalloc byte[16 + 4 + 4 + 4 + (section is null ? 0 : 16)];
        _ = (zoom.Presentation?.Ids.Seed ?? Guid.Empty).TryWriteBytes(input, bigEndian: true, out _);
        "zoom"u8.CopyTo(input[16..]);
        BinaryPrimitives.WriteUInt32BigEndian(input[20..], (zoom.Tree?.Parent as Slide)?.Id ?? 0);
        BinaryPrimitives.WriteUInt32BigEndian(input[24..], zoom.Id);
        _ = section?.TryWriteBytes(input[28..], bigEndian: true, out _);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(input, hash);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }

    // SR-MED-063: a zoom that was not read, in a block of its own.
    private bool WriteNew(ShapeWriteServices services, Shape shape)
    {
        if (_isCanonical || shape is not ZoomFrame zoom || shape.AlternateContent is not null || _kept.TryGet(shape, out _, out _))
        {
            return false;
        }

        bool isSlide = zoom is SlideZoomFrame;
        WriteBlock(services, zoom, isSlide ? SlidePrefix : SectionPrefix, isSlide ? GraphicDataUriTable.SlideZoomUri : GraphicDataUriTable.SectionZoomUri, _fallback!);
        return true;
    }

    /// <summary>Writes a frame that was not read in <c>mc:AlternateContent</c> with its fallback (SR-MED-063).</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="zoom">The frame.</param>
    /// <param name="prefix">The prefix of the zoom namespace.</param>
    /// <param name="uri">The zoom namespace.</param>
    /// <param name="fallback">What writes the fallback.</param>
    internal static void WriteBlock(ShapeWriteServices services, GraphicFrame zoom, string prefix, string uri, ZoomFallbackGenerator fallback)
    {
        XmlWriter xml = services.Writer.Writer;
        xml.WriteStartElement("mc", "AlternateContent", MceUri);
        xml.WriteStartElement("mc", "Choice", MceUri);
        xml.WriteAttributeString("xmlns", prefix, XNamespace.Xmlns.NamespaceName, uri);
        xml.WriteAttributeString("Requires", prefix);
        ShapeTreeWriter.WriteGraphicFrame(services, zoom);
        xml.WriteEndElement();
        xml.WriteStartElement("mc", "Fallback", MceUri);
        _ = fallback.WriteFallback(services, zoom);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
