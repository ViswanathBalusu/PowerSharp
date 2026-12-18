// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Shaping;

/// <summary>
/// The Hebrew shaper (chapter 12 sections 6.10.2 and 6.10.3, FR-LYT-172): the default shaper, plus the composition of a letter and its
/// points into the presentation forms of the Alphabetic Presentation Forms block (U+FB1D to U+FB4F) when the face has no GPOS mark
/// positioning for Hebrew.
/// </summary>
/// <remarks>
/// <para>
/// The Microsoft Hebrew specification applies <c>ccmp</c> and <c>dlig</c> for substitution and <c>kern</c> and <c>mark</c> for
/// positioning, which is the default plan, so the shaper adds no features. A face with <c>mark</c> positioning attaches the points to
/// the letters itself, so the characters stay decomposed (the normalization stage has put them in canonical order). A face without it
/// can show a letter with its points only through precomposed glyphs; the shaper then composes, when the face maps the result, the
/// letter and the points that Unicode gives a presentation form: shin with its dot, a letter with dagesh, yod with hiriq, vav with
/// holam, the yiddish ligature of yod yod patah, and the rest of the block.
/// </para>
/// <para>
/// The pairs are not typed in: they are the canonical decomposition mappings of the characters U+FB1D to U+FB4F with two characters,
/// read from the Unicode tables the first time they are needed. Those characters are composition exclusions, so normalization does not
/// compose them, and their mappings are the only record of the pairs. A mapping into a presentation form that itself has a mapping (shin
/// with dagesh, U+FB49, then its dot, U+FB2C) composes in steps, each step needing a glyph in the face. The composition is the
/// algorithm of UAX #15: a point composes with the letter when no point between them has the same or a higher combining class. Only
/// characters of the same grapheme cluster compose, so a cluster keeps its value, and the composed characters leave the buffer.
/// </para>
/// <para>
/// Whether the face has mark positioning is decided from its GPOS table for the script <c>hebr</c>, else <c>DFLT</c>: the default
/// language system lists the feature <c>mark</c> or <c>mkmk</c> with at least one lookup. Language-specific language systems are not
/// consulted, since this stage runs before the feature plan of the item is chosen.
/// </para>
/// </remarks>
internal sealed class HebrewShaper : ScriptShaper
{
    private const int FirstPresentationForm = 0xFB1D;
    private const int LastPresentationForm = 0xFB4F;

    private static readonly ScriptTag s_hebrew = ScriptTag.Parse("Hebr");
    private static readonly uint s_hebrewScript = SfntTag.Make("hebr");

    private static readonly Lazy<Dictionary<long, int>> s_compositions = new(BuildCompositions, LazyThreadSafetyMode.PublicationOnly);

    private HebrewShaper()
    {
    }

    /// <summary>Gets the shaper.</summary>
    public static HebrewShaper Instance { get; } = new();

    /// <summary>Tells whether a script is shaped by the Hebrew shaper (chapter 12 section 6.10.2).</summary>
    /// <param name="script">The script of the item.</param>
    /// <returns><see langword="true"/> for Hebrew.</returns>
    public static bool Handles(ScriptTag script)
    {
        return script == s_hebrew;
    }

    /// <summary>Tells whether a face positions marks for Hebrew with GPOS: its default language system for <c>hebr</c>, else <c>DFLT</c>, has <c>mark</c> or <c>mkmk</c> with a lookup.</summary>
    /// <param name="face">The face.</param>
    /// <returns><see langword="true"/> when the face has mark positioning for Hebrew.</returns>
    internal static bool HasMarkPositioning(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        GposTable? gpos = face.Gpos;
        if (gpos is null)
        {
            return false;
        }

        ScriptList scripts = gpos.Scripts;
        LangSysTable? langSys = (scripts.Find(s_hebrewScript) ?? scripts.Find(FeaturePlan.DefaultScriptTag))?.DefaultLanguage;
        if (langSys is null)
        {
            return false;
        }

        FeatureList features = gpos.Features;
        if (IsMarkFeature(features, langSys.RequiredFeatureIndex))
        {
            return true;
        }

        foreach (ushort index in langSys.FeatureIndices)
        {
            if (IsMarkFeature(features, index))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Composes the letters and points of the buffer into presentation forms when the face lacks mark positioning; see the class remarks.</summary>
    /// <param name="buffer">The buffer, in logical order, outside a substitution pass.</param>
    /// <param name="face">The face.</param>
    public override void AfterNormalization(ShapingBuffer buffer, FontFace face)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(face);
        if (buffer.Count < 2 || HasMarkPositioning(face))
        {
            return;
        }

        Compose(buffer, face);
    }

    /// <summary>Gets the presentation form of a letter and a point, from the canonical decomposition mappings of U+FB1D to U+FB4F.</summary>
    /// <param name="first">The letter, or a presentation form that a further point composes with.</param>
    /// <param name="second">The point.</param>
    /// <param name="composite">The presentation form.</param>
    /// <returns><see langword="true"/> when the Unicode tables give the pair a presentation form.</returns>
    internal static bool TryGetComposition(int first, int second, out int composite)
    {
        return s_compositions.Value.TryGetValue(Key(first, second), out composite);
    }

    private static bool IsMarkFeature(FeatureList features, int index)
    {
        if (index < 0 || index >= features.Count)
        {
            return false;
        }

        uint tag = features.GetTag(index);
        return (tag == FeatureTags.Mark || tag == FeatureTags.Mkmk) && features.GetFeature(index) is { LookupIndices.Count: > 0 };
    }

    private static long Key(int first, int second)
    {
        return ((long)first << 32) | (uint)second;
    }

    private static Dictionary<long, int> BuildCompositions()
    {
        var compositions = new Dictionary<long, int>();
        for (int codePoint = FirstPresentationForm; codePoint <= LastPresentationForm; codePoint++)
        {
            if (UnicodeTables.GetDecompositionType(codePoint) == UcdDecompositionType.Canonical
                && UnicodeTables.TryGetDecomposition(codePoint, out ReadOnlySpan<int> mapping)
                && mapping.Length == 2)
            {
                compositions[Key(mapping[0], mapping[1])] = codePoint;
            }
        }

        return compositions;
    }

    private static void Compose(ShapingBuffer buffer, FontFace face)
    {
        Span<GlyphInfo> info = buffer.Info;
        bool[]? removed = null;
        int starter = -1;
        int lastKept = -1;
        for (int i = 0; i < info.Length; i++)
        {
            int codePoint = info[i].CodePoint;
            int combiningClass = UnicodeTables.GetCanonicalCombiningClass(codePoint);
            if (starter >= 0 && info[i].Cluster == info[starter].Cluster)
            {
                // Adjacent to the starter nothing blocks; otherwise a character of class 0, or of a class not lower than this one, does.
                bool blocked = lastKept != starter
                    && (combiningClass == 0 || UnicodeTables.GetCanonicalCombiningClass(info[lastKept].CodePoint) >= combiningClass);
                if (!blocked && TryGetComposition(info[starter].CodePoint, codePoint, out int composite) && face.TryGetGlyph(composite, out _))
                {
                    info[starter].CodePoint = composite;
                    removed ??= new bool[info.Length];
                    removed[i] = true;
                    continue;
                }
            }

            lastKept = i;
            if (combiningClass == 0)
            {
                starter = i;
            }
        }

        if (removed is not null)
        {
            buffer.RemoveGlyphs(removed);
        }
    }
}
