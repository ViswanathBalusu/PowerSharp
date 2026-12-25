// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Media;

/// <summary>A 3D model that was read.</summary>
/// <param name="View">The view.</param>
/// <param name="Poster">The poster.</param>
/// <param name="PosterDetails">The details of the poster.</param>
internal sealed record Model3DRead(Model3DView View, PictureFill? Poster, FillReadDetails? PosterDetails);

/// <summary>Maps 3D models (<c>am3d:model3d</c>, [MS-ODRAWXML] sections 2.31 and 5.29) to <see cref="Model3DFrame"/> and back (spec 15 SR-MED-080, SR-MED-081).</summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The model part is not opened before <see cref="Model3DFrame.Model"/> or <see cref="Model3DFrame.Info"/> is asked for. A frame whose model is linked, or whose part is missing (PS1510), stays an
/// <see cref="UnknownGraphicFrame"/>.
/// </para>
/// <para>
/// <b>Writing.</b> Changed values are patched into the element as it was read (<see cref="KeptGraphicData{TState}"/>); lights, viewport, extensions and everything else stay. The fallback picture is written again
/// when the poster changed; with another view and the same poster it no longer shows the model as it is now, so it stays and the save reports PS0905.
/// </para>
/// </remarks>
internal sealed class Model3DMapping : IFallbackGenerator
{
    private const string Am3d = GraphicDataUriTable.Model3DUri;
    private const string A = PptxNames.DrawingMl;
    private const string RootName = "model3d";
    private const string CameraName = "camera";
    private const string TransformName = "trans";
    private const string RasterName = "raster";
    private const string PerspectiveName = "perspective";
    private const string OrthographicName = "orthographic";
    private const string PositionName = "pos";
    private const string LookAtName = "lookAt";
    private const string RotationName = "rot";
    private const string ShapePropertiesName = "spPr";
    private const string BlipName = "blip";
    private const string ViewportName = "objViewport";

    private const string Prefix = "am3d";
    private const string Mce = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string ModelContentType = "model/gltf-binary";
    private const string ModelRelationshipType = "http://schemas.microsoft.com/office/2017/06/relationships/model3d";
    private const string ModelStem = "/ppt/media/model3d";

    // The denominator that PowerPoint writes in every ratio.
    private const long Denominator = 1_000_000;

    private static readonly ImmutableArray<string> s_order = [ShapePropertiesName, CameraName, TransformName, "attrSrcUrl", RasterName, "extLst", ViewportName, "winViewport", "ambientLight"];
    private static readonly ImmutableArray<string> s_transformOrder = ["meterPerModelUnit", "preTrans", "scale", RotationName, "postTrans", "extLst"];
    private static readonly ImmutableArray<string> s_cameraOrder = [PositionName, "up", LookAtName, OrthographicName, PerspectiveName, "extLst"];
    private static readonly ImmutableArray<string> s_scaleOrder = ["sx", "sy", "sz"];
    private static readonly Model3DView s_default = new(default, default, default, null, default, Scale3D.Identity, default, default, 1);

    private readonly IBlipReadHost? _blips;
    private readonly ObjectReadBindings? _bindings;
    private readonly KeptGraphicData<Model3DRead> _kept;
    private IBlipWriteHost? _images;
    private ClonedParts? _parts;
    private bool _isCanonical;

    /// <summary>Initializes the mapping of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part.</param>
    /// <param name="transforms">The transforms of the part.</param>
    /// <param name="blips">What resolves the images of the part.</param>
    /// <param name="bindings">The parts of the package, or <see langword="null"/> to keep every model as it is in the file.</param>
    public Model3DMapping(NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms, IBlipReadHost? blips, ObjectReadBindings? bindings)
    {
        _kept = new KeptGraphicData<Model3DRead>(nonVisual, transforms);
        _blips = blips;
        _bindings = bindings;
    }

    /// <summary>Gets the namespaces that the mapping reads.</summary>
    public static ImmutableArray<string> Namespaces { get; } = [Am3d];

