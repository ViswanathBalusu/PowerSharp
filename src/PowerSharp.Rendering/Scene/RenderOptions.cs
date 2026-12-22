// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Rendering;

/// <summary>
/// The settings that decide what the pages of a <see cref="RenderSession"/> show (spec 24 section 3.3). They mean the same for every
/// output format; the settings of one format are in the options of its exporter (FR-SCN-363).
/// </summary>
/// <remarks>The record is immutable and every property checks its value when it is set; change a copy with a <c>with</c> expression.</remarks>
public sealed record RenderOptions
{
    /// <summary>Gets what the pages show (spec 24 section 3.3). The default is <see cref="SlidePageLayout.Default"/>, one page for each slide.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public PageLayoutOptions PageLayout
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(PageLayout));
    } = SlidePageLayout.Default;

    /// <summary>Gets a value that tells whether hidden slides are among the pages (FR-SCN-004). The default is <see langword="false"/>.</summary>
    public bool IncludeHiddenSlides { get; init; }

    /// <summary>Gets a value that tells whether hidden shapes are drawn (FR-SCN-046). The default is <see langword="false"/>.</summary>
    public bool RenderHiddenShapes { get; init; }

    /// <summary>
    /// Gets a value that tells whether placeholders without content are drawn with their fill, outline and prompt text, as an editor shows
    /// them (FR-SCN-044). The default is <see langword="false"/>.
    /// </summary>
    public bool RenderEmptyPlaceholders { get; init; }

    /// <summary>Gets the colors that pages are drawn in. The default is <see cref="OutputColorMode.Color"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of the enumeration.</exception>
    public OutputColorMode ColorMode
    {
        get;
        init
        {
            if (value is not (OutputColorMode.Color or OutputColorMode.Grayscale or OutputColorMode.BlackAndWhite))
            {
                throw new ArgumentOutOfRangeException(nameof(ColorMode), value, "The color mode is not defined.");
            }

            field = value;
        }
    }

    /// <summary>Gets the most content that a page may have. The default is <see cref="SceneLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public SceneLimits Limits
    {
        get;
        init => field = PageLayoutChecks.NotNull(value, nameof(Limits));
    } = SceneLimits.Default;

    /// <summary>
    /// Gets the sink that receives the diagnostics of the session, or <see langword="null"/> (the default) to report nothing. Pages can be
    /// built on several threads: the sink is called for one diagnostic at a time, on the thread that builds the page.
    /// </summary>
    public IDiagnosticsSink? Diagnostics { get; init; }
}
