// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Diffing;

/// <summary>
/// A property of a shape that a merge decides on its own (spec 40 FR-ENH-006), by the path that the diff uses. What no entry covers is found by <see cref="SavedDeck"/>, so a missing entry makes a
/// conflict and never a loss.
/// </summary>
/// <param name="Path">The path.</param>
/// <param name="Get">Gets the value to compare, or <see langword="null"/> when the shape has none.</param>
/// <param name="Copy">Copies the value from the second shape, which is one of the same deck.</param>
/// <param name="Describe">Describes the value, or <see langword="null"/> to use its text.</param>
internal sealed record ShapeProperty(string Path, Func<Shape, object?> Get, Action<Shape, Shape> Copy, Func<Shape, string?>? Describe = null)
{
    /// <summary>Gets the properties in the order in which they are applied.</summary>
    public static IReadOnlyList<ShapeProperty> All { get; } =
    [
        new("name", static shape => shape.Name, static (to, from) => to.Name = from.Name),
        new("altText", static shape => shape.AltText, static (to, from) => to.AltText = from.AltText),
        new("altTextTitle", static shape => shape.AltTextTitle, static (to, from) => to.AltTextTitle = from.AltTextTitle),
        new("isDecorative", static shape => shape.IsDecorative, static (to, from) => to.IsDecorative = from.IsDecorative),
        new("isHidden", static shape => shape.IsHidden, static (to, from) => to.IsHidden = from.IsHidden),
        new("isPhoto", static shape => shape.IsPhoto, static (to, from) => to.IsPhoto = from.IsPhoto),
        new("isUserDrawn", static shape => shape.IsUserDrawn, static (to, from) => to.IsUserDrawn = from.IsUserDrawn),
        new("blackWhiteMode", static shape => shape.BlackWhiteMode, static (to, from) => to.BlackWhiteMode = from.BlackWhiteMode),
        new("locks", static shape => shape.Locks, static (to, from) => to.Locks = from.Locks),
        new("placeholder", static shape => shape.Placeholder, static (to, from) => to.Placeholder = from.Placeholder),
        new("hyperlink.click", static shape => ShapeDetector.Describe(shape.ClickAction), static (to, from) => to.ClickAction = from.ClickAction),
        new("hyperlink.hover", static shape => ShapeDetector.Describe(shape.HoverAction), static (to, from) => to.HoverAction = from.HoverAction),
        new("bounds.x", static shape => shape.DeclaredTransform?.Offset?.X.Emu, static (to, from) => SetOffset(to, from, static (own, other) => own with { X = other.X })),
        new("bounds.y", static shape => shape.DeclaredTransform?.Offset?.Y.Emu, static (to, from) => SetOffset(to, from, static (own, other) => own with { Y = other.Y })),
        new("bounds.width", static shape => shape.DeclaredTransform?.Extent?.Width.Emu, static (to, from) => SetExtent(to, from, static (own, other) => own with { Width = other.Width })),
        new("bounds.height", static shape => shape.DeclaredTransform?.Extent?.Height.Emu, static (to, from) => SetExtent(to, from, static (own, other) => own with { Height = other.Height })),
        new("rotation", static shape => shape.DeclaredTransform?.Rotation, static (to, from) => SetTransform(to, own => new DeclaredTransform(own?.Offset, own?.Extent, from.DeclaredTransform?.Rotation, own?.FlipHorizontal, own?.FlipVertical))),
        new("flipHorizontal", static shape => shape.DeclaredTransform?.FlipHorizontal, static (to, from) => SetTransform(to, own => new DeclaredTransform(own?.Offset, own?.Extent, own?.Rotation, from.DeclaredTransform?.FlipHorizontal, own?.FlipVertical))),
        new("flipVertical", static shape => shape.DeclaredTransform?.FlipVertical, static (to, from) => SetTransform(to, own => new DeclaredTransform(own?.Offset, own?.Extent, own?.Rotation, own?.FlipHorizontal, from.DeclaredTransform?.FlipVertical))),
        new("geometry", static shape => GeometryOf(shape), static (to, from) => SetGeometry(to, from)),
        new("isTextBox", static shape => (shape as AutoShape)?.IsTextBox, static (to, from) => With<AutoShape>(to, from, static (own, other) => own.IsTextBox = other.IsTextBox)),
        new("useBackgroundFill", static shape => (shape as AutoShape)?.UseBackgroundFill, static (to, from) => With<AutoShape>(to, from, static (own, other) => own.UseBackgroundFill = other.UseBackgroundFill)),
        new("style", static shape => StyleOf(shape) is { } style ? (style.Line, style.Fill, style.Effect, style.Font) : null, static (to, from) => SetStyle(to, from)),
        new("fill", static shape => FillOf(shape), static (to, from) => SetFill(to, from), static shape => ShapeDetector.Describe(FillOf(shape))),
        new("line", static shape => FormatOf(shape)?.Line, static (to, from) => Format(to).Line = FormatOf(from)?.Line, static shape => ShapeDetector.Describe(FormatOf(shape)?.Line)),
        new("effects", static shape => EffectsOf(shape), static (to, from) => SetEffects(to, from), static shape => ShapeDetector.Describe(EffectsOf(shape))),
        new("scene3D", static shape => (shape as GroupShape)?.Format.Scene3D ?? FormatOf(shape)?.Scene3D, static (to, from) => SetScene(to, from), static shape => FormatOf(shape)?.Scene3D is null ? null : "set"),
        new("shape3D", static shape => FormatOf(shape)?.Shape3D, static (to, from) => Format(to).Shape3D = FormatOf(from)?.Shape3D, static shape => FormatOf(shape)?.Shape3D is null ? null : "set"),
        new("image", static shape => (shape as PictureFrame)?.Fill, static (to, from) => With<PictureFrame>(to, from, static (own, other) => own.Fill = other.Fill), static shape => (shape as PictureFrame)?.Image?.Id.ToString()),
        new("pictureLocks", static shape => (shape as PictureFrame)?.Locks, static (to, from) => With<PictureFrame>(to, from, static (own, other) => own.Locks = other.Locks)),
        new("style.table", static shape => (shape as Table)?.Style, static (to, from) => With<Table>(to, from, static (own, other) => own.Style = other.Style)),
        new("options.table", static shape => (shape as Table)?.Options, static (to, from) => With<Table>(to, from, static (own, other) => own.Options = other.Options)),
    ];

