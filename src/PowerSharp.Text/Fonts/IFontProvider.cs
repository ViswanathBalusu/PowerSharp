// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// A request for a typeface (chapter 12 section 3.3, FR-LYT-047): the family that the document names, the style of the run, the
/// font slot and script the character falls in, and the language of the run. The slot, the script and the language steer the defaults,
/// the theme script map and the fallback chains of the later resolution steps (section 6.4); a provider that only looks families up
/// ignores them.
/// </summary>
/// <param name="Family">The requested typeface name, such as <c>Calibri</c>, or <c>@MS Gothic</c> for a vertical-text face. It must not be empty.</param>
/// <param name="Bold">Whether the run is bold.</param>
/// <param name="Italic">Whether the run is italic.</param>
/// <param name="Slot">The font slot of the characters (<c>a:latin</c>, <c>a:ea</c>, <c>a:cs</c> or <c>a:sym</c>).</param>
/// <param name="Script">The script of the characters, or <see langword="null"/> when it is not known.</param>
/// <param name="Language">The BCP 47 language tag of the run, or <see langword="null"/>.</param>
public readonly record struct FontRequest(
    string Family,
    bool Bold = false,
    bool Italic = false,
    FontSlot Slot = FontSlot.Latin,
    UnicodeScript? Script = null,
    string? Language = null);

/// <summary>A request for a face that covers one grapheme cluster that the resolved face cannot render (chapter 12 section 6.4.1 step 8).</summary>
/// <param name="Cluster">The text of the grapheme cluster. It must not be empty.</param>
/// <param name="Bold">Whether the run is bold; a face of that style is preferred.</param>
/// <param name="Italic">Whether the run is italic; a face of that style is preferred.</param>
/// <param name="Language">The BCP 47 language tag of the run, or <see langword="null"/>.</param>
public readonly record struct FallbackRequest(string Cluster, bool Bold = false, bool Italic = false, string? Language = null);

/// <summary>The answer to a <see cref="FontRequest"/>.</summary>
/// <param name="Face">The face that was found, or <see langword="null"/> when the provider has no face for the family.</param>
/// <param name="Request">The request that was answered.</param>
/// <param name="SyntheticBold">Whether the caller has to embolden the face because the run is bold and the face is not.</param>
/// <param name="SyntheticItalic">Whether the caller has to slant the face because the run is italic and the face is not.</param>
public sealed record FontResolution(FontFace? Face, FontRequest Request, bool SyntheticBold = false, bool SyntheticItalic = false)
{
    /// <summary>Gets a value indicating whether a face was found.</summary>
    public bool IsResolved => Face is not null;
}

/// <summary>A font family that a provider can resolve (<see cref="IFontProvider.GetFamilies"/>).</summary>
/// <param name="Name">The family name as the faces spell it (name ID 1, the GDI family); the first spelling in the order of the provider when faces differ in case.</param>
/// <param name="FaceCount">The number of faces of the family.</param>
/// <param name="SubfamilyNames">The distinct subfamily names (name ID 2) of the faces, in ordinal order, such as <c>Bold Italic</c>.</param>
public sealed record FontFamilyInfo(string Name, int FaceCount, IReadOnlyList<string> SubfamilyNames);

/// <summary>
/// Resolves typefaces to font faces (chapter 12 section 3.3, FR-LYT-047). It is the only interface that callers implement to supply
/// their own font source; an implementation must be thread-safe.
/// </summary>
public interface IFontProvider
{
    /// <summary>
    /// Gets a number that identifies the state of the provider's font sources and rules. It changes whenever the sources or the rules
    /// change, so that results that were derived from the provider (font resolution, shaping, text layout) can be cached per version
    /// (chapter 12 section 6.19). Two providers that resolve differently never share a version while they are alive.
    /// </summary>
    long Version { get; }

    /// <summary>Resolves a typeface request to a face.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The answer; its <see cref="FontResolution.Face"/> is <see langword="null"/> when the provider has no face for the family.</returns>
    /// <exception cref="ArgumentException"><paramref name="request"/> has no family.</exception>
    FontResolution Resolve(in FontRequest request);

    /// <summary>Finds a face that covers a whole grapheme cluster, for a cluster that the resolved face cannot render.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The face, or <see langword="null"/> when no face of the provider covers the cluster.</returns>
    /// <exception cref="ArgumentException"><paramref name="request"/> has no cluster.</exception>
    FontFace? FindFallback(in FallbackRequest request);

    /// <summary>Lists the families of the provider.</summary>
    /// <returns>The families in ordinal order of their names, without duplicates.</returns>
    IReadOnlyList<FontFamilyInfo> GetFamilies();
}