    /// <summary>Registers the reader.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (_bindings is not null && _blips is not null)
        {
            _ = seams.GraphicData.Register(GraphicDataKind.Model3D, Read);
        }
    }

    /// <summary>Registers the writers.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <param name="images">What creates the image relationships of the part.</param>
    /// <param name="isCanonical">Whether the output is hashed, so that the size, which every branch of a block repeats, is not repeated in it.</param>
    /// <param name="parts">The parts of the save, which get the parts of new and replaced models, or <see langword="null"/>.</param>
    public void RegisterWriter(ShapeTreeWriteSeams seams, IBlipWriteHost images, bool isCanonical, ClonedParts? parts)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ArgumentNullException.ThrowIfNull(images);
        _images = images;
        _isCanonical = isCanonical;
        _parts = parts;
        ShapeChildWriter? element = seams.Element;
        seams.Element = element is null ? WriteNew : (services, shape) => element(services, shape) || WriteNew(services, shape);
        _ = seams.FallbackGenerators.Register(ShapeKind.Model3D, this);
        ShapeChildWriter? data = seams.GraphicData;
        seams.GraphicData = data is null ? WriteGraphicData : (services, shape) => data(services, shape) || WriteGraphicData(services, shape);
    }

    /// <summary>Completes the frames of a page after its part was read.</summary>
    public void CompleteFrames()
    {
        _kept.CompleteFrames();
    }

    /// <summary>Plans what was kept for the models of a tree.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The shape tree.</param>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        _kept.Plan(emitter, tree);
    }

    /// <summary>Copies what was kept for a model.</summary>
    /// <param name="from">The frame that was read.</param>
    /// <param name="to">The same frame, or its clone.</param>
    /// <param name="target">The mapping that gets the entry.</param>
    public void CopyPreservation(Shape from, Shape to, Model3DMapping target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _kept.Copy(from, to, target._kept);
    }

    /// <summary>Gets the element that was kept for a model, whose relationships an import takes along.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The element, or <see langword="null"/> for a frame that was not read here.</returns>
    public PreservedPayload? GetKept(Shape frame)
    {
        return _kept.TryGet(frame, out PreservedPayload? payload, out _) ? payload : null;
    }

    /// <inheritdoc/>
    public bool WriteFallback(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (shape is not Model3DFrame frame || !_kept.TryGet(frame, out _, out Model3DRead? read) || Equals(read.Poster, frame.Poster))
        {
            return false;
        }

        new ZoomFallbackGenerator(_images!).WritePicture(services, frame, frame.Poster, target: null, format: null);
        return true;
    }

    // ---- new models ----

    // A frame that was not read gets a block of its own, with the poster as the fallback (FR-MED-206).
    private bool WriteNew(ShapeWriteServices services, Shape shape)
    {
        if (_isCanonical || shape is not Model3DFrame frame || shape.AlternateContent is not null || _kept.TryGet(shape, out _, out _))
        {
            return false;
        }

        XmlWriter xml = services.Writer.Writer;
        xml.WriteStartElement("mc", "AlternateContent", Mce);
        xml.WriteStartElement("mc", "Choice", Mce);
        xml.WriteAttributeString("xmlns", Prefix, XNamespace.Xmlns.NamespaceName, Am3d);
        xml.WriteAttributeString("Requires", Prefix);
        ShapeTreeWriter.WriteGraphicFrame(services, frame);
        xml.WriteEndElement();
        xml.WriteStartElement("mc", "Fallback", Mce);
        new ZoomFallbackGenerator(_images!).WritePicture(services, frame, frame.Poster, target: null, format: null);
        xml.WriteEndElement();
        xml.WriteEndElement();
        return true;
    }

    private XElement Create(ShapeWriteServices services, Model3DFrame frame)
    {
        XNamespace a = A;
        XNamespace am3d = Am3d;
        Size2D size = frame.DeclaredTransform?.Extent ?? default;
        var model = new XElement(
            am3d + RootName,
            new XAttribute(XNamespace.Xmlns + Prefix, Am3d),
            new XAttribute(XNamespace.Xmlns + "r", PptxNames.Relationships),
            new XAttribute(XName.Get("embed", PptxNames.Relationships), AddModelPart(frame)),
            new XElement(
                am3d + ShapePropertiesName,
                new XElement(a + "xfrm", new XElement(a + "off", new XAttribute("x", "0"), new XAttribute("y", "0")), new XElement(a + "ext", new XAttribute("cx", Format(size.Width.Emu)), new XAttribute("cy", Format(size.Height.Emu)))),
                new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst"))),
            new XElement(am3d + CameraName),
            new XElement(am3d + TransformName));
        PatchView(model, frame.View, s_default);

        // A view equal to the default has no values to patch in, so the elements that the schema requires are made here.
        XElement transform = model.Element(am3d + TransformName)!;
        SetRatio(GetOrAdd(transform, "meterPerModelUnit", s_transformOrder), frame.View.MetersPerModelUnit);
        _ = GetOrAdd(transform, RotationName, s_transformOrder);

        // PowerPoint 16.0 build 20625 takes a camera without a point to look at for a damaged file.
        SetPoint(GetOrAdd(model.Element(am3d + CameraName)!, LookAtName, s_cameraOrder), frame.View.LookAt);
        PatchPoster(services, model, frame, details: null);
        model.Add(new XElement(am3d + ViewportName, new XAttribute("viewportSz", Format(frame.ViewportSize?.Emu ?? Math.Max(size.Width.Emu, size.Height.Emu)))));
        foreach (Model3DLight light in frame.Lights)
        {
            XElement color = light.Color is { } spec && spec.ScRgb is { } values
                ? new XElement(a + "scrgbClr", new XAttribute("r", Format(values.R.Units)), new XAttribute("g", Format(values.G.Units)), new XAttribute("b", Format(values.B.Units)))
                : new XElement(a + "srgbClr", new XAttribute("val", "FFFFFF"));
            bool isAmbient = light.Kind == Model3DLightKind.Ambient;
            var element = new XElement(am3d + (isAmbient ? "ambientLight" : "ptLight"), new XElement(am3d + "clr", color));
            var strength = new XElement(am3d + (isAmbient ? "illuminance" : "intensity"));
            SetRatio(strength, light.Strength);
            element.Add(strength);
            if (!isAmbient)
            {
                element.SetAttributeValue("rad", Format(light.Radius?.Emu ?? 0));
                var position = new XElement(am3d + PositionName);
                SetPoint(position, light.Position ?? default);
                element.Add(position);
            }

            model.Add(element);
        }

        return new XElement(a + "graphicData", new XAttribute(XNamespace.Xmlns + "a", A), new XAttribute("uri", Am3d), model);
    }

    // The canonical form, which is hashed, names the content of the model instead of a part.
    private string AddModelPart(Model3DFrame frame)
    {
        if (_parts is null || _isCanonical || frame.Presentation is not { } presentation)
        {
            return "model:" + frame.Model;
        }

        PartName name = _parts.Add(PartKind.Unknown, ModelContentType, "glb", presentation.Blobs.Get(frame.Model), ModelStem);
        return _images!.CarryRelationship(new Relationship(string.Empty, ModelRelationshipType, name.Value, TargetMode.Internal) { ResolvedTarget = name })!;
    }

    // ---- reading ----

    private GraphicFrame? Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        var images = new KeptImageReadHost(_blips!);
        GraphicFrame frame = _kept.Read(services, reader, staging, uri, (context, content) => ReadModel(context, content, images));
        images.RecordFor(frame);
        return frame;
    }

    private (GraphicFrame Frame, Model3DRead State)? ReadModel(PptxReadContext context, PptxPartReader reader, KeptImageReadHost images)
    {
        bool isFound = false;
        int depth = reader.Depth;
        while (!isFound && !reader.IsEmptyElement && FillReader.NextChild(reader, depth))
        {
            isFound = reader.NamespaceURI == Am3d && reader.LocalName == RootName;
            if (!isFound)
            {
                _ = reader.ReadRawElement(out _);
            }
        }

        if (!isFound || reader.GetAttribute("embed", PptxNames.Relationships) is not { Length: > 0 } id)
        {
            return null;
        }

        if (_blips!.GetRelationship(id) is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } name } || GetModel(name) is not { } model)
        {
            reader.Report(DiagnosticDescriptors.ThreeDModelInvalidOrPosterStale, default, id);
            return null;
        }

        var values = new PptxValueReader(context, reader);
        Model3DView view = s_default;
        PictureFill? poster = null;
        FillReadDetails? posterDetails = null;
        string? renderer = null;
        Length? viewport = null;
        ImmutableArray<Model3DLight>.Builder lights = ImmutableArray.CreateBuilder<Model3DLight>();
        ForEachChild(reader, name =>
        {
            switch (name)
            {
                case CameraName:
                    view = ReadCamera(reader, values, view);
                    return true;
                case TransformName:
                    view = ReadTransform(reader, values, view);
                    return true;
                case RasterName:
                    renderer = string.Join(' ', new[] { reader.GetAttribute("rName"), reader.GetAttribute("rVer") }.Where(static text => !string.IsNullOrEmpty(text)));
                    ForEachChild(reader, child =>
                    {
                        if (child != BlipName || poster is not null)
                        {
                            return false;
                        }

                        var details = new FillReadDetails.Builder { Host = images };
                        poster = new PictureFill(BlipReader.ReadBlip(context, reader, values, images, details), null, new StretchMode(null));
                        posterDetails = details.Build();
                        return true;
                    });
                    return true;
                case ViewportName:
                    viewport = values.TryReadCoordinate("viewportSz", CoordinateType.PositiveCoordinate, out Length size) ? size : null;
                    return false;
                case "ambientLight":
                    lights.Add(ReadLight(reader, values, Model3DLightKind.Ambient));
                    return true;
                case "ptLight":
                    lights.Add(ReadLight(reader, values, Model3DLightKind.Point));
                    return true;
                case "spotLight":
                    lights.Add(ReadLight(reader, values, Model3DLightKind.Spot));
                    return true;
                case "dirLight":
                    lights.Add(ReadLight(reader, values, Model3DLightKind.Directional));
                    return true;
                case "unkLight":
                    lights.Add(ReadLight(reader, values, Model3DLightKind.Unknown));
                    return true;
                default:
                    return false;
            }
        });
        var frame = new Model3DFrame(model, view, lights.ToImmutable()) { Poster = poster, PosterRenderer = string.IsNullOrEmpty(renderer) ? null : renderer, ViewportSize = viewport };
        return (frame, new Model3DRead(view, poster, posterDetails));
    }

    // The part table has no row for models, so their parts have no registration as binary parts and are stored on the first use.
    private Func<BlobId>? GetModel(PartName name)
    {
        if (_bindings!.GetBlob(name) is { } registered)
        {
            return registered;
        }

        if (_bindings.GetPart(name) is not { } part)
        {
            return null;
        }

        Presentation presentation = _bindings.Presentation;
        var stored = new Lazy<BlobId>(() =>
        {
            using Stream content = part.OpenRead();
            return presentation.Blobs.Add(content);
        });
        return () => stored.Value;
    }

    // Calls a function on every child in the namespace of the models. The function leaves the reader at the end of the child, or returns false without having moved it.
    private static void ForEachChild(PptxPartReader reader, Func<string, bool> read)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (FillReader.NextChild(reader, depth))
        {
            if (reader.NamespaceURI != Am3d || !read(reader.LocalName))
            {
                _ = reader.ReadRawElement(out _);
            }
        }
    }

    private static Model3DView ReadCamera(PptxPartReader reader, PptxValueReader values, Model3DView view)
    {
        ForEachChild(reader, name =>
        {
            switch (name)
            {
                case PositionName:
                    view = view with { CameraPosition = ReadPoint(values) };
                    return false;
                case "up":
                    view = view with { CameraUp = ReadVector(values) };
                    return false;
                case LookAtName:
                    view = view with { LookAt = ReadPoint(values) };
                    return false;
                case PerspectiveName:
                    view = view with { FieldOfView = values.TryReadAngle("fov", AngleType.FovAngle, out Angle angle) ? angle : default };
                    return false;
                case OrthographicName:
                    ForEachChild(reader, child =>
                    {
                        if (child == "sz" && ReadRatio(values, 1) is > 0 and double size)
                        {
                            view = view with { OrthographicSize = size };
                        }

                        return false;
                    });
                    return true;
                default:
                    return false;
            }
        });
        return view;
    }

    private static Model3DView ReadTransform(PptxPartReader reader, PptxValueReader values, Model3DView view)
    {
        ForEachChild(reader, name =>
        {
            switch (name)
            {
                case "meterPerModelUnit":
                    view = view with { MetersPerModelUnit = ReadRatio(values, 1) is > 0 and double meters ? meters : 1 };
                    return false;
                case "preTrans":
                    view = view with { PreTranslation = ReadVector(values) };
                    return false;
                case "postTrans":
                    view = view with { PostTranslation = ReadVector(values) };
                    return false;
                case RotationName:
                    view = view with { ModelRotation = new Rotation3D(ReadAngle(values, "ax"), ReadAngle(values, "ay"), ReadAngle(values, "az")) };
                    return false;
                case "scale":
                    ForEachChild(reader, axis =>
                    {
                        Scale3D scale = view.ModelScale;
                        view = view with
                        {
                            ModelScale = axis switch
                            {
                                "sx" => scale with { X = ReadRatio(values, 1) },
                                "sy" => scale with { Y = ReadRatio(values, 1) },
                                "sz" => scale with { Z = ReadRatio(values, 1) },
                                _ => scale,
                            },
                        };
                        return false;
                    });
                    return true;
                default:
                    return false;
            }
        });
        return view;
    }

    private static Model3DLight ReadLight(PptxPartReader reader, PptxValueReader values, Model3DLightKind kind)
    {
        bool isEnabled = !values.TryReadBoolean("enabled", out bool enabled) || enabled;
        Length? radius = values.TryReadCoordinate("rad", CoordinateType.PositiveCoordinate, out Length length) ? length : null;
        Angle? angle = values.TryReadAngle(kind == Model3DLightKind.Directional ? "angularRad" : "spotAng", kind == Model3DLightKind.Directional ? AngleType.Angle : AngleType.FovAngle, out Angle size) ? size : null;
        ColorSpec? color = null;
        double strength = 0;
        Point3D? position = null;
        Point3D? lookAt = null;
        ForEachChild(reader, name =>
        {
            switch (name)
            {
                case "clr" when color is null:
                    color = DrawingColorReader.ReadChoice(reader, values);
                    return true;
                case "intensity" or "illuminance":
                    strength = ReadRatio(values, 0);
                    return false;
                case PositionName:
                    position = ReadPoint(values);
                    return false;
                case LookAtName:
                    lookAt = ReadPoint(values);
                    return false;
                default:
                    return false;
            }
        });
        return new Model3DLight(kind, isEnabled, color, strength, position, lookAt, radius, angle);
    }

    private static Length ReadLength(PptxValueReader values, string attribute)
    {
        return values.TryReadCoordinate(attribute, CoordinateType.Coordinate, out Length value) ? value : default;
    }

    private static Point3D ReadPoint(PptxValueReader values)
    {
        return new Point3D(ReadLength(values, "x"), ReadLength(values, "y"), ReadLength(values, "z"));
    }

    private static Vector3D ReadVector(PptxValueReader values)
    {
        return new Vector3D(ReadLength(values, "dx"), ReadLength(values, "dy"), ReadLength(values, "dz"));
    }

    private static Angle ReadAngle(PptxValueReader values, string attribute)
    {
        return values.TryReadAngle(attribute, AngleType.Angle, out Angle value) ? value : default;
    }

    private static double ReadRatio(PptxValueReader values, double fallback)
    {
        return values.TryReadInteger("n", long.MinValue, long.MaxValue, out long numerator) && values.TryReadInteger("d", long.MinValue, long.MaxValue, out long denominator) && denominator != 0
            ? numerator / (double)denominator
            : fallback;
    }

    // ---- writing ----

    private bool WriteGraphicData(ShapeWriteServices services, Shape shape)
    {
        if (shape is not Model3DFrame frame)
        {
            return false;
        }

        if (!_kept.TryGet(shape, out PreservedPayload? payload, out Model3DRead? read))
        {
            GraphicDataXml.Write(services, Create(services, frame));
            return true;
        }

        Size2D? size = _isCanonical ? null : frame.DeclaredTransform?.Extent;
        bool isResized = size is not null && services.State.Transforms is { } transforms && transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? entry) && entry.ReadTransform?.Extent != size;
        bool isReplaced = frame.IsModelReplaced;
        if (frame.View == read.View && Equals(frame.Poster, read.Poster) && !isResized && !isReplaced)
        {
            return services.Emitter.WritePayload(services.Writer.Writer, payload);
        }

        XElement data = GraphicDataXml.Load(services, payload);
        XElement model = data.Element(Name(RootName))!;
        PatchView(model, frame.View, read.View);
        if (isReplaced)
        {
            model.SetAttributeValue(XName.Get("embed", PptxNames.Relationships), AddModelPart(frame));
        }

        if (!Equals(frame.Poster, read.Poster))
        {
            PatchPoster(services, model, frame, read.PosterDetails);
        }

        if (isResized && model.Element(Name(ShapePropertiesName))?.Element(XName.Get("xfrm", A))?.Element(XName.Get("ext", A)) is { } extent)
        {
            extent.SetAttributeValue("cx", Format(size!.Value.Width.Emu));
            extent.SetAttributeValue("cy", Format(size.Value.Height.Emu));
        }

        GraphicDataXml.Write(services, data);
        return true;
    }

    private static void PatchView(XElement model, Model3DView view, Model3DView read)
    {
        if (view == read)
        {
            return;
        }

        XElement camera = GetOrAdd(model, CameraName, s_order);
        if (view.CameraPosition != read.CameraPosition)
        {
            SetPoint(GetOrAdd(camera, PositionName, s_cameraOrder), view.CameraPosition);
        }

        if (view.CameraUp != read.CameraUp)
        {
            SetVector(GetOrAdd(camera, "up", s_cameraOrder), view.CameraUp);
        }

        if (view.LookAt != read.LookAt)
        {
            SetPoint(GetOrAdd(camera, LookAtName, s_cameraOrder), view.LookAt);
        }

        if (view.FieldOfView is { } angle && angle != read.FieldOfView)
        {
            camera.Element(Name(OrthographicName))?.Remove();
            GetOrAdd(camera, PerspectiveName, s_cameraOrder).SetAttributeValue("fov", Format(angle.Units));
        }
        else if (view.FieldOfView is null && (read.FieldOfView is not null || view.OrthographicSize != read.OrthographicSize))
        {
            camera.Element(Name(PerspectiveName))?.Remove();
            SetRatio(GetOrAdd(GetOrAdd(camera, OrthographicName, s_cameraOrder), "sz", s_scaleOrder), view.OrthographicSize);
        }

        XElement transform = GetOrAdd(model, TransformName, s_order);
        if (view.MetersPerModelUnit != read.MetersPerModelUnit)
        {
            SetRatio(GetOrAdd(transform, "meterPerModelUnit", s_transformOrder), view.MetersPerModelUnit);
        }

        if (view.PreTranslation != read.PreTranslation)
        {
            SetVector(GetOrAdd(transform, "preTrans", s_transformOrder), view.PreTranslation);
        }

        if (view.ModelScale != read.ModelScale)
        {
            XElement scale = GetOrAdd(transform, "scale", s_transformOrder);
            SetRatio(GetOrAdd(scale, "sx", s_scaleOrder), view.ModelScale.X);
            SetRatio(GetOrAdd(scale, "sy", s_scaleOrder), view.ModelScale.Y);
            SetRatio(GetOrAdd(scale, "sz", s_scaleOrder), view.ModelScale.Z);
        }

        if (view.ModelRotation != read.ModelRotation)
        {
            XElement rotation = GetOrAdd(transform, RotationName, s_transformOrder);
            rotation.SetAttributeValue("ax", Format(view.ModelRotation.Latitude.Units));
            rotation.SetAttributeValue("ay", Format(view.ModelRotation.Longitude.Units));
            rotation.SetAttributeValue("az", Format(view.ModelRotation.Revolution.Units));
        }

        if (view.PostTranslation != read.PostTranslation)
        {
            SetVector(GetOrAdd(transform, "postTrans", s_transformOrder), view.PostTranslation);
        }
    }

    // The raster holds a blip only, so the blip of a whole picture fill moves into it.
    private void PatchPoster(ShapeWriteServices services, XElement model, Model3DFrame frame, FillReadDetails? details)
    {
        XElement raster = GetOrAdd(model, RasterName, s_order);
        if (raster.Attribute("rName") is null || raster.Attribute("rVer") is null)
        {
            raster.SetAttributeValue("rName", "PowerSharp");
            raster.SetAttributeValue("rVer", "1.0");
        }

        raster.Element(Name(BlipName))?.Remove();
        if (frame.Poster is not { } poster)
        {
            return;
        }

        var fill = new XElement(XName.Get("blipFill", PptxNames.PresentationMl));
        GraphicDataXml.SetPictureFill(services.Writer, fill, poster, KeptImageWriteHost.For(_images!, frame), details);
        if (fill.Element(XName.Get(BlipName, A)) is { } blip)
        {
            blip.Remove();
            blip.Name = Name(BlipName);
            raster.AddFirst(blip);
        }
    }

    private static XElement GetOrAdd(XElement parent, string name, ImmutableArray<string> order)
    {
        XName full = Name(name);
        if (parent.Element(full) is { } existing)
        {
            return existing;
        }

        var created = new XElement(full);
        int rank = order.IndexOf(name);
        XElement? previous = parent.Elements().LastOrDefault(child => child.Name.NamespaceName == Am3d && order.IndexOf(child.Name.LocalName) is >= 0 and int other && other < rank);
        if (previous is null)
        {
            parent.AddFirst(created);
        }
        else
        {
            previous.AddAfterSelf(created);
        }

        return created;
    }

    private static void SetPoint(XElement element, Point3D point)
    {
        element.SetAttributeValue("x", Format(point.X.Emu));
        element.SetAttributeValue("y", Format(point.Y.Emu));
        element.SetAttributeValue("z", Format(point.Z.Emu));
    }

    private static void SetVector(XElement element, Vector3D vector)
    {
        element.SetAttributeValue("dx", Format(vector.Dx.Emu));
        element.SetAttributeValue("dy", Format(vector.Dy.Emu));
        element.SetAttributeValue("dz", Format(vector.Dz.Emu));
    }

    // Six decimals, as PowerPoint writes them; more for a small number that they do not hold.
    private static void SetRatio(XElement element, double value)
    {
        long denominator = Denominator;
        while (Math.Abs(value * denominator) < Denominator && value * denominator != Math.Round(value * denominator) && denominator < 1_000_000_000_000_000)
        {
            denominator *= 10;
        }

        while (denominator > 1 && Math.Abs(value * denominator) > 9e18)
        {
            denominator /= 10;
        }

        element.SetAttributeValue("n", Format((long)Math.Clamp(Math.Round(value * denominator), -9e18, 9e18)));
        element.SetAttributeValue("d", Format(denominator));
    }

    private static string Format(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static XName Name(string local)
    {
        return XName.Get(local, Am3d);
    }
}
