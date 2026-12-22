// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>
/// The drawing surface of a metafile: a display-list builder whose user space is the device space of the metafile. It keeps the scopes of the
/// current clip open between drawing commands and replaces them only when a command is drawn under another clip.
/// </summary>
internal sealed class MetafileCanvas
{
    private readonly int _outerDepth;
    private readonly int _baseDepth;
    private ClipRegion _open = ClipRegion.Unbounded;

    internal MetafileCanvas(MetafileSession session, DisplayListBuilder builder, in Matrix3x2 deviceToUser, Vector2 pixel, MetafileImages? images = null)
    {
        Vector2 cell = pixel / new Vector2(MathF.Sqrt((deviceToUser.M11 * deviceToUser.M11) + (deviceToUser.M12 * deviceToUser.M12)), MathF.Sqrt((deviceToUser.M21 * deviceToUser.M21) + (deviceToUser.M22 * deviceToUser.M22)));
        PixelCell = cell.X > 0 && cell.Y > 0 && float.IsFinite(cell.X) && float.IsFinite(cell.Y) ? cell : Vector2.One;
        Session = session;
        Builder = builder;
        Images = images ?? new MetafileImages(session, builder);
        _outerDepth = builder.ScopeDepth;
        builder.PushTransform(deviceToUser);
        _baseDepth = builder.ScopeDepth;
    }

    internal MetafileSession Session { get; }

    internal DisplayListBuilder Builder { get; }

    internal MetafileImages Images { get; }

    /// <summary>Gets or sets a value that tells whether the file is drawn as GDI does (<see cref="DrawingStyle"/>).</summary>
    internal bool DrawsLikeGdi { get; set; }

    /// <summary>Gets the size of a pixel of the output in device units (<see cref="MetafileOptions.PixelSize"/>).</summary>
    internal Vector2 PixelCell { get; }

    /// <summary>Gets the mean size of a pixel of the output in device units, for the dashes of lines that are one pixel wide.</summary>
    internal float PixelLength => MathF.Sqrt(PixelCell.X * PixelCell.Y);

    /// <summary>Gets a color as an opaque or translucent paint color from 0xBBGGRR.</summary>
    internal static ColorF ToColor(uint colorRef, float alpha = 1f)
    {
        return new ColorF((colorRef & 0xFF) / 255f, ((colorRef >> 8) & 0xFF) / 255f, ((colorRef >> 16) & 0xFF) / 255f, alpha);
    }

    internal static SolidPaint Solid(uint colorRef)
    {
        return new SolidPaint(ToColor(colorRef));
    }

    /// <summary>Closes every scope that the canvas opened.</summary>
    internal void Finish()
    {
        Builder.CloseScopesTo(_outerDepth);
    }

    /// <summary>Opens the scopes of a clip, unless it is the one that is open.</summary>
    internal void SetClip(ClipRegion clip)
    {
        if (ReferenceEquals(clip, _open))
        {
            return;
        }

        Builder.CloseScopesTo(_baseDepth);
        clip.Open(Builder);
        _open = clip;
    }

    /// <summary>Starts a group that is blended with what is below it. <see cref="EndBlend"/> closes it.</summary>
    internal void BeginBlend(BlendMode blend)
    {
        Builder.PushLayer(new LayerParams(1f, blend, isolated: true));
    }

    internal void EndBlend()
    {
        Builder.PopLayer();
    }

    internal void Fill(Path path, FillRule rule, Paint paint)
    {
        if (!path.IsEmpty)
        {
            Builder.FillPath(Builder.AddPath(path), Builder.AddPaint(paint), rule);
        }
    }

    internal void Stroke(Path path, StrokeStyle style, Paint paint)
    {
        if (!path.IsEmpty)
        {
            Builder.StrokePath(Builder.AddPath(path), Builder.AddStroke(style), Builder.AddPaint(paint));
        }
    }

    /// <summary>Strokes a path of the device space with a pen whose shape is a circle in another space.</summary>
    internal void Stroke(Path path, StrokeStyle style, Paint paint, in Matrix3x2 penSpace)
    {
        var linear = new Matrix3x2(penSpace.M11, penSpace.M12, penSpace.M21, penSpace.M22, 0, 0);
        if (path.IsEmpty)
        {
            return;
        }

        if (paint is SolidPaint && Matrix3x2.Invert(linear, out Matrix3x2 inverse) && MappingTransform.IsFinite(inverse))
        {
            using (Builder.Transform(linear))
            {
                Stroke(PathTransform.Transform(path, inverse), style, paint);
            }
        }
        else if (Matrix3x2.Invert(linear, out inverse) && MappingTransform.IsFinite(inverse))
        {
            Path outline = Stroker.Stroke(PathTransform.Transform(path, inverse), style, linear, PathBracket.FlatteningTolerance);
            Fill(outline, FillRule.NonZero, paint);
        }
        else
        {
            Stroke(path, StrokeStyle.Hairline, paint);
        }
    }

    /// <summary>Draws a part of an image.</summary>
    /// <param name="image">The image.</param>
    /// <param name="source">The part, normalized; what is outside the image is not drawn.</param>
    /// <param name="toDevice">The matrix from the unit square, which the part fills, to the device space.</param>
    /// <param name="interpolation">The sampling.</param>
    /// <param name="opacity">The opacity.</param>
    internal void DrawImage(MetafileImage image, RectangleF source, in Matrix3x2 toDevice, ImageInterpolation interpolation, float opacity = 1f)
    {
        if (!(source.Width > 0 && source.Height > 0) || RectangleF.Intersect(source, new RectangleF(0, 0, 1, 1)) is not { IsEmpty: false } visible)
        {
            return;
        }

        Matrix3x2 matrix = toDevice;
        if (visible != source)
        {
            matrix = new Matrix3x2(
                visible.Width / source.Width, 0, 0, visible.Height / source.Height, (visible.X - source.X) / source.Width, (visible.Y - source.Y) / source.Height) * matrix;
        }

        if (MappingTransform.IsFinite(matrix))
        {
            Builder.DrawImage(image.Id, matrix, visible, interpolation, Math.Clamp(opacity, 0f, 1f));
        }
    }
}
