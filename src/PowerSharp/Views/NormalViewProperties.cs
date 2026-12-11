// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp;

/// <summary>
/// The properties of the normal view (<c>p:normalViewPr</c>, <c>CT_NormalViewProperties</c> of ECMA-376 part 1 section 19.2.2,
/// spec 07 section 4.13, FR-DOM-241, SR-DOM-091): the splitter bars, the outline icons and the regions the panes return to.
/// </summary>
/// <remarks>
/// Every setting is a nullable declared value with an <c>Effective…</c> counterpart for the schema default (AP3).
/// </remarks>
public sealed class NormalViewProperties : ModelNode
{
    private bool? _showOutlineIcons;
    private bool? _snapVerticalSplitter;
    private SplitterBarState? _verticalBarState;
    private SplitterBarState? _horizontalBarState;
    private bool? _preferSingleView;
    private RestoredRegion? _restoredLeft;
    private RestoredRegion? _restoredTop;

    /// <summary>Initializes properties that declare nothing.</summary>
    public NormalViewProperties()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>showOutlineIcons</c>: whether the outline pane shows the slide and animation icons.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? ShowOutlineIcons
    {
        get => _showOutlineIcons;
        set => ModelProperty.Set(this, ref _showOutlineIcons, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>snapVertSplitter</c>: whether the vertical splitter snaps to preset positions.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? SnapVerticalSplitter
    {
        get => _snapVerticalSplitter;
        set => ModelProperty.Set(this, ref _snapVerticalSplitter, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>vertBarState</c>: the state of the vertical splitter bar. <see langword="null"/> when
    /// undeclared; the schema default is <see cref="SplitterBarState.Restored"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="SplitterBarState"/>.</exception>
    public SplitterBarState? VerticalBarState
    {
        get => _verticalBarState;
        set
        {
            if (value is { } state)
            {
                ModelProperty.ThrowIfUndefined(state, nameof(value));
            }

            ModelProperty.Set(this, ref _verticalBarState, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>horzBarState</c>: the state of the horizontal splitter bar. <see langword="null"/> when
    /// undeclared; the schema default is <see cref="SplitterBarState.Restored"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="SplitterBarState"/>.</exception>
    public SplitterBarState? HorizontalBarState
    {
        get => _horizontalBarState;
        set
        {
            if (value is { } state)
            {
                ModelProperty.ThrowIfUndefined(state, nameof(value));
            }

            ModelProperty.Set(this, ref _horizontalBarState, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>preferSingleView</c>: whether the editor prefers the single pane layout.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? PreferSingleView
    {
        get => _preferSingleView;
        set => ModelProperty.Set(this, ref _preferSingleView, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>p:restoredLeft</c>: the width the left pane returns to. <see langword="null"/> when the
    /// file declares no region.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than 0 or more than 100 percent.</exception>
    public RestoredRegion? RestoredLeft
    {
        get => _restoredLeft;
        set
        {
            ThrowIfSizeOutOfRange(value, nameof(value));
            ModelProperty.Set(this, ref _restoredLeft, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>p:restoredTop</c>: the height the top pane returns to. <see langword="null"/> when the
    /// file declares no region.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is less than 0 or more than 100 percent.</exception>
    public RestoredRegion? RestoredTop
    {
        get => _restoredTop;
        set
        {
            ThrowIfSizeOutOfRange(value, nameof(value));
            ModelProperty.Set(this, ref _restoredTop, value);
        }
    }

    /// <summary>Gets <see cref="ShowOutlineIcons"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveShowOutlineIcons => _showOutlineIcons ?? true;

    /// <summary>Gets <see cref="SnapVerticalSplitter"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveSnapVerticalSplitter => _snapVerticalSplitter ?? false;

    /// <summary>Gets <see cref="VerticalBarState"/>, or <see cref="SplitterBarState.Restored"/> when it is undeclared.</summary>
    public SplitterBarState EffectiveVerticalBarState => _verticalBarState ?? SplitterBarState.Restored;

    /// <summary>Gets <see cref="HorizontalBarState"/>, or <see cref="SplitterBarState.Restored"/> when it is undeclared.</summary>
    public SplitterBarState EffectiveHorizontalBarState => _horizontalBarState ?? SplitterBarState.Restored;

    /// <summary>Gets <see cref="PreferSingleView"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectivePreferSingleView => _preferSingleView ?? false;

    /// <inheritdoc/>
    internal override string DiagnosticName => "NormalViewProperties";

    private static void ThrowIfSizeOutOfRange(RestoredRegion? region, string paramName)
    {
        if (region is { Size.Units: < 0 or > Ratio.UnitsPerWhole })
        {
            throw new ArgumentOutOfRangeException(paramName, region.Value.Size, "The size of a restored region must be between 0 and 100 percent.");
        }
    }
}
