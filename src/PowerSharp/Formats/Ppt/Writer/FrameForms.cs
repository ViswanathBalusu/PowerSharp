// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>A loss that a form brings with it.</summary>
/// <param name="Code">The code of the loss.</param>
/// <param name="Kind">What happens.</param>
/// <param name="Severity">How much it matters.</param>
/// <param name="Feature">The feature key.</param>
/// <param name="Action">What is written.</param>
/// <param name="Occurrences">How often it happens in the shape.</param>
internal sealed record FrameLoss(string Code, ConversionLossKind Kind, LossSeverity Severity, string Feature, string Action, int Occurrences = 1);

/// <summary>What stands in the file for a shape that the binary format has no records for.</summary>
/// <param name="Group">The shapes that stand for it, or <see langword="null"/>.</param>
/// <param name="Picture">The picture that stands for it, or <see langword="null"/>.</param>
/// <param name="IsOwn">Whether the shape is written as what it is, with only parts of it changed.</param>
/// <param name="Losses">The losses.</param>
internal sealed record FrameForm(GroupShape? Group, FramePicture? Picture, bool IsOwn, IReadOnlyList<FrameLoss> Losses)
{
    /// <summary>Gets a value indicating whether the file has anything for the shape.</summary>
    internal bool HasForm => IsOwn || Group is not null || Picture is not null;
}

/// <summary>
/// Finds the shapes or the picture that stand in a binary file for SmartArt, charts, math, ink, zooms, 3D models and other frames (spec 22 section 4.16, FR-PPT-358, FR-PPT-359, FR-PPT-360, FR-PPT-366).
/// </summary>
/// <remarks>
/// <para>
/// The plan of a save and its writers ask the same instance, so the report says what is written, and a service draws a shape once.
/// </para>
/// <para>
/// <b>Order.</b> SmartArt is the group of its current drawing, one that the layout service makes, the drawing from before the last change, or the picture that the file has for other programs. Charts
/// and math are the picture of the save-time service, or that of the file as long as its equations were not edited; math without a picture is linear text. Ink is the
/// picture of the file, or one that the save-time service draws. The others are their preview or the picture
/// of the file. What has none of these is left out, a loss of data.
/// </para>
/// </remarks>
internal sealed class FrameForms
{
    private const int DotsPerInch = 192;

    private readonly Presentation _presentation;
    private readonly LayoutServices _services;
    private readonly bool _drops;
    private readonly CancellationToken _cancellation;
    private readonly Dictionary<Shape, FrameForm?> _forms = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes a new instance of the <see cref="FrameForms"/> class.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="services">Has the services that draw; a missing one leaves the picture of the file.</param>
    /// <param name="policy">With <see cref="ConversionLossPolicy.DropAndReport"/> nothing stands for a shape.</param>
    /// <param name="cancellation">Cancels the drawing.</param>
    internal FrameForms(Presentation presentation, LayoutServices? services, ConversionLossPolicy policy, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        _presentation = presentation;
        _services = services ?? LayoutServices.None;
        _drops = policy == ConversionLossPolicy.DropAndReport;
        _cancellation = cancellation;
    }

    /// <summary>Gets the services that draw.</summary>
    internal LayoutServices Services => _services;

    /// <summary>Gives what stands for a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The form, or <see langword="null"/> when the format has records for the shape.</returns>
    internal FrameForm? Get(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (!_forms.TryGetValue(shape, out FrameForm? form))
        {
            form = Find(shape);
            if (_drops && form is { IsOwn: false })
            {
                form = form with { Group = null, Picture = null };
            }

            _forms.Add(shape, form);
        }

        return form;
    }

    /// <summary>Gives the text of an equation that is written in the text around it.</summary>
    /// <param name="math">The equation.</param>
    /// <returns>Its linear form on one line; empty when approximations are left out.</returns>
    internal string GetText(MathItem math)
    {
        ArgumentNullException.ThrowIfNull(math);
        return _drops ? string.Empty : UnicodeMathWriter.Write(math.Content).ReplaceLineEndings(" ");
    }

