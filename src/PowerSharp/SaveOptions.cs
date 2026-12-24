// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Resources;
using PowerSharp.Security;
using PowerSharp.Vba;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Save</c> and <c>Presentation.SaveAsync</c> (spec 01 section 7, spec 07 section 4).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Format-specific options are composed
/// into it, not inherited. The cancellation token of a save is a method parameter, not an option.
/// </para>
/// </remarks>
public sealed record SaveOptions : OptionsBase
{
    /// <summary>
    /// Gets the clock of the save. Library code reads time only through it (spec 01 section 7); tests pass a
    /// fixed provider. The default is <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets a value that tells whether saving sets the modified timestamp (and last-modified-by) of the core
    /// properties from <see cref="TimeProvider"/>. The default is <see langword="false"/>: saving never invents
    /// timestamps, so saving an unchanged presentation again produces the same bytes (IR-ARC-009).
    /// </summary>
    public bool UpdateModifiedTime { get; init; }

    /// <summary>
    /// Gets the name that saving gives the last-modified-by core property when <see cref="UpdateModifiedTime"/> is set, or
    /// <see langword="null"/> (the default) to leave that property as it is: the library has no user of its own to name, so the
    /// caller says who saves (FR-DOM-188). It has no effect without <see cref="UpdateModifiedTime"/>.
    /// </summary>
    public string? LastModifiedBy { get; init; }

    /// <summary>
    /// Gets a value that tells whether saving adds one to the revision core property (FR-DOM-188). The default is
    /// <see langword="false"/>: saving never changes the revision on its own. A missing or non-numeric revision counts as 0.
    /// </summary>
    public bool IncrementRevision { get; init; }

    /// <summary>
    /// Gets whether saving recomputes the statistics, the heading pairs and the titles of parts of the extended properties
    /// (FR-DOM-182). The default is <see cref="StatisticsPolicy.UpdateIfModified"/>.
    /// </summary>
    public StatisticsPolicy Statistics { get; init; } = StatisticsPolicy.UpdateIfModified;

    /// <summary>
    /// Gets the options of writing the VBA project of the presentation (spec 33 IR-VBA-003). The default is
    /// <see cref="VbaWriteOptions.Default"/>.
    /// </summary>
    public VbaWriteOptions Vba { get; init; } = VbaWriteOptions.Default;

    /// <summary>
    /// Gets the diagnostics settings of the save: the sink, severity filtering, caps, suppression, overrides, abort
    /// threshold and telemetry (spec 05 section 3.1). The default is <see cref="DiagnosticsOptions.Default"/>, which
    /// discards diagnostics.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>
    /// Gets the optional save-time layout services: text fit, SmartArt layout, chart and equation snapshots,
    /// thumbnails, font embedding and image processing (spec 01 section 3.2, IR-ARC-008). The default is
    /// <see cref="LayoutServices.None"/>, which has no service; writers then keep the declared values and mark
    /// dependent caches stale.
    /// </summary>
    public LayoutServices Layout { get; init; } = LayoutServices.None;

    /// <summary>
    /// Gets the options of saving charts: what is written as the fallback of an extended chart, whether stale caches are refreshed and whether the style
    /// parts of a new chart are written (spec 16 section 3.19, IR-CHM-005). The default is <see cref="ChartSaveOptions.Default"/>.
    /// </summary>
    public ChartSaveOptions Charts { get; init; } = ChartSaveOptions.Default;

    /// <summary>
    /// Gets what saving does with linked pictures and linked media (spec 05 section 3.5, FR-DIA-243). The default is
    /// <see cref="LinkedResourceSavePolicy.KeepLinks"/>: links are written as they are and nothing is resolved, so saving never
    /// reaches a file or the network on its own. <see cref="LinkedResourceSavePolicy.EmbedResolved"/> embeds the links that the
    /// resolver of <see cref="Resources"/> can resolve as package parts and reports each conversion and each link that stays.
    /// </summary>
    public LinkedResourceSavePolicy LinkedResources { get; init; } = LinkedResourceSavePolicy.KeepLinks;

    /// <summary>
    /// Gets the resource policy of the save (spec 05 section 3.5, IR-DIA-002): the resolver that answers when
    /// <see cref="LinkedResources"/> is <see cref="LinkedResourceSavePolicy.EmbedResolved"/>, the base URI for relative targets, the
    /// schemes, the timeout and the redirects. The default is <see cref="ResourceResolutionOptions"/> with its own defaults, whose
    /// resolver is <see cref="ResourceResolvers.DenyAll"/>: nothing external is fetched until the caller supplies a resolver. The save
    /// uses no resolver of the load, so the policy of a save is always the one in these options. It has no effect with
    /// <see cref="LinkedResourceSavePolicy.KeepLinks"/>.
    /// </summary>
    public ResourceResolutionOptions Resources { get; init; } = new();

    /// <summary>
    /// Gets the security options of the save (spec 32 section 3.3): what happens to loaded digital signatures that the save invalidates. The
    /// default is <c>new SecuritySaveOptions()</c>. A save to a format outside the PPTX family drops the signatures whatever these say (FR-SEC-163).
    /// </summary>
    public SecuritySaveOptions Security { get; init; } = new();

    /// <summary>
    /// Gets the options of saving to the PPTX family of formats: the six variants and flat OPC XML (spec 21 section 3.4, FR-PPTX-221). The
    /// options are composed, not inherited. The default is <c>new PptxSaveOptions()</c>. Saving to another format ignores them.
    /// </summary>
    public PptxSaveOptions Pptx { get; init; } = new();

