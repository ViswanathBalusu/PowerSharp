// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>
/// Draws the frames between two slides (T30.22.03, FR-WEB-326): <see cref="TransitionComposer"/> puts them together from the slide that leaves, as it looks at last, and the slide that comes, as it looks at first. The two are built once for all
/// frames of a transition.
/// </summary>
internal sealed class TransitionFrameRenderer
{
    private readonly FrameRenderer _renderer;
    private readonly bool _reducedMotion;
    private SlideSchedule? _incoming;
    private DisplayList? _before;
    private DisplayList? _after;
    private TransitionComposeOptions? _options;

    /// <summary>Creates the renderer of a show.</summary>
    /// <param name="renderer">Builds the slides.</param>
    /// <param name="reducedMotion">Whether transitions that move are fades.</param>
    public TransitionFrameRenderer(FrameRenderer renderer, bool reducedMotion)
    {
        _renderer = renderer;
        _reducedMotion = reducedMotion;
    }

    /// <summary>Gets the color of the page of the slide that comes, or <see langword="null"/> when no transition is drawn.</summary>
    public ColorF? PageColor => _after?.Background;

    /// <summary>Composes a frame.</summary>
    /// <param name="outgoing">The slide before, or <see langword="null"/> for the first one, which comes out of black.</param>
    /// <param name="incoming">The slide that comes.</param>
    /// <param name="frame">The frame, which has the progress of the transition.</param>
    /// <param name="ct">Cancels the building.</param>
    public DisplayList Compose(SlideSchedule? outgoing, SlideSchedule incoming, AnimationFrame frame, CancellationToken ct)
    {
        if (!ReferenceEquals(_incoming, incoming) || _before is null || _after is null)
        {
            _after = _renderer.Build(incoming.Slide, frame.State, ct);
            _before = outgoing is null
                ? new DisplayListBuilder(_after.PageSize, _after.Info, TransitionFrame.Black).Build()
                : _renderer.Build(outgoing.Slide, outgoing.GetState(outgoing.Settled), ct);
            _options = GetOptions(outgoing, incoming, ct);
            _incoming = incoming;
        }

        return TransitionComposer.Compose(incoming.Timeline.Transition, frame.TransitionProgress!.Value, _before, _after, _options);
    }

    /// <summary>Forgets the slides, so that no more than the frames of one slide are kept.</summary>
    public void Clear()
    {
        (_incoming, _before, _after, _options) = (null, null, null, null);
    }

    private TransitionComposeOptions GetOptions(SlideSchedule? outgoing, SlideSchedule incoming, CancellationToken ct)
    {
        var options = new TransitionComposeOptions { ReducedMotion = _reducedMotion };
        EffectiveTransition transition = incoming.Timeline.Transition;
        if (transition.Kind != TransitionKind.Morph || outgoing is null || _reducedMotion)
        {
            return options;
        }

        MorphGranularity granularity = transition.Options is MorphOptions morph ? morph.Granularity : MorphGranularity.ByObject;
        return options with { Morph = MorphScene.Create(_renderer.Session, outgoing.Slide, incoming.Slide, granularity, ct) };
    }
}
