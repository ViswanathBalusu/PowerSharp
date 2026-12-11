// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats;

/// <summary>
/// One font that an import replaced by another (spec 31 FR-IMP-201, open question 15): the import report lists each substitution once per
/// font, next to the PS3108 diagnostic.
/// </summary>
/// <remarks>The names are family names as the source wrote them and as the font provider resolved them; they hold no file path (FR-IMP-504).</remarks>
/// <param name="RequestedFont">The font that the source named, for example the base font of a PDF font without its subset prefix.</param>
/// <param name="UsedFamily">The family that stands in for it.</param>
/// <param name="Reason">
/// A short lower-case token for why the font was replaced, for example <c>notEmbedded</c> or <c>unusable</c>, or <see langword="null"/> when the
/// importer gives none.
/// </param>
public sealed record FontSubstitution(string RequestedFont, string UsedFamily, string? Reason = null);
