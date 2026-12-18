// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conversion;

/// <summary>
/// What <see cref="PresentationText.ToPromptText(PromptTextOptions?)"/> writes (spec 34 section 3.2 and section 6.8, FR-LOW-130).
/// </summary>
/// <remarks>
/// The options only leave parts out of the output. They never change how a part is written, so the blocks of two outputs that were made
/// with different options are the same for the parts that both contain. They do not change <see cref="SlideText.ContentHash"/>, which is
/// the digest of the complete slide block (FR-LOW-131).
/// </remarks>
/// <param name="IncludeNotes">Write the notes text of each slide in its block. The default is <see langword="true"/>.</param>
/// <param name="IncludeComments">Write the comments text of each slide in its block. The default is <see langword="true"/>.</param>
/// <param name="IncludeDeckBlock">
/// Write the trailing block with the deck-level facts, the number of slide blocks and the title of the presentation. The default is
/// <see langword="true"/>.
/// </param>
public sealed record PromptTextOptions(bool IncludeNotes = true, bool IncludeComments = true, bool IncludeDeckBlock = true);
