// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What the overrides of the scene (FR-SCN-430) and the state of the animations, which are overrides too, do to the scene of a page (spec 20 section 6.12). It finds the state of a shape and puts the shape, a part of it or a range of its text in the scopes that make it look so. A page without a state has none, and nothing is
/// drawn otherwise than before (RR-ANI-001). It reads the model only (RR-ANI-015).
/// </summary>
internal sealed partial class AnimatedSceneBuilder
{
    private readonly PageBuildState _page;
    private readonly SceneOverrides _overrides;
    private readonly Dictionary<Shape, ElementOverride?> _found = new(ReferenceEqualityComparer.Instance);
    private readonly SizeF _slide;
    private Matrix3x2 _place = Matrix3x2.Identity;

    private AnimatedSceneBuilder(PageBuildState page, SceneOverrides overrides)
    {
        _page = page;
        _overrides = overrides;
        _slide = PageGeometry.GetSize(page.Request);
    }

    /// <summary>Gets the matrix that the animations of the shapes around the current place make together.</summary>
    internal Matrix3x2 Place => _place;

    /// <summary>Gets whether a text has another color than its own.</summary>
    internal bool HasTextColors => _overrides.Elements.Values.Any(static change => change.Animation is { } shape && (GetText(shape.Colors) is not null || shape.TextRanges.Any(static range => GetText(range.Colors) is not null) || shape.Elements.Any(static part => GetText(part.Colors) is not null)));

    /// <summary>Gets what changes the elements of a page, or <see langword="null"/> for a page that shows them as declared.</summary>
    internal static AnimatedSceneBuilder? Of(PageBuildState page)
    {
        // A part of a slide has a state of its own: the transition begins or ends with the shapes at rest.
        PageBuildRequest request = page.Request;
        SlideAnimationState? shown = request.Part is { } part ? part.Animation : page.Options.AnimationState;
        SceneOverrides? overrides = request.Part is null ? page.Options.Overrides : null;
        if (shown is not null && request is { Page.Kind: ScenePageKind.Slide, Source: Slide { Owner: not null } slide, Shape: null, ZoomPath.Count: 0 })
        {
            var animation = SceneOverrides.FromAnimationState(slide, shown);
            overrides = overrides?.With(animation) ?? animation;
        }

        return overrides is { Elements.Count: > 0 } ? new AnimatedSceneBuilder(page, overrides) : null;
    }

    /// <summary>Gets the state of a shape, or <see langword="null"/> when no animation changes how it looks (RR-ANI-002).</summary>
    internal TargetAnimationState? Find(Shape shape)
    {
        return FindOverride(shape)?.Animation is { IsStatic: false } state ? state : null;
    }

    /// <summary>Gets what changes a shape, or <see langword="null"/> when it looks as declared. A shape of a layout or master has a ref of its own.</summary>
    internal ElementOverride? FindOverride(Shape shape)
    {
        if (!_found.TryGetValue(shape, out ElementOverride? change))
        {
            change = ElementRef.TryOf(shape, out ElementRef? reference) ? _overrides.Elements.GetValueOrDefault(reference) : null;
            _found.Add(shape, change);
        }

        return change;
    }

    /// <summary>Tells whether a shape or one in it is changed, so that it does not look the same as in other sessions and is not drawn from what pages share.</summary>
    internal bool IsChanged(Shape shape)
    {
        return FindOverride(shape) is not null || (shape is GroupShape group && group.Shapes.Any(IsChanged));
    }

    /// <summary>Tells whether nothing is seen of a shape.</summary>
    internal bool IsHidden(Shape shape)
    {
        return FindOverride(shape) is { Visible: false } or { Opacity: 0 } || IsHidden(Find(shape));
    }

    /// <summary>Tells whether one can see through a shape because of its opacity or a filter, or because of those of a group around it.</summary>
    internal bool IsTranslucent(Shape shape)
    {
        for (Shape? at = shape; at is not null; at = at.FindAncestor<GroupShape>())
        {
            if (FindOverride(at) is { } change && (change.Opacity < 1 || change.Animation is { Opacity: < 1 } or { Filter.Progress: < 1 } or { Background.Opacity: < 1 } or { Background.Filter.Progress: < 1 }))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether nothing is seen of a target, so that it is not drawn at all.</summary>
    internal static bool IsHidden(AnimatedState? state)
    {
        return state is not null && (!state.IsVisible || !(state.Opacity > 0) || state.Filter is { Progress: <= 0 } || state.ScaleX == 0 || state.ScaleY == 0);
    }

    /// <summary>Opens what changes a shape until the scope ends: its override and in it the state of its animations.</summary>
    /// <param name="element">The shape.</param>
    internal static AnimatedScope OpenShape(ElementContext element)
    {
        if (element.Page.Animation is not { } animation || animation.FindOverride(element.Shape) is not { } change)
        {
            return new AnimatedScope(null, EmissionScope.Open(element.Builder), default);
        }

        var scope = new AnimatedScope(animation, EmissionScope.Open(element.Builder), animation._place);
        Vector2 center = GetCenter(element);
        if (OverrideApplier.GetMotion(change, center) is { } motion)
        {
            animation.Push(motion);
        }

        OverrideApplier.OpenOpacity(change, element);
        if (animation.Find(element.Shape) is { } state)
        {
            animation.Apply(state, center, element, static element => GetBox(element));
        }

        return scope;
    }

    /// <summary>Opens what a state puts around a shape until the scope ends.</summary>
    /// <param name="element">The shape.</param>
    /// <param name="state">Its state, or <see langword="null"/>.</param>
    internal static AnimatedScope Open(ElementContext element, AnimatedState? state)
    {
        if (state is null || element.Page.Animation is not { } animation)
        {
            return new AnimatedScope(null, EmissionScope.Open(element.Builder), default);
        }

        return animation.Open(state, GetCenter(element), element, static element => GetBox(element));
    }

    private static Vector2 GetCenter(ElementContext element)
    {
        return Vector2.Transform(new Vector2(element.Size.Width / 2, element.Size.Height / 2), element.Transform);
    }

    private AnimatedScope Open<T>(AnimatedState state, Vector2 center, T target, Func<T, RectangleF> getBox)
    {
        var scope = new AnimatedScope(this, EmissionScope.Open(_page.Builder), _place);
        Apply(state, center, target, getBox);
        return scope;
    }

    private void Apply<T>(AnimatedState state, Vector2 center, T target, Func<T, RectangleF> getBox)
    {
        Matrix3x2 motion = GetMotion(state, center);
        if (!motion.IsIdentity)
        {
            Push(motion);
        }

        OpenLayers(state, target, getBox);
    }

    private void Push(Matrix3x2 motion)
    {
        _page.Builder.PushTransform(motion);
        _place = motion * _place;
    }

    /// <summary>Closes what a state opened.</summary>
    internal readonly ref struct AnimatedScope(AnimatedSceneBuilder? animation, EmissionScope scope, Matrix3x2 place) : IDisposable
    {
        private readonly EmissionScope _scope = scope;

        public void Dispose()
        {
            _scope.Dispose();
            if (animation is not null)
            {
                animation._place = place;
            }
        }
    }
}