    private FrameForm? Find(Shape shape)
    {
        return shape switch
        {
            AutoShape or Table => FindMath(shape),
            CameraFeedFrame => new FrameForm(null, null, true, [new FrameLoss("PS2263", ConversionLossKind.Rasterized, LossSeverity.Major, "cameraFeed", "written as its picture")]),
            Connector or PictureFrame or GroupShape or OleObjectFrame or MediaFrame => null,
            SmartArtFrame diagram => FindDiagram(diagram),
            ChartFrame chart => ToPicture("PS2245", "chart", Render(_services.ChartSnapshot is { } service ? service.RenderPicture(chart, DotsPerInch, _cancellation) : default) ?? FallbackPictureReader.Read(chart)),
            SummaryZoomFrame zoom => FindSummary(zoom),
            LegacyDiagramFrame legacy => FindLegacy(legacy),
            ZoomFrame => ToPicture("PS2262", "zoom", FindStored(shape)),
            InkShape or InkActionsShape => ToPicture("PS2261", "ink", InkPictures.Find(shape, _services.InkSnapshot, _cancellation)),
            Model3DFrame => ToPicture("PS2263", "model3D", FindStored(shape)),
            _ => ToPicture("PS2263", "frame." + shape.Kind.ToString(), FindStored(shape)),
        };
    }

    private static FrameForm ToPicture(string code, string feature, FramePicture? picture)
    {
        return new FrameForm(null, picture, false, [picture is null
            ? new FrameLoss(code, ConversionLossKind.Dropped, LossSeverity.DataLoss, feature, "omitted: there is no picture of it")
            : new FrameLoss(code, ConversionLossKind.Rasterized, LossSeverity.Major, feature, picture.Source switch
            {
                FramePictureSource.Snapshot => "written as a picture",
                FramePictureSource.Preview => "written as its preview picture",
                _ => "written as the picture that the file has for other programs",
            })]);
    }

    private static FramePicture? Render(ReadOnlyMemory<byte> data)
    {
        return data.IsEmpty ? null : new FramePicture(null, data, null, FramePictureSource.Snapshot);
    }

    // The preview of the model comes first, because a program can have changed it.
    private FramePicture? FindStored(Shape shape)
    {
        return shape is IPreviewImageOwner { PreviewImage: { Blip: { } blip } preview } && IsKnown(blip)
            ? new FramePicture(preview, default, null, FramePictureSource.Preview)
            : FallbackPictureReader.Read(shape);
    }

    private bool IsKnown(Formatting.Blip blip)
    {
        return blip.Link is not null || (blip.Image is { } image && _presentation.Images.FindForUse(image) is not null) || (blip.SvgImage is { } vector && _presentation.Images.FindForUse(vector) is not null);
    }

    // ---- Math ----

    private FrameForm? FindMath(Shape shape)
    {
        int count = MathShapeWrapperReader.GetMath(shape).Count();
        if (count == 0)
        {
            return null;
        }

        // The title and body of a master have to stay what they are, because the slides take their formatting from them.
        if (!_drops && MathGraphicFrameWrapper.CanBePicture(shape) && (shape.Placeholder is null || shape.Tree?.Parent is Slide))
        {
            FramePicture? picture = Render(_services.MathSnapshot is { } service ? service.RenderPicture(shape, DotsPerInch, _cancellation) : default);

            // An equation that was edited has no element, and then the picture shows what it was.
            picture ??= MathShapeWrapperReader.GetElements(shape).All(static element => element is not null) ? FallbackPictureReader.Read(shape) : null;
            if (picture is not null)
            {
                return ToPicture("PS2260", "math", picture);
            }
        }

        return new FrameForm(null, null, true, [new FrameLoss("PS2260", ConversionLossKind.Approximated, LossSeverity.Major, "math", "written as linear text", count)]);
    }

    // ---- Diagrams ----

