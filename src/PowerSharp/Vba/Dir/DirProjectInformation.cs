// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Dir;

/// <summary>
/// The PROJECTINFORMATION records of the <c>dir</c> stream ([MS-OVBA] 2.3.4.2.1), decoded with the project code page
/// (FR-VBA-020, FR-VBA-021).
/// </summary>
/// <remarks>
/// <para>
/// A member is <see langword="null"/> when its record was absent: the specification makes <c>PROJECTCOMPATVERSION</c> optional and
/// producers differ in what else they write (FR-VBA-026), so nothing here is required. A record that appears twice, or whose size
/// is not the one its id fixes, is kept in <see cref="UnknownRecords"/> and the first well-formed one wins.
/// </para>
/// <para>
/// Strings come in MBCS and Unicode pairs. The MBCS member is decoded with <see cref="CodePage"/>; the Unicode member is UTF-16LE.
/// <see cref="Description"/> and <see cref="ConstantsText"/> prefer the Unicode member, which loses nothing outside the code page.
/// </para>
/// </remarks>
internal sealed class DirProjectInformation
{
    /// <summary>Gets <c>PROJECTSYSKIND</c>: 0 for 16-bit Windows, 1 for 32-bit Windows, 2 for Macintosh, 3 for 64-bit Windows.</summary>
    internal uint? SysKind { get; init; }

    /// <summary>Gets <c>PROJECTCOMPATVERSION</c>, present only in the variant of the stream that writes it.</summary>
    internal uint? CompatVersion { get; init; }

    /// <summary>Gets <c>PROJECTLCID</c>.</summary>
    internal uint? Lcid { get; init; }

    /// <summary>Gets <c>PROJECTLCIDINVOKE</c>.</summary>
    internal uint? LcidInvoke { get; init; }

    /// <summary>Gets the code page that <c>PROJECTCODEPAGE</c> declares, or <see langword="null"/> when the record is absent.</summary>
    internal int? CodePage { get; init; }

    /// <summary>
    /// Gets a value indicating whether the declared code page is unavailable (or absent), so that every MBCS string was decoded with
    /// the fallback and <c>PS3302</c> was reported.
    /// </summary>
    internal bool CodePageFellBack { get; init; }

    /// <summary>Gets the code page that decoded the MBCS strings: <see cref="CodePage"/>, or the fallback.</summary>
    internal int EffectiveCodePage { get; init; }

    /// <summary>Gets <c>PROJECTNAME</c>.</summary>
    internal string? Name { get; init; }

    /// <summary>Gets the MBCS <c>PROJECTDOCSTRING</c>.</summary>
    internal string? DocString { get; init; }

    /// <summary>Gets the Unicode companion of <c>PROJECTDOCSTRING</c>.</summary>
    internal string? DocStringUnicode { get; init; }

    /// <summary>Gets the first path of <c>PROJECTHELPFILEPATH</c>.</summary>
    internal string? HelpFile1 { get; init; }

    /// <summary>Gets the second path of <c>PROJECTHELPFILEPATH</c>, which holds the same bytes as the first.</summary>
    internal string? HelpFile2 { get; init; }

    /// <summary>Gets <c>PROJECTHELPCONTEXT</c>.</summary>
    internal int? HelpContext { get; init; }

    /// <summary>Gets <c>PROJECTLIBFLAGS</c>.</summary>
    internal uint? LibFlags { get; init; }

    /// <summary>Gets <c>PROJECTVERSION</c>.</summary>
    internal VbaProjectVersion? Version { get; init; }

    /// <summary>Gets the MBCS <c>PROJECTCONSTANTS</c> text.</summary>
    internal string? Constants { get; init; }

    /// <summary>Gets the Unicode companion of <c>PROJECTCONSTANTS</c>.</summary>
    internal string? ConstantsUnicode { get; init; }

    /// <summary>Gets the conditional compilation constants parsed from <see cref="ConstantsText"/>.</summary>
    internal IReadOnlyList<VbaProjectConstant> ConstantList { get; init; } = [];

    /// <summary>
    /// Gets the records of the project information with an unknown id, a repeated id or a size their id does not allow, copied from
    /// the stream with the id of the record they followed (FR-VBA-025).
    /// </summary>
    internal IReadOnlyList<DirRecord> UnknownRecords { get; init; } = [];

    /// <summary>Gets the project description: the Unicode text when present, otherwise the MBCS text.</summary>
    internal string? Description => DocStringUnicode ?? DocString;

    /// <summary>Gets the constants text: the Unicode text when present, otherwise the MBCS text.</summary>
    internal string? ConstantsText => ConstantsUnicode ?? Constants;
}
