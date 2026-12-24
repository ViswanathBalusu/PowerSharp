// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes.Effective;

/// <summary>
/// Resolves the effective frame of a shape (spec 09 section 6.1, IR-SHP-009, FR-SHP-051, T09.06.01): one resolution chain for each component of
/// the transform, walked from the shape over its layout placeholder and its master placeholder to zero or <see langword="false"/>; and, with those
/// frames, the local-to-slide transform of the shape (section 6.2, FR-SHP-053).
/// </summary>
/// <remarks>
/// <para>
/// The placeholder levels are those of <see cref="ChainLevels"/> (FR-DOM-106). They are empty for the placeholders of slides until a slide has a
/// link to its layout (T07.09.01); nothing here changes when it gets one. The constructor takes the levels, so that a test can supply the layout.
/// </para>
/// <para>
/// The frame and the transform are property groups of <see cref="EffectiveCache"/>: any mutation of the presentation makes them stale
/// (FR-ARC-031), concurrent readers of an unmodified presentation are safe (FR-ARC-070) and reading a current one allocates nothing. The instance
/// is immutable.
/// </para>
/// <para>
/// The components of one frame may come from several levels, and a frame reports one. It is the strongest level that declares any component, so
/// <see cref="SourceLevel.Declared"/> means that the shape has a transform of its own, perhaps a partial one. <see cref="Offset"/> and the other
/// chains tell the level of each component, and explain it (<see cref="ResolutionChain{TContext, T}.Explain"/>).
/// </para>
/// </remarks>
internal sealed class EffectiveFrameResolver : IShapeFrameSource
{
    private readonly EffectiveGroup<Shape, EffectiveValue<ShapeFrame>> _frame;
    private readonly EffectiveGroup<Shape, ShapeTransform> _localToSlide;

    // Whether a shape that is no placeholder has no level but its own.
    private readonly bool _followsPlaceholders;

    /// <summary>Initializes a resolver.</summary>
    /// <param name="placeholderLevels">The levels that follow the shape itself, strongest first.</param>
    internal EffectiveFrameResolver(ReadOnlySpan<LevelProvider<Shape, Shape>> placeholderLevels)
    {
        LevelProvider<Shape, Shape>[] levels = ChainLevels.ShapeThen(placeholderLevels);
        _followsPlaceholders = placeholderLevels == ChainLevels.Placeholders;
        Offset = ResolutionChain.Create(
            "offset",
            levels,
            ResolutionChain.Nullable(static (Shape shape) => shape is GroupShape group ? group.DeclaredGroupTransform?.Offset : shape.DeclaredTransform?.Offset),
            default(Point2D));
        Extent = ResolutionChain.Create(
            "extent",
            levels,
            ResolutionChain.Nullable(static (Shape shape) => shape is GroupShape group ? group.DeclaredGroupTransform?.Extent : shape.DeclaredTransform?.Extent),
            default(Size2D));
        Rotation = ResolutionChain.Create(
            "rotation",
            levels,
            ResolutionChain.Nullable(static (Shape shape) => shape is GroupShape group ? group.DeclaredGroupTransform?.Rotation : shape.DeclaredTransform?.Rotation),
            Angle.Zero);
        FlipHorizontal = ResolutionChain.Create(
            "flipHorizontal",
            levels,
            ResolutionChain.Nullable(static (Shape shape) => shape is GroupShape group ? group.DeclaredGroupTransform?.FlipHorizontal : shape.DeclaredTransform?.FlipHorizontal),
            false);
        FlipVertical = ResolutionChain.Create(
            "flipVertical",
            levels,
            ResolutionChain.Nullable(static (Shape shape) => shape is GroupShape group ? group.DeclaredGroupTransform?.FlipVertical : shape.DeclaredTransform?.FlipVertical),
            false);
        Uncached = new UncachedFrames(this);
        _frame = new EffectiveGroup<Shape, EffectiveValue<ShapeFrame>>("frame", Resolve);
        _localToSlide = new EffectiveGroup<Shape, ShapeTransform>(
            "localToSlide",
            shape => TransformComposer.GetLocalToSlideTransform(shape, this, shape.Presentation?.EditDiagnostics));
    }

    /// <summary>Gets the resolver over the placeholder chain of the model, which the public members of <see cref="Shape"/> use.</summary>
    public static EffectiveFrameResolver Default { get; } = new(ChainLevels.Placeholders);

    /// <summary>Gets the frames as the model declares them now. The cached ones are kept per version, so inside a change batch they are those before it.</summary>
    public IShapeFrameSource Uncached { get; }

    /// <summary>Gets the chain of the offset (<c>a:off</c>).</summary>
    public ResolutionChain<Shape, Point2D> Offset { get; }

    /// <summary>Gets the chain of the extent (<c>a:ext</c>).</summary>
    public ResolutionChain<Shape, Size2D> Extent { get; }

