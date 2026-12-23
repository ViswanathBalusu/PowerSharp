// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What the state of the animations does to the scene of a slide (spec 20 section 6.12). It finds the state of a shape and puts the shape, a part of it or a range of its text in the scopes that make it look so. A page without a state has none, and nothing is
/// drawn otherwise than before (RR-ANI-001). It reads the model only (RR-ANI-015).
/// </summary>
internal sealed partial class AnimatedSceneBuilder
{
    private readonly PageBuildState _page;
    private readonly SlideAnimationState _state;
    private readonly SizeF _slide;
    private Matrix3x2 _place = Matrix3x2.Identity;
    private bool _isOpen;

    private AnimatedSceneBuilder(PageBuildState page, SlideAnimationState state)
    {
        _page = page;
        _state = state;
        _slide = PageGeometry.GetSize(page.Request);
    }

    /// <summary>Gets the matrix that the animations of the shapes around the current place make together.</summary>
    internal Matrix3x2 Place => _place;

    /// <summary>Gets whether a text has another color than its own.</summary>
    internal bool HasTextColors => _state.Shapes.Values.Any(static shape => GetText(shape.Colors) is not null || shape.TextRanges.Any(static range => GetText(range.Colors) is not null) || shape.Elements.Any(static part => GetText(part.Colors) is not null));

    /// <summary>Gets what animates a page, or <see langword="null"/> for a page that is no slide or shows it as declared.</summary>
    internal static AnimatedSceneBuilder? Of(PageBuildState page)
    {
        // A part of a slide has a state of its own: the transition begins or ends with the shapes at rest.
        SlideAnimationState? shown = page.Request.Part is { } part ? part.Animation : page.Options.AnimationState;
        return shown is { } state && page.Request is { Page.Kind: ScenePageKind.Slide, Source: Slide, Shape: null } ? new AnimatedSceneBuilder(page, state) : null;
    }

    /// <summary>Animates the shapes that follow, which are those of the slide itself, until the scope ends. The IDs of the layout and master are others.</summary>
    internal OwnShapesScope OpenOwnShapes()
    {
        _isOpen = true;
        return new OwnShapesScope(this);
    }

    /// <summary>Gets the state of a shape, or <see langword="null"/> when it looks as declared (RR-ANI-002).</summary>
    internal TargetAnimationState? Find(Shape shape)
    {
        return _isOpen && _state.Shapes.TryGetValue(shape.Id, out TargetAnimationState? state) && !state.IsStatic ? state : null;
    }

    /// <summary>Tells whether nothing is seen of a target, so that it is not drawn at all.</summary>
    internal static bool IsHidden(AnimatedState? state)
    {
        return state is not null && (!state.IsVisible || !(state.Opacity > 0) || state.Filter is { Progress: <= 0 } || state.ScaleX == 0 || state.ScaleY == 0);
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

        var center = Vector2.Transform(new Vector2(element.Size.Width / 2, element.Size.Height / 2), element.Transform);
        return animation.Open(state, center, element, static element => GetBox(element));
    }

    private AnimatedScope Open<T>(AnimatedState state, Vector2 center, T target, Func<T, RectangleF> getBox)
    {
        var scope = new AnimatedScope(this, EmissionScope.Open(_page.Builder), _place);
        Matrix3x2 motion = GetMotion(state, center);
        if (!motion.IsIdentity)
        {
            _page.Builder.PushTransform(motion);
            _place = motion * _place;
        }

        OpenLayers(state, target, getBox);
        return scope;
    }

    /// <summary>Ends the animation of the shapes of a slide.</summary>
    internal readonly struct OwnShapesScope(AnimatedSceneBuilder animation) : IDisposable
    {
        public void Dispose()
        {
            animation._isOpen = false;
        }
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