    /// <summary>Describes the value of a shape for a conflict.</summary>
    public string? ValueOf(Shape shape)
    {
        return Describe is not null ? Describe(shape) : Convert.ToString(Get(shape), CultureInfo.InvariantCulture);
    }

    private static ShapeFormat? FormatOf(Shape shape)
    {
        return FormatQuery.FormatOf(shape) as ShapeFormat;
    }

    // A shape without a format of its own gets one.
    private static ShapeFormat Format(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.Format,
            Connector connector => connector.Format,
            PictureFrame picture => picture.Format,
            _ => throw new NotSupportedException("A shape of the kind " + shape.Kind + " has no format."),
        };
    }

    private static Fill? FillOf(Shape shape)
    {
        return shape is GroupShape group ? group.Format.Fill : FormatOf(shape)?.Fill;
    }

    private static void SetFill(Shape to, Shape from)
    {
        if (to is GroupShape group)
        {
            group.Format.Fill = FillOf(from);
        }
        else
        {
            Format(to).Fill = FillOf(from);
        }
    }

    private static EffectProperties? EffectsOf(Shape shape)
    {
        return shape is GroupShape group ? group.Format.Effects : FormatOf(shape)?.Effects;
    }

    private static void SetEffects(Shape to, Shape from)
    {
        if (to is GroupShape group)
        {
            group.Format.Effects = EffectsOf(from);
        }
        else
        {
            Format(to).Effects = EffectsOf(from);
        }
    }

    private static void SetScene(Shape to, Shape from)
    {
        if (to is GroupShape group)
        {
            group.Format.Scene3D = (from as GroupShape)?.Format.Scene3D;
        }
        else
        {
            Format(to).Scene3D = FormatOf(from)?.Scene3D;
        }
    }

    private static PowerSharp.Shapes.Geometry.ShapeGeometry? GeometryOf(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.Geometry,
            Connector connector => connector.Geometry,
            PictureFrame picture => picture.Geometry,
            _ => null,
        };
    }

    private static void SetGeometry(Shape to, Shape from)
    {
        With<AutoShape>(to, from, static (own, other) => own.Geometry = other.Geometry);
        With<Connector>(to, from, static (own, other) => own.Geometry = other.Geometry);
        With<PictureFrame>(to, from, static (own, other) => own.Geometry = other.Geometry);
    }

    private static PowerSharp.Themes.ShapeStyleReference? StyleOf(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.Style,
            Connector connector => connector.Style,
            PictureFrame picture => picture.Style,
            _ => null,
        };
    }

    private static void SetStyle(Shape to, Shape from)
    {
        With<AutoShape>(to, from, static (own, other) => own.Style = other.Style?.Copy());
        With<Connector>(to, from, static (own, other) => own.Style = other.Style?.Copy());
        With<PictureFrame>(to, from, static (own, other) => own.Style = other.Style?.Copy());
    }

    private static void With<T>(Shape to, Shape from, Action<T, T> copy)
        where T : Shape
    {
        if (to is T own && from is T other)
        {
            copy(own, other);
        }
    }

    // Each axis on its own, so that one side can move a shape to the right and the other down. Without a frame of its own on one side there is only the whole.
    private static void SetOffset(Shape to, Shape from, Func<Point2D, Point2D, Point2D> mix)
    {
        Point2D? other = from.DeclaredTransform?.Offset;
        SetTransform(to, own => new DeclaredTransform(own?.Offset is { } offset && other is { } point ? mix(offset, point) : other, own?.Extent, own?.Rotation, own?.FlipHorizontal, own?.FlipVertical));
    }

    private static void SetExtent(Shape to, Shape from, Func<Size2D, Size2D, Size2D> mix)
    {
        Size2D? other = from.DeclaredTransform?.Extent;
        SetTransform(to, own => new DeclaredTransform(own?.Offset, own?.Extent is { } extent && other is { } size ? mix(extent, size) : other, own?.Rotation, own?.FlipHorizontal, own?.FlipVertical));
    }

    private static void SetTransform(Shape to, Func<DeclaredTransform?, DeclaredTransform> change)
    {
        to.DeclaredTransform = change(to.DeclaredTransform);
    }
}

