// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The state of a splitter bar of the normal view (<c>p:normalViewPr@vertBarState</c> and <c>@horzBarState</c>,
/// <c>ST_SplitterBarState</c>, spec 07 FR-DOM-241, SR-DOM-091). The default of both bars is <see cref="Restored"/>.
/// </summary>
public enum SplitterBarState
{
    /// <summary>The pane the bar controls is collapsed (<c>minimized</c>).</summary>
    Minimized = 0,

    /// <summary>The pane has the size it had before (<c>restored</c>).</summary>
    Restored = 1,

    /// <summary>The pane fills the window (<c>maximized</c>).</summary>
    Maximized = 2,
}