    /// <summary>Gets the chain of the rotation (<c>rot</c>) as declared; the frame holds it normalized (FR-SHP-052).</summary>
    public ResolutionChain<Shape, Angle> Rotation { get; }

    /// <summary>Gets the chain of the horizontal flip (<c>flipH</c>).</summary>
    public ResolutionChain<Shape, bool> FlipHorizontal { get; }

    /// <summary>Gets the chain of the vertical flip (<c>flipV</c>).</summary>
    public ResolutionChain<Shape, bool> FlipVertical { get; }

    /// <summary>Returns the effective frame of a shape, from the cache when it is current.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The frame, the strongest level that declares a component of it and the shape of that level.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public EffectiveValue<ShapeFrame> Get(Shape shape)
    {
        return _frame.Get(shape);
    }

    /// <summary>Returns the local-to-slide transform of a shape, from the cache when it is current; composing it may report PS0904.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public ShapeTransform GetLocalToSlide(Shape shape)
    {
        return _localToSlide.Get(shape);
    }

    /// <inheritdoc/>
    public ShapeFrame GetFrame(Shape shape)
    {
        return Get(shape).Value;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A component that the group does not declare is zero, as PowerPoint reads a group without <c>a:chOff</c> or <c>a:chExt</c>: the children then
    /// keep their size and are placed from the corner of the group.
    /// </remarks>
    public Rect2D GetChildSpace(GroupShape group)
    {
        ArgumentNullException.ThrowIfNull(group);
        DeclaredGroupTransform? declared = group.DeclaredGroupTransform;
        return new Rect2D(declared?.ChildOffset ?? default, declared?.ChildExtent ?? default);
    }

    private static void Join<T>(in EffectiveValue<T> component, ref SourceLevel source, ref ModelNode? node)
    {
        // The members of SourceLevel run from the strongest level to the weakest.
        if (component.Source < source)
        {
            source = component.Source;
            node = component.SourceNode;
        }
    }

    private sealed class UncachedFrames(EffectiveFrameResolver resolver) : IShapeFrameSource
    {
        public ShapeFrame GetFrame(Shape shape)
        {
            return resolver.Resolve(shape).Value;
        }

        public Rect2D GetChildSpace(GroupShape group)
        {
            return resolver.GetChildSpace(group);
        }
    }

    private EffectiveValue<ShapeFrame> Resolve(Shape shape)
    {
        if (_followsPlaceholders && shape.Placeholder is null)
        {
            return ResolveOwn(shape);
        }

        EffectiveValue<Point2D> offset = Offset.Resolve(shape);
        EffectiveValue<Size2D> extent = Extent.Resolve(shape);
        EffectiveValue<Angle> rotation = Rotation.Resolve(shape);
        EffectiveValue<bool> flipHorizontal = FlipHorizontal.Resolve(shape);
        EffectiveValue<bool> flipVertical = FlipVertical.Resolve(shape);

        SourceLevel source = SourceLevel.BuiltInDefault;
        ModelNode? node = null;
        Join(offset, ref source, ref node);
        Join(extent, ref source, ref node);
        Join(rotation, ref source, ref node);
        Join(flipHorizontal, ref source, ref node);
        Join(flipVertical, ref source, ref node);

        var frame = new ShapeFrame(
            offset.Value.X,
            offset.Value.Y,
            extent.Value.Width,
            extent.Value.Height,
            rotation.Value,
            flipHorizontal.Value,
            flipVertical.Value);
        return new EffectiveValue<ShapeFrame>(frame, source, node);
    }

    // The frame of a shape that inherits nothing, which is nearly every shape: what the chains give, without going through them.
    private static EffectiveValue<ShapeFrame> ResolveOwn(Shape shape)
    {
        (Point2D? offset, Size2D? extent, Angle? rotation, bool? flipHorizontal, bool? flipVertical) = shape is GroupShape group
            ? group.DeclaredGroupTransform is { } own ? (own.Offset, own.Extent, own.Rotation, own.FlipHorizontal, own.FlipVertical) : default
            : shape.DeclaredTransform is { } declared ? (declared.Offset, declared.Extent, declared.Rotation, declared.FlipHorizontal, declared.FlipVertical) : default;
        bool isDeclared = offset is not null || extent is not null || rotation is not null || flipHorizontal is not null || flipVertical is not null;
        Point2D place = offset.GetValueOrDefault();
        Size2D size = extent.GetValueOrDefault();
        return new EffectiveValue<ShapeFrame>(
            new ShapeFrame(place.X, place.Y, size.Width, size.Height, rotation ?? Angle.Zero, flipHorizontal ?? false, flipVertical ?? false),
            isDeclared ? SourceLevel.Declared : SourceLevel.BuiltInDefault,
            isDeclared ? shape : null);
    }
}