/// <summary>A property of a text body that a merge decides on its own.</summary>
/// <param name="Path">The path that the diff uses.</param>
/// <param name="Get">Gets the value.</param>
/// <param name="Copy">Copies the value from the second one.</param>
internal sealed record BodyProperty(string Path, Func<TextBodyProperties, object?> Get, Action<TextBodyProperties, TextBodyProperties> Copy)
{
    /// <summary>Gets the properties.</summary>
    public static IReadOnlyList<BodyProperty> All { get; } =
    [
        new("body.anchor", static body => body.Anchor, static (to, from) => to.Anchor = from.Anchor),
        new("body.anchorCenter", static body => body.AnchorCenter, static (to, from) => to.AnchorCenter = from.AnchorCenter),
        new("body.wrap", static body => body.Wrap, static (to, from) => to.Wrap = from.Wrap),
        new("body.verticalType", static body => body.VerticalType, static (to, from) => to.VerticalType = from.VerticalType),
        new("body.rotation", static body => body.Rotation, static (to, from) => to.Rotation = from.Rotation),
        new("body.insetLeft", static body => body.InsetLeft, static (to, from) => to.InsetLeft = from.InsetLeft),
        new("body.insetTop", static body => body.InsetTop, static (to, from) => to.InsetTop = from.InsetTop),
        new("body.insetRight", static body => body.InsetRight, static (to, from) => to.InsetRight = from.InsetRight),
        new("body.insetBottom", static body => body.InsetBottom, static (to, from) => to.InsetBottom = from.InsetBottom),
        new("body.columnCount", static body => body.ColumnCount, static (to, from) => to.ColumnCount = from.ColumnCount),
        new("body.columnSpacing", static body => body.ColumnSpacing, static (to, from) => to.ColumnSpacing = from.ColumnSpacing),
        new("body.autofit", static body => body.Autofit, static (to, from) => to.Autofit = from.Autofit),
    ];
}