    /// <summary>
    /// Gets the options of saving to the OpenDocument presentation formats <c>.odp</c>, <c>.otp</c> and <c>.fodp</c> (spec 23 section 3.3, IR-ODP-001). The
    /// format of the save decides between a package, a template and a flat document, whatever <see cref="OdpSaveOptions.Flat"/> and
    /// <see cref="OdpSaveOptions.Template"/> say. The default is <c>new OdpSaveOptions()</c>. Saving to another format ignores them.
    /// </summary>
    public OdpSaveOptions Odp { get; init; } = new();

    /// <summary>
    /// Gets the options of saving to the binary formats of PowerPoint 97 to 2003, <c>.ppt</c>, <c>.pps</c> and <c>.pot</c> (spec 22 section 3.3, IR-PPT-002): what happens to
    /// content that the format cannot hold, the report of it, and what is written for PowerPoint 2007 and later. The default is <c>new PptSaveOptions()</c>. Saving to
    /// another format ignores them.
    /// </summary>
    public PptSaveOptions Ppt { get; init; } = new();

    /// <summary>
    /// Gets the handler that receives the progress of the save (spec 05 section 3.4, IR-DIA-002, FR-PPTX-007), or <see langword="null"/>
    /// (the default) for none. Reports are throttled and delivered on the thread that saves; an exception of the handler ends the save.
    /// </summary>
    public IProgress<ProgressInfo>? Progress { get; init; }

    /// <summary>
    /// Gets the font settings of the save: the default regular font and the other defaults that the save-time layout services use for
    /// text that names no font (spec 12 section 3.3, IR-LYT-005, spec 21 FR-PPTX-221). The default is <see cref="FontOptions.Default"/>.
    /// </summary>
    public FontOptions Fonts { get; init; } = FontOptions.Default;

    /// <summary>
    /// Gets the limits that bound the save: sizes, counts, depths and the time of the work it may do (spec 05 section 3.2, FR-DIA-131,
    /// IR-DIA-002). The default is <see cref="ResourceLimits.Server"/>.
    /// </summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <summary>
    /// Gets the slides to save, or <see langword="null"/> (the default) for every slide of the presentation (spec 21 FR-PPTX-009). The
    /// other slides, their notes and comments are left out of the saved document; the presentation itself is not changed. The order of the
    /// list does not matter: the selected slides keep their order in the presentation. Every slide must belong to the presentation that
    /// is saved and appear once, which the save checks; the list is read when the save starts.
    /// </summary>
    public IReadOnlyList<Slide>? Slides { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/>, <see cref="Diagnostics"/>, <see cref="Charts"/>, <see cref="Pptx"/>, <see cref="Odp"/>, <see cref="Ppt"/>, <see cref="Fonts"/> or <see cref="Limits"/> is <see langword="null"/>,
    /// <see cref="Statistics"/> is not a member of <see cref="StatisticsPolicy"/>, <see cref="LinkedResources"/> is not a member of
    /// <see cref="LinkedResourceSavePolicy"/>, <see cref="Slides"/> holds <see langword="null"/> or a slide twice, or a composed options value
    /// is invalid; for <see cref="Diagnostics"/> the <see cref="ArgumentException.ParamName"/> is <c>Diagnostics</c>, for <see cref="Resources"/>
    /// it is <c>Resources</c>, and for the options of a format it is the name of the member that holds them, for example <c>Pptx</c>.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        if (!Enum.IsDefined(Statistics))
        {
            ThrowInvalid(nameof(Statistics), "Statistics is not a member of StatisticsPolicy.");
        }

        if (!Enum.IsDefined(LinkedResources))
        {
            ThrowInvalid(nameof(LinkedResources), "LinkedResources is not a member of LinkedResourceSavePolicy.");
        }

        RequireNotNull(Resources, nameof(Resources));
        try
        {
            Resources.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Resources), "Resources is invalid: " + exception.Message);
        }

        RequireNotNull(Diagnostics, nameof(Diagnostics));
        try
        {
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Diagnostics), "Diagnostics is invalid: " + exception.Message);
        }

        RequireNotNull(Vba, nameof(Vba));
        try
        {
            Vba.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Vba), "Vba is invalid: " + exception.Message);
        }

        RequireNotNull(Layout, nameof(Layout));
        try
        {
            Layout.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Layout), "Layout is invalid: " + exception.Message);
        }

        RequireNotNull(Charts, nameof(Charts));
        RequireNotNull(Pptx, nameof(Pptx));
        RequireNotNull(Security, nameof(Security));
        if (!Enum.IsDefined(Security.Signatures))
        {
            ThrowInvalid(nameof(Security), "Security.Signatures is not a member of SignatureSavePolicy.");
        }
        RequireNotNull(Odp, nameof(Odp));
        try
        {
            Odp.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Odp), "Odp is invalid: " + exception.Message);
        }

        RequireNotNull(Ppt, nameof(Ppt));
        try
        {
            Ppt.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Ppt), "Ppt is invalid: " + exception.Message);
        }

        try
        {
            Pptx.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Pptx), "Pptx is invalid: " + exception.Message + (exception.ParamName is { } member ? " (" + member + ")" : string.Empty));
        }

        RequireNotNull(Fonts, nameof(Fonts));
        try
        {
            Fonts.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Fonts), "Fonts is invalid: " + exception.Message);
        }

        RequireNotNull(Limits, nameof(Limits));
        try
        {
            Limits.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Limits), "Limits is invalid: " + exception.Message);
        }

        if (Slides is { } slides)
        {
            var seen = new HashSet<Slide>(ReferenceEqualityComparer.Instance);
            foreach (Slide? slide in slides)
            {
                if (slide is null)
                {
                    ThrowInvalid(nameof(Slides), "The slides to save must not contain null.");
                }

                if (!seen.Add(slide))
                {
                    ThrowInvalid(nameof(Slides), "The slides to save must not contain a slide twice.");
                }
            }
        }
    }
}
