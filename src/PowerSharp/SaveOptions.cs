// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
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

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/> or <see cref="Diagnostics"/> is <see langword="null"/>, <see cref="Statistics"/> is not a
    /// member of <see cref="StatisticsPolicy"/>, <see cref="LinkedResources"/> is not a member of
    /// <see cref="LinkedResourceSavePolicy"/>, or a composed options value is invalid; for <see cref="Diagnostics"/> the
    /// <see cref="ArgumentException.ParamName"/> is <c>Diagnostics</c>, and for <see cref="Resources"/> it is <c>Resources</c>.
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
    }
}
