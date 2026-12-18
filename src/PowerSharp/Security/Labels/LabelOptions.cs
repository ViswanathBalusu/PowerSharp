// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>
/// The options of how sensitivity labels are written (spec 32 section 6.5, FR-SEC-183). The record is immutable; change a copy with a <c>with</c> expression.
/// </summary>
/// <remarks>
/// Labels are always written to the label metadata part (<c>/docMetadata/LabelInfo.xml</c>). The legacy <c>MSIP_Label_*</c> custom properties are separate data
/// that older clients read; the writer leaves them as they were loaded unless <see cref="WriteLegacyCustomProperties"/> is set.
/// </remarks>
public sealed record LabelOptions
{
    /// <summary>
    /// Gets a value indicating whether the writer brings the legacy <c>MSIP_Label_&lt;id&gt;_*</c> custom properties up to date with the labels of the presentation
    /// (FR-SEC-183, SR-SEC-013). The default is <see langword="false"/>: the properties stay exactly as they were loaded.
    /// </summary>
    public bool WriteLegacyCustomProperties { get; init; }
}
