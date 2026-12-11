// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp;

/// <summary>
/// How the presentation runs as a slide show (<c>p:showPr</c> of the presentation properties part, ECMA-376 part 1 section
/// 19.2.1, spec 07 section 4.14, FR-DOM-260, FR-DOM-261, SR-DOM-100, SR-DOM-101): the mode, the playback flags, the pen and
/// laser colors, the media controls and the range of slides. The presentation creates them and exposes them as
/// <see cref="Presentation.SlideShow"/>.
/// </summary>
/// <remarks>
/// <para>
/// The flags, the scroll bar and the restart interval are nullable declared values with <c>Effective…</c> counterparts for the
/// schema defaults (AP3). <see cref="Mode"/> and <see cref="Range"/> are never <see langword="null"/>: a file without
/// <c>p:present</c>, <c>p:browse</c> or <c>p:kiosk</c> is a <see cref="SlideShowMode.Presenter"/> show, and one without a range
/// runs <see cref="SlideShowRange.All"/> slides. <see cref="ShowScrollbar"/> applies to <see cref="SlideShowMode.Browsed"/> and
/// <see cref="KioskRestart"/> to <see cref="SlideShowMode.Kiosk"/>; the other mode's setting is kept, but not written.
/// </para>
/// <para>
/// The range may run a custom show of the presentation (<see cref="SlideShowRange.FromCustomShow"/>). Removing that show from
/// <see cref="Presentation.CustomShows"/> resets the range to <see cref="SlideShowRange.All"/> (FR-DOM-263).
/// </para>
/// </remarks>
public sealed class SlideShowSettings : ModelNode
{
    /// <summary>The largest kiosk restart interval, <c>uint.MaxValue</c> milliseconds (<c>p:kiosk@restart</c>).</summary>
    internal static readonly TimeSpan MaxKioskRestart = TimeSpan.FromTicks(uint.MaxValue * TimeSpan.TicksPerMillisecond);

    /// <summary>The kiosk restart interval of a file that declares none: 300,000 milliseconds.</summary>
    internal static readonly TimeSpan DefaultKioskRestart = TimeSpan.FromMinutes(5);

    private SlideShowMode _mode;
    private bool? _showScrollbar;
    private TimeSpan? _kioskRestart;
    private bool? _loop;
    private bool? _showNarration;
    private bool? _showAnimation;
    private bool? _useTimings;
    private ColorSpec? _penColor;
    private ColorSpec? _laserColor;
    private bool? _showMediaControls;
    private SlideShowRange _range;

    /// <summary>Initializes settings that declare nothing. The presentation creates them.</summary>
    internal SlideShowSettings()
    {
    }

    /// <summary>Gets or sets how the show runs; <see cref="SlideShowMode.Presenter"/> unless the file declares another mode.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="SlideShowMode"/>.</exception>
    public SlideShowMode Mode
    {
        get => _mode;
        set
        {
            ModelProperty.ThrowIfUndefined(value, nameof(value));
            ModelProperty.Set(this, ref _mode, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>p:browse@showScrollbar</c>: whether a browsed show has a scroll bar. Applies to
    /// <see cref="SlideShowMode.Browsed"/>. <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? ShowScrollbar
    {
        get => _showScrollbar;
        set => ModelProperty.Set(this, ref _showScrollbar, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>p:kiosk@restart</c>: how long a kiosk show waits without input before it restarts. Applies
    /// to <see cref="SlideShowMode.Kiosk"/>. <see langword="null"/> when undeclared; the schema default is 5 minutes. A file
    /// stores whole milliseconds; a writer truncates the value.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or more than 4,294,967,295 milliseconds.</exception>
    public TimeSpan? KioskRestart
    {
        get => _kioskRestart;
        set
        {
            if (value is { } interval && (interval < TimeSpan.Zero || interval > MaxKioskRestart))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The kiosk restart interval must be between 0 and 4294967295 milliseconds.");
            }

            ModelProperty.Set(this, ref _kioskRestart, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>loop</c>: whether the show loops until it is stopped. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? Loop
    {
        get => _loop;
        set => ModelProperty.Set(this, ref _loop, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>showNarration</c>: whether the show plays the recorded narration. <see langword="null"/>
    /// when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? ShowNarration
    {
        get => _showNarration;
        set => ModelProperty.Set(this, ref _showNarration, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>showAnimation</c>: whether the show plays the animations. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? ShowAnimation
    {
        get => _showAnimation;
        set => ModelProperty.Set(this, ref _showAnimation, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>useTimings</c>: whether the show advances with the recorded slide timings.
    /// <see langword="null"/> when undeclared; the schema default is <see langword="true"/>.
    /// </summary>
    public bool? UseTimings
    {
        get => _useTimings;
        set => ModelProperty.Set(this, ref _useTimings, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>p:penClr</c>: the color of the pen during the show, or <see langword="null"/> when the
    /// file declares none and the editor uses its own default.
    /// </summary>
    public ColorSpec? PenColor
    {
        get => _penColor;
        set => ModelProperty.Set(this, ref _penColor, value);
    }

    /// <summary>
    /// Gets or sets the declared laser pointer color (<c>p14:laserClr</c>, [MS-PPTX] 2.3), or <see langword="null"/> when the
    /// file declares none and the editor uses its own default.
    /// </summary>
    public ColorSpec? LaserColor
    {
        get => _laserColor;
        set => ModelProperty.Set(this, ref _laserColor, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>p14:showMediaCtrls</c>: whether the show displays the controls of audio and video.
    /// <see langword="null"/> when undeclared; the value assumed is <see langword="true"/>.
    /// </summary>
    public bool? ShowMediaControls
    {
        get => _showMediaControls;
        set => ModelProperty.Set(this, ref _showMediaControls, value);
    }

    /// <summary>Gets or sets the slides the show runs; <see cref="SlideShowRange.All"/> unless the file declares a range.</summary>
    /// <exception cref="ArgumentException">The value runs a custom show that is not a custom show of the presentation (FR-DOM-261), for example one that was removed. Nothing changes.</exception>
    public SlideShowRange Range
    {
        get => _range;
        set
        {
            if (value.Show is { } show && !ReferenceEquals(show.Presentation, Presentation))
            {
                throw new ArgumentException(
                    "The range runs the " + show.DiagnosticName + ", which is not a custom show of this presentation (FR-DOM-261).",
                    nameof(value));
            }

            ModelProperty.Set(this, ref _range, value);
        }
    }

    /// <summary>Gets <see cref="ShowScrollbar"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveShowScrollbar => _showScrollbar ?? true;

    /// <summary>Gets <see cref="KioskRestart"/>, or 5 minutes when it is undeclared.</summary>
    public TimeSpan EffectiveKioskRestart => _kioskRestart ?? DefaultKioskRestart;

    /// <summary>Gets <see cref="Loop"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveLoop => _loop ?? false;

    /// <summary>Gets <see cref="ShowNarration"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveShowNarration => _showNarration ?? false;

    /// <summary>Gets <see cref="ShowAnimation"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveShowAnimation => _showAnimation ?? true;

    /// <summary>Gets <see cref="UseTimings"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveUseTimings => _useTimings ?? true;

    /// <summary>Gets <see cref="ShowMediaControls"/>, or <see langword="true"/> when it is undeclared.</summary>
    public bool EffectiveShowMediaControls => _showMediaControls ?? true;

    /// <inheritdoc/>
    internal override string DiagnosticName => "SlideShowSettings";
}
