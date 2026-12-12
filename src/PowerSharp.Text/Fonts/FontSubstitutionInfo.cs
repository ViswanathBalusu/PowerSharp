// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Text.Fonts;

/// <summary>Why a font other than the requested one was used, or why the requested one had to be adjusted (chapter 12 section 3.3, FR-LYT-073).</summary>
public enum SubstitutionReason
{
    /// <summary>The family is not available and nothing replaced it: no face was found.</summary>
    Missing = 0,

    /// <summary>A caller rule with the condition <c>Always</c> replaced the family, whether it was installed or not.</summary>
    RuleAlways = 1,

    /// <summary>A caller rule with the condition <c>WhenMissing</c> replaced the missing family.</summary>
    RuleWhenMissing = 2,

    /// <summary>The built-in substitution table (chapter 12 section 6.6) replaced the missing family.</summary>
    BuiltIn = 3,

    /// <summary>The default font of the slot was used, because the run named no typeface or because every substitution failed.</summary>
    Default = 4,

    /// <summary>A fallback face rendered a grapheme cluster that the resolved face cannot render (chapter 12 section 6.7).</summary>
    Fallback = 5,

    /// <summary>A font embedded in the document was used in place of the requested one.</summary>
    Embedded = 6,

    /// <summary>The face has no bold or no italic style and the renderer has to synthesize it.</summary>
    SyntheticStyle = 7,
}

/// <summary>
/// One change that font resolution made to what the document asked for (chapter 12 section 3.3, FR-LYT-073): a family that was replaced
/// or is missing, or a style that the face lacks.
/// </summary>
/// <remarks>
/// The record carries what the font resolution knows. The element refs of the places that use the font (<c>Where</c> in the sketch of
/// section 3.3) are added by the layer that knows the document, because the type of an element ref lives in the document core, which
/// this assembly must not reference (open question 13 of chapter 12).
/// </remarks>
/// <param name="RequestedTypeface">The typeface as the document names it, trimmed; empty when the run names none.</param>
/// <param name="Slot">The font slot of the characters that the typeface formats.</param>
/// <param name="UsedFamily">The family name (name ID 1) of the face that was used; empty when <paramref name="Reason"/> is <see cref="SubstitutionReason.Missing"/>.</param>
/// <param name="UsedFace">The identity of the face that was used; <see langword="null"/> when <paramref name="Reason"/> is <see cref="SubstitutionReason.Missing"/>.</param>
/// <param name="Reason">Why the change was made.</param>
public sealed record FontSubstitutionInfo(string RequestedTypeface, FontSlot Slot, string UsedFamily, FontFaceId? UsedFace, SubstitutionReason Reason);
