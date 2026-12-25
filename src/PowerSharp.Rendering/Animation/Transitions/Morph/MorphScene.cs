// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>
/// The two slides of a Morph transition with their matched shapes, ready to draw any moment between them (spec 20 section 6.11). Give it to <see cref="TransitionComposeOptions.Morph"/>, or ask it for the frames.
/// </summary>
/// <remarks>
/// The shapes are paired as <see cref="PowerSharp.Animation.Morph.MorphMatcher"/> does, and look as on the slides at rest: animations of the slides have no part. The scene needs its session for every frame. Several threads can compose frames of one scene at a time.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class MorphScene
{
    private readonly MorphComposer _composer;

    private MorphScene(MorphComposer composer)
    {
        _composer = composer;
    }

    /// <summary>Matches two slides and draws what is the same in all frames.</summary>
    /// <param name="session">The session of the presentation of both slides.</param>
    /// <param name="outgoing">The slide that leaves.</param>
    /// <param name="incoming">The slide that comes, which has the transition.</param>
    /// <param name="granularity">Whether texts are cross-faded as a whole or their words or characters move, as <see cref="MorphOptions.Granularity"/> of the transition says.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="session"/>, <paramref name="outgoing"/> or <paramref name="incoming"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A slide is not one of the presentation of the session.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="granularity"/> is not a member of the enumeration.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed after the session was created.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static MorphScene Create(RenderSession session, Slide outgoing, Slide incoming, MorphGranularity granularity = MorphGranularity.ByObject, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(outgoing);
        ArgumentNullException.ThrowIfNull(incoming);
        if (!Enum.IsDefined(granularity))
        {
            throw new ArgumentOutOfRangeException(nameof(granularity), granularity, "The granularity is not defined.");
        }

        return new MorphScene(new MorphComposer(session, outgoing, incoming, granularity, ct));
    }

    /// <summary>Draws the slides at a moment of the transition.</summary>
    /// <param name="progress">The part of its duration that has gone, from 0 to 1; the motion is eased.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The frame. It has the size of the slides.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="progress"/> is not from 0 to 1.</exception>
    /// <exception cref="InvalidOperationException">The presentation changed after the session was created.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public DisplayList Compose(double progress, CancellationToken ct = default)
    {
        if (!(progress >= 0 && progress <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(progress), progress, "The progress must be from 0 to 1.");
        }

        return _composer.Compose(progress, ct);
    }
}
