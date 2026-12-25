// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Animation;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering;

/// <summary>
/// What elements look like instead of how the presentation declares them (FR-SCN-430). The scene is built with it and the presentation stays as it is. It is the one way in which a scene is changed: the state of the animations of a slide becomes such overrides, too
/// (<see cref="FromAnimationState"/>).
/// </summary>
/// <remarks>The dictionary is not copied. Do not change it while a session has these overrides: pages that are built later, perhaps on other threads, would show the change.</remarks>
/// <param name="Elements">The changes by element. A ref that addresses no shape that is drawn has no effect. A shape of a layout or master is changed on every page that shows it.</param>
/// <param name="MediaTime">The time in the videos whose frame takes the place of the poster (FR-SCN-431), or <see langword="null"/> for the posters. It needs <see cref="SceneContributors.VideoFrames"/>.</param>
public sealed record SceneOverrides(IReadOnlyDictionary<ElementRef, ElementOverride> Elements, TimeSpan? MediaTime = null)
{
    /// <summary>Gets the overrides that change nothing.</summary>
    public static SceneOverrides Empty { get; } = new(ReadOnlyDictionary<ElementRef, ElementOverride>.Empty);

    /// <summary>Gets the changes by element.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public IReadOnlyDictionary<ElementRef, ElementOverride> Elements
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(Elements));
    } = PageLayoutChecks.NotNull(Elements, nameof(Elements));

    /// <summary>Gets the time in the videos, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public TimeSpan? MediaTime
    {
        get;
        init => field = Check(value, nameof(MediaTime));
    } = Check(MediaTime, nameof(MediaTime));

    /// <summary>Gets the effects that run, for the diagnostics of what cannot be drawn.</summary>
    internal IReadOnlyList<RunningEffect> RunningEffects { get; init; } = [];

    /// <summary>Makes the overrides that draw a slide at a moment of its animations, as <see cref="RenderOptions.AnimationState"/> does.</summary>
    /// <param name="slide">The slide that the state belongs to.</param>
    /// <param name="state">The state.</param>
    /// <returns>One override for each animated shape. Nothing of the state is lost: each one holds it in <see cref="ElementOverride.Animation"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="slide"/> belongs to no presentation.</exception>
    public static SceneOverrides FromAnimationState(Slide slide, SlideAnimationState state)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(state);
        var page = ElementRef.Of(slide);
        var elements = new Dictionary<ElementRef, ElementOverride>(state.Shapes.Count);
        foreach ((uint id, TargetAnimationState shape) in state.Shapes)
        {
            elements.Add(page.Append(RefStep.Shape(id)), new ElementOverride { Animation = shape });
        }

        return new SceneOverrides(elements) { RunningEffects = state.RunningEffects };
    }

    /// <summary>Adds the state of the animations of a slide. An element that has a state already keeps it.</summary>
    internal SceneOverrides With(SceneOverrides animation)
    {
        var elements = new Dictionary<ElementRef, ElementOverride>(animation.Elements);
        foreach ((ElementRef element, ElementOverride own) in Elements)
        {
            elements[element] = own.Animation is null && elements.TryGetValue(element, out ElementOverride? animated) ? own with { Animation = animated.Animation } : own;
        }

        return this with { Elements = elements, RunningEffects = animation.RunningEffects };
    }

    private static TimeSpan? Check(TimeSpan? value, string name)
    {
        return value < TimeSpan.Zero ? throw new ArgumentOutOfRangeException(name, value, "The time in the videos must not be negative.") : value;
    }
}

/// <summary>What one element looks like instead of how it is declared (FR-SCN-430). A value that is <see langword="null"/> changes nothing.</summary>
/// <param name="Visible">Whether the element is drawn. <see langword="true"/> draws a hidden one, too.</param>
/// <param name="Transform">
/// A transform in points about the center of the element along the edges of the slide. It comes on top of the declared place and rotation, and a group takes its shapes with it.
/// </param>
/// <param name="Opacity">The opacity of the element as a whole, from 0 to 1.</param>
/// <param name="FillColor">The color that the shape is filled with in place of its fill, whatever kind that is. Its alpha counts.</param>
/// <param name="LineColor">The color of the line in place of its paint. A shape without a line gets none.</param>
/// <param name="Reveal">How much of the text of the shape is seen.</param>
public sealed record ElementOverride(bool? Visible = null, Matrix3x2? Transform = null, float? Opacity = null, ColorF? FillColor = null, ColorF? LineColor = null, TextReveal? Reveal = null)
{
    /// <summary>Gets the transform about the center, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set has a component that is not finite.</exception>
    public Matrix3x2? Transform
    {
        get;
        init => field = Check(value, nameof(Transform));
    } = Check(Transform, nameof(Transform));

    /// <summary>Gets the opacity, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is outside 0 to 1.</exception>
    public float? Opacity
    {
        get;
        init => field = TextReveal.CheckUnit(value, nameof(Opacity));
    } = TextReveal.CheckUnit(Opacity, nameof(Opacity));

    /// <summary>
    /// Gets the state of the element at a moment of the animations of its slide, or <see langword="null"/>. It can hold what the other members cannot: filters, ranges of text and the parts of charts and diagrams. The other members apply on top of it.
    /// </summary>
    public TargetAnimationState? Animation { get; init; }

    private static Matrix3x2? Check(Matrix3x2? value, string name)
    {
        return value is not { } matrix || (float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M21) && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32))
            ? value
            : throw new ArgumentOutOfRangeException(name, value, "The components of the transform must be finite.");
    }
}

/// <summary>How much of a text is seen (FR-SCN-430). The text is laid out as a whole, so that what is not seen yet keeps its room.</summary>
/// <param name="Unit">The parts that come in one by one.</param>
/// <param name="VisibleCount">How many parts from the start of the text are seen.</param>
/// <param name="InProgressOpacity">The opacity of the part after them, from 0 to 1, or <see langword="null"/> when it is not seen.</param>
public sealed record TextReveal(TextRevealUnit Unit, int VisibleCount, float? InProgressOpacity = null)
{
    /// <summary>Gets the parts that come in one by one.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public TextRevealUnit Unit
    {
        get;
        init => field = PageLayoutChecks.Defined(value, nameof(Unit));
    } = PageLayoutChecks.Defined(Unit, nameof(Unit));

    /// <summary>Gets how many parts are seen.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public int VisibleCount
    {
        get;
        init => field = CheckCount(value, nameof(VisibleCount));
    } = CheckCount(VisibleCount, nameof(VisibleCount));

    /// <summary>Gets the opacity of the part after those that are seen, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is outside 0 to 1.</exception>
    public float? InProgressOpacity
    {
        get;
        init => field = CheckUnit(value, nameof(InProgressOpacity));
    } = CheckUnit(InProgressOpacity, nameof(InProgressOpacity));

    internal static float? CheckUnit(float? value, string name)
    {
        return value is null or (>= 0 and <= 1) ? value : throw new ArgumentOutOfRangeException(name, value, "The opacity must be from 0 to 1.");
    }

    private static int CheckCount(int value, string name)
    {
        return value >= 0 ? value : throw new ArgumentOutOfRangeException(name, value, "The number of parts must not be negative.");
    }
}

/// <summary>The parts of a text that a <see cref="TextReveal"/> counts.</summary>
public enum TextRevealUnit
{
    /// <summary>Paragraphs, empty ones too, so that the count is the index of the first paragraph that is not seen.</summary>
    Paragraph,

    /// <summary>Words. Signs around a word are a part of their own, as in the animations of PowerPoint.</summary>
    Word,

    /// <summary>Letters as a reader sees them, without white space.</summary>
    Letter,
}
