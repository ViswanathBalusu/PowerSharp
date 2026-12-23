// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Geometry;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Diagnostics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

// OLE objects, ActiveX controls, 3D models and camera feeds (spec 15 RR-MED-004, 005, 014, 015): the stored picture, else the fallback picture of
// the file, else a placeholder.
internal sealed class ObjectFrameRenderer : IElementPart
{
    internal static ObjectFrameRenderer Instance { get; } = new();

    public void Emit(ElementContext element)
    {
        switch (element.Shape)
        {
            case OleObjectFrame ole:
                if (!TryPicture(element, ole.Preview) && !FrameFallbackChain.TryDraw(element))
                {
                    element.Page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.OLEPreviewMissing, element.Ref, element.Ref);
                    ObjectPlaceholders.Ole(element, string.IsNullOrWhiteSpace(ole.ProgId) ? ole.Name : ole.ProgId);
                }

                break;
            case Model3DFrame model:
                if (!TryPicture(element, model.Poster) && !FrameFallbackChain.TryDraw(element))
                {
                    element.Page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.ThreeDModelInvalidOrPosterStale, element.Ref, element.Ref);
                    ObjectPlaceholders.Model3D(element);
                }

                break;
            case CameraFeedFrame camera:
                if (!TryPicture(element, camera.Fill))
                {
                    ObjectPlaceholders.Camera(element);
                }

                break;
            default:
                break;
        }
    }

    // The controls of a slide are not in its shape tree; PowerPoint keeps their pictures beside it.
    internal static void EmitControls(PageBuildState page)
    {
        if (page.Request.Source is not Slide { ControlsOrNull: { } controls } slide || page.Request.Page.Kind == ScenePageKind.ShapeImage)
        {
            return;
        }

        foreach (ActiveXControl control in controls)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            ShapeFrame frame = control.Frame;
            var shape = new AutoShape
            {
                DeclaredTransform = new DeclaredTransform(frame.Offset, frame.Extent, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical),
            };
            shape.AttachTo(slide);
            Matrix3x2 transform = page.Components.Transforms.GetShapeTransform(shape, out SizeF size);
            var element = new ElementContext(page, shape, page.PageElement, transform, size);
            using var scope = EmissionScope.Open(page.Builder);
            ObjectStructureTagger.Open(element, control.Name);
            if (!TryPicture(element, control.Fallback))
            {
                ObjectPlaceholders.Control(element, control.Name);
            }
        }
    }

    // Draws a picture stretched over the outline of an element, when there is one that can be drawn.
    internal static bool TryPicture(ElementContext element, PictureFill? picture)
    {
        if (picture is null || picture.Blip is { Image: null, Link: null })
        {
            return false;
        }

        PageBuildState page = element.Page;
        PictureFill fill = picture.Mode is null ? picture with { Mode = new StretchMode(null) } : picture;
        bool isDrawn = true;
        using (page.Builder.Transform(element.Transform))
        {
            foreach (ShapePath path in element.Outline.Paths)
            {
                if (path.Fill == PathFillMode.None || path.Path.IsEmpty)
                {
                    continue;
                }

                var area = new FillArea(fill, path.Path, element.Size, page.Colors.Theme, element.Ref)
                {
                    FillRule = ShapeOutline.FillRule,
                    Shape = element.Shape,
                    Mode = path.Fill,
                    ToPage = element.Transform,
                };
                isDrawn &= PictureFillEmitter.TryDraw(page, fill, area);
            }
        }

        if (!isDrawn)
        {
            MissingImageEmitter.Report(page, fill.Blip, element.Ref);
        }

        return isDrawn;
    }
}