    private FrameForm FindDiagram(SmartArtFrame frame)
    {
        SmartArtDrawing? kept = frame.Diagram.Drawing is { Shapes.Count: > 0 } drawing ? drawing : null;
        bool isFresh = kept is not null && frame.Diagram.DrawingState == SmartArtDrawingState.Fresh;
        SmartArtDrawing? shown = isFresh ? kept : LayOut(frame);
        if (shown is null && kept is null)
        {
            return ToPicture("PS2244", "smartArt", FallbackPictureReader.Read(frame));
        }

        var losses = new List<FrameLoss> { new("PS2244", ConversionLossKind.Flattened, LossSeverity.Major, "smartArt", "written as a group of its shapes") };
        if (shown is null)
        {
            losses.Add(new FrameLoss("PS2244", ConversionLossKind.Approximated, LossSeverity.Major, "smartArt.staleDrawing", "written as it was before the last change"));
        }

        return new FrameForm(_drops ? null : Stand(frame, SmartArtConverter.CreateGroup(frame, shown ?? kept!)), null, false, losses);
    }

    private SmartArtDrawing? LayOut(SmartArtFrame frame)
    {
        if (_services.SmartArt is not { } service)
        {
            return null;
        }

        SmartArtLayoutResult result = service.Layout(frame, new SmartArtLayoutRequest(ProduceDrawing: true, ReportFit: false), _cancellation);
        return SmartArtDiagram.IsFailure(result) || result.Drawing.Shapes.Count == 0 ? null : result.Drawing;
    }

    private static FrameForm FindLegacy(LegacyDiagramFrame frame)
    {
        (GroupShape? group, bool isIncomplete) = frame.BuildPreviewGroup();
        return group is null
            ? ToPicture("PS2263", "legacyDiagram", FallbackPictureReader.Read(frame))
            : new FrameForm(group, null, false, [new FrameLoss("PS2263", ConversionLossKind.Flattened, isIncomplete ? LossSeverity.DataLoss : LossSeverity.Major, "legacyDiagram", "written as a group of its shapes")]);
    }

    // ---- Zooms ----

    // The pictures of the sections, each at its place.
    private FrameForm FindSummary(SummaryZoomFrame zoom)
    {
        ShapeFrame place = zoom.GetEffectiveFrame().Value;
        var group = new GroupShape
        {
            Name = zoom.Name,
            DeclaredGroupTransform = new DeclaredGroupTransform(place.Offset, new Size2D(place.Width, place.Height), default(Point2D), new Size2D(place.Width, place.Height), null, null, null),
        };
        int missing = 0;
        foreach (SummaryZoomItem item in zoom.Items)
        {
            if (item.Image is not { Blip: { } blip } image || !IsKnown(blip))
            {
                missing++;
                continue;
            }

            group.Shapes.Add(new PictureFrame
            {
                Name = string.Create(CultureInfo.InvariantCulture, $"{zoom.Name} {group.Shapes.Count + 1}"),
                Fill = image,
                AltText = item.Title,
                Transform = new DeclaredTransform(item.Bounds.Location, item.Bounds.Size, null, null, null),
            });
        }

        if (group.Shapes.Count == 0)
        {
            return ToPicture("PS2262", "zoom", FallbackPictureReader.Read(zoom));
        }

        var losses = new List<FrameLoss> { new("PS2262", ConversionLossKind.Rasterized, LossSeverity.Major, "zoom", "written as its preview pictures") };
        if (missing > 0)
        {
            losses.Add(new FrameLoss("PS2262", ConversionLossKind.Dropped, LossSeverity.DataLoss, "zoom.item", "omitted: there is no picture of it", missing));
        }

        return new FrameForm(_drops ? null : Stand(zoom, group), null, false, losses);
    }

    // Shapes resolve their theme and defaults through a page, and the page of the frame must not change: they stand on a slide that is in no presentation.
    private GroupShape Stand(Shape frame, GroupShape group)
    {
        SlideLayout? layout = frame.Tree?.Parent switch
        {
            Slide slide => slide.Layout,
            SlideLayout own => own,
            _ => null,
        };
        layout ??= _presentation.Slides.Count > 0 ? _presentation.Slides[0].Layout : _presentation.Masters.SelectMany(static master => master.Layouts).FirstOrDefault();
        if (layout is not null)
        {
            var stand = new Slide(_presentation) { Layout = layout };
            stand.Shapes.Shapes.Add(group);
        }

        return group;
    }
}
