// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// Decides which commands cannot change a pixel and counts the ones a <see cref="DisplayListBuilder"/> drops (spec 03 section 4,
/// FR-DLS-018).
/// </summary>
/// <remarks>
/// <para>
/// The rules are those of the requirement and nothing more, so that dropping never changes what is drawn and never depends on
/// the content of a paint:
/// </para>
/// <list type="bullet">
/// <item><description>A fill or stroke of a path without verbs draws nothing.</description></item>
/// <item><description>Every drawing command (fill, stroke, image, glyph run, <c>DrawList</c>) inside a clip whose bounds are empty
/// draws nothing. The bounds come from <see cref="BoundsTracker"/>: a clip path without verbs, or clips that do not overlap, give an
/// empty clip, while a layer with effects restarts the clip (a shadow can move content into the clip).</description></item>
/// <item><description>A layer with opacity 0 composites nothing, so the layer and everything it draws is dropped, nested layers and
/// clips included. Transform, tag, artifact and element scopes stay, and so do <c>Link</c> commands, because they position and
/// describe content without painting; a transform scope inside a hidden layer keeps the links that follow it in the right place.</description></item>
/// </list>
/// <para>
/// A dropped scope-opening command takes its closing command with it: the builder keeps the scope on its stack, marked dropped, so
/// that the balance is still checked, and omits both commands. The count has one unit for every command that was not recorded, the
/// opening and the closing command of a dropped scope included. Not thread-safe; each builder owns one filter.
/// </para>
/// </remarks>
internal sealed class NoOpFilter
{
    private int _hiddenLayers;
    private long _dropped;

    /// <summary>Gets the number of commands dropped since the last <see cref="Reset"/>.</summary>
    internal long Dropped => _dropped;

    /// <summary>Gets a value that tells whether the builder is inside a layer with opacity 0, where nothing is drawn.</summary>
    internal bool IsHidden => _hiddenLayers != 0;

    /// <summary>Tells whether a drawing command draws nothing because of where it is.</summary>
    /// <param name="bounds">The bounds tracker of the builder, which knows the clip.</param>
    /// <returns><see langword="true"/> inside a hidden layer or a clip whose bounds are empty.</returns>
    internal bool CannotDraw(BoundsTracker bounds)
    {
        return IsHidden || bounds.IsClipEmpty;
    }

    /// <summary>Tells whether filling or stroking a path draws nothing, wherever it is.</summary>
    /// <param name="path">The path.</param>
    /// <param name="bounds">The bounds tracker of the builder, which knows the clip.</param>
    /// <returns><see langword="true"/> for a path without verbs, or inside a hidden layer or an empty clip.</returns>
    internal bool CannotDraw(Path path, BoundsTracker bounds)
    {
        return path.IsEmpty || CannotDraw(bounds);
    }

    /// <summary>Counts one dropped command.</summary>
    internal void Drop()
    {
        if (_dropped < long.MaxValue)
        {
            _dropped++;
        }
    }

    /// <summary>Starts hiding what is drawn inside a layer that is dropped; the builder counts the dropped opening command.</summary>
    internal void EnterHiddenLayer()
    {
        _hiddenLayers++;
    }

    /// <summary>Stops hiding what was drawn inside a dropped layer; the builder counts the dropped closing command.</summary>
    internal void LeaveHiddenLayer()
    {
        _hiddenLayers--;
    }

    /// <summary>Adds the commands that a finished sub-list dropped, or that an imported list reports.</summary>
    /// <param name="count">The number of dropped commands.</param>
    internal void Add(long count)
    {
        _dropped = count > long.MaxValue - _dropped ? long.MaxValue : _dropped + count;
    }

    /// <summary>Forgets the count, for a builder that starts the next page or a sub-list that was finished.</summary>
    internal void Reset()
    {
        _dropped = 0;
        _hiddenLayers = 0;
    }
}
