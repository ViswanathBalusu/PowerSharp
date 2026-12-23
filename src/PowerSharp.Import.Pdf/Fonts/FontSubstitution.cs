// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>The classes of fonts that a missing family is replaced within (FR-IMP-201).</summary>
internal enum FontClass
{
    /// <summary>Without serifs.</summary>
    Sans,

    /// <summary>With serifs.</summary>
    Serif,

    /// <summary>All glyphs of one width.</summary>
    Monospace,

    /// <summary>Like handwriting.</summary>
    Script,

    /// <summary>Pictures and symbols.</summary>
    Symbol,
}

/// <summary>A font of the machine or the caller that stands for a font of the file.</summary>
/// <param name="Face">The face, or <see langword="null"/> when the provider has no font at all.</param>
/// <param name="Family">The family; the requested one when there is no face.</param>
/// <param name="IsSyntheticBold">Whether the face has to be emboldened.</param>
/// <param name="IsSyntheticItalic">Whether the face has to be slanted.</param>
/// <param name="IsSameFamily">Whether the family is the one that the file asks for.</param>
internal sealed record SubstituteFont(FontFace? Face, string Family, bool IsSyntheticBold, bool IsSyntheticItalic, bool IsSameFamily)
{
    /// <summary>The largest mean deviation of the widths with which text stays editable in hybrid mode (FR-IMP-202).</summary>
    public const double MaxWidthDeviation = 0.03;

    /// <summary>
    /// Compares the widths of the glyphs that a document uses with those of the substitute: the sum of the absolute differences over the sum of the widths of
    /// the file. A glyph that the substitute does not have, or whose text is not known, counts with its whole width.
    /// </summary>
    /// <param name="glyphs">The glyphs that are used, each once.</param>
    /// <returns>The mean deviation; 0 without glyphs that have a width.</returns>
    public double GetWidthDeviation(IEnumerable<PdfGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(glyphs);
        double difference = 0;
        double total = 0;
        foreach (PdfGlyph glyph in glyphs)
        {
            double width = Math.Abs(glyph.Width);
            total += width;
            difference += glyph.HasText && TryMeasure(glyph.Text, out double measured) ? Math.Abs(width - measured) : width;
        }

        return total > 0 ? difference / total : 0;
    }

    /// <summary>Tells whether text in the font stays editable in hybrid mode.</summary>
    /// <param name="glyphs">The glyphs that are used, each once.</param>
    /// <returns><see langword="false"/> when its runs become outlines.</returns>
    public bool KeepsWidths(IEnumerable<PdfGlyph> glyphs)
    {
        return Face is not null && GetWidthDeviation(glyphs) <= MaxWidthDeviation;
    }

    private bool TryMeasure(string text, out double width)
    {
        width = 0;
        foreach (Rune character in text.EnumerateRunes())
        {
            if (Face is null || !Face.TryGetGlyph(character.Value, out ushort glyph))
            {
                return false;
            }

            width += ((IFontFaceRef)Face).GetHorizontalAdvance(glyph);
        }

        return true;
    }
}

/// <summary>
/// Finds the fonts that stand for those of a document (T31.12.08, FR-IMP-182, FR-IMP-201): the family itself, a family with the same metrics, or one of the same
/// class, which the descriptor flags and the PANOSE numbers of an embedded program tell. Each replacement is listed and reported as PS3108 once per font.
/// </summary>
/// <param name="provider">The fonts that are available, or <see langword="null"/> for none.</param>
/// <param name="guard">Receives PS3108.</param>
internal sealed class SubstituteFonts(IFontProvider? provider, LimitGuard guard)
{
    private const string NotEmbedded = "notEmbedded";

    private static readonly Dictionary<FontClass, string[]> s_classFamilies = new()
    {
        [FontClass.Sans] = ["Arial"],
        [FontClass.Serif] = ["Times New Roman"],
        [FontClass.Monospace] = ["Courier New"],
        [FontClass.Script] = ["Segoe Script", "Comic Sans MS"],
        [FontClass.Symbol] = ["Segoe UI Symbol", "Noto Sans Symbols2", "Symbol"],
    };

    // By the ordering of the character collection: families without serifs, then with serifs.
    private static readonly Dictionary<string, (string[] Sans, string[] Serif, string Sample)> s_collections = new(StringComparer.Ordinal)
    {
        ["Japan1"] = (["Yu Gothic", "MS Gothic", "Noto Sans CJK JP"], ["Yu Mincho", "MS Mincho", "Noto Serif CJK JP"], "\u65E5"),
        ["GB1"] = (["Microsoft YaHei", "SimHei", "Noto Sans CJK SC"], ["SimSun", "Noto Serif CJK SC"], "\u65E5"),
        ["CNS1"] = (["Microsoft JhengHei", "Noto Sans CJK TC"], ["PMingLiU", "MingLiU", "Noto Serif CJK TC"], "\u65E5"),
        ["Korea1"] = (["Malgun Gothic", "Gulim", "Noto Sans CJK KR"], ["Batang", "Noto Serif CJK KR"], "\uD55C"),
        ["KR"] = (["Malgun Gothic", "Gulim", "Noto Sans CJK KR"], ["Batang", "Noto Serif CJK KR"], "\uD55C"),
    };

    private readonly List<FontSubstitution> _substitutions = [];
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Family, bool Bold, bool Italic), FontResolution?> _resolutions = [];
    private Dictionary<string, string>? _families;

    /// <summary>Gets the replacements so far, one per font, for <see cref="ImportReport.FontSubstitutions"/>.</summary>
    public IReadOnlyList<FontSubstitution> Substitutions => _substitutions;

    /// <summary>Tells the class of a font.</summary>
    /// <param name="descriptor">The font descriptor.</param>
    /// <param name="program">The embedded program, or <see langword="null"/>.</param>
    /// <returns>The class.</returns>
    public static FontClass Classify(FontDescriptor descriptor, FontFace? program = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        PdfFontFlags flags = descriptor.Flags;
        if ((flags & PdfFontFlags.FixedPitch) != 0)
        {
            return FontClass.Monospace;
        }

        if ((flags & PdfFontFlags.Script) != 0)
        {
            return FontClass.Script;
        }

        // Subsets are often flagged as symbolic, so the flag alone does not make a symbol font.
        return ClassifyPanose(program) ?? ((flags & PdfFontFlags.Serif) != 0 ? FontClass.Serif : FontClass.Sans);
    }

    /// <summary>Finds the substitute for a font.</summary>
    /// <param name="descriptor">The font descriptor.</param>
    /// <param name="standard">The standard font that it is, or <see langword="null"/>.</param>
    /// <param name="program">The embedded program, or <see langword="null"/>.</param>
    /// <param name="ordering">The ordering of the character collection of a composite font, such as <c>Japan1</c>.</param>
    /// <param name="reason">Why a font is needed, for the report.</param>
    /// <returns>The substitute.</returns>
    public SubstituteFont Find(FontDescriptor descriptor, StandardFont? standard = null, FontFace? program = null, string? ordering = null, string reason = NotEmbedded)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        bool bold = descriptor.IsBold;
        bool italic = descriptor.IsItalic;
        foreach (string? name in new[] { descriptor.FontFamily, descriptor.Names.Family, descriptor.Names.FullFamily, descriptor.Names.PostScriptName })
        {
            if (FindFamily(name) is { } family && Resolve(family, bold, italic) is { Face: { } face } resolution)
            {
                return new SubstituteFont(face, family, resolution.SyntheticBold, resolution.SyntheticItalic, IsSameFamily: true);
            }
        }

        foreach (string candidate in GetCandidates(descriptor, standard, program, ordering))
        {
            if (FindFamily(candidate) is { } family && Resolve(family, bold, italic) is { Face: { } face } resolution)
            {
                Report(descriptor, family, reason);
                return new SubstituteFont(face, family, resolution.SyntheticBold, resolution.SyntheticItalic, IsSameFamily: false);
            }
        }

        string sample = standard is { IsZapfDingbats: true } ? "\u2701" : standard is { IsSymbol: true } ? "\u2200"
            : ordering is not null && s_collections.TryGetValue(ordering, out (string[] Sans, string[] Serif, string Sample) collection) ? collection.Sample : "A";
        if (provider?.FindFallback(new FallbackRequest(sample, bold, italic)) is { } fallback)
        {
            Report(descriptor, fallback.FamilyName, reason);
            return new SubstituteFont(fallback, fallback.FamilyName, bold && !fallback.IsBold, italic && !fallback.IsItalic, IsSameFamily: false);
        }

        string requested = descriptor.Names.Family;
        Report(descriptor, requested, "noFont");
        return new SubstituteFont(null, requested, false, false, IsSameFamily: false);
    }

    /// <summary>Lists and reports a replacement, once for each font name.</summary>
    /// <param name="descriptor">The font that is replaced.</param>
    /// <param name="family">The family that is used.</param>
    /// <param name="reason">Why.</param>
    public void Report(FontDescriptor descriptor, string family, string reason)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (_reported.Add(descriptor.Names.PostScriptName))
        {
            _substitutions.Add(new FontSubstitution(descriptor.Names.PostScriptName, family, reason));
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfFontSubstituted);
        }
    }

    // The PANOSE classification of the OS/2 table: family kind 2 is Latin text, 3 hand written, 5 symbols; proportion 9 is monospaced; serif styles 11 to 15
    // are those without serifs, 2 to 10 those with.
    private static FontClass? ClassifyPanose(FontFace? program)
    {
        ReadOnlyMemory<byte> data = program?.GetTable(new OpenTypeTag(SfntTag.Os2)) ?? default;
        if (data.Length < Os2Table.MinimumLength)
        {
            return null;
        }

        ReadOnlySpan<byte> panose = Os2Table.Parse(data.Span, 0, null, EmbeddedProgram.Quiet(SfntTag.Os2)).Panose;
        return panose[0] switch
        {
            2 when panose[3] == 9 => FontClass.Monospace,
            2 when panose[1] is >= 11 and <= 15 => FontClass.Sans,
            2 when panose[1] is >= 2 and <= 10 => FontClass.Serif,
            3 => FontClass.Script,
            5 => FontClass.Symbol,
            _ => null,
        };
    }

    private static IEnumerable<string> GetCandidates(FontDescriptor descriptor, StandardFont? standard, FontFace? program, string? ordering)
    {
        FontClass fontClass = Classify(descriptor, program);
        if (standard is not null)
        {
            yield return standard.Family;
            foreach (string family in BuiltInSubstitutions.GetSubstitutes(standard.Family))
            {
                yield return family;
            }

            fontClass = standard.BuiltInEncoding is not null ? FontClass.Symbol : fontClass;
        }

        foreach (string family in BuiltInSubstitutions.GetSubstitutes(descriptor.FontFamily ?? descriptor.Names.Family))
        {
            yield return family;
        }

        if (ordering is not null && s_collections.TryGetValue(ordering, out (string[] Sans, string[] Serif, string Sample) collection))
        {
            foreach (string family in fontClass == FontClass.Serif ? collection.Serif : collection.Sans)
            {
                yield return family;
            }

            foreach (string family in fontClass == FontClass.Serif ? collection.Sans : collection.Serif)
            {
                yield return family;
            }

            // A Latin font has no use for these characters; the sample character finds a font that has them.
            yield break;
        }

        foreach (string family in s_classFamilies[fontClass])
        {
            yield return family;
            foreach (string substitute in BuiltInSubstitutions.GetSubstitutes(family))
            {
                yield return substitute;
            }
        }

        // The last resort for a class without any font, except for symbols, which the sample character finds.
        if (fontClass != FontClass.Symbol)
        {
            yield return "Arial";
            foreach (string substitute in BuiltInSubstitutions.GetSubstitutes("Arial"))
            {
                yield return substitute;
            }
        }
    }

    // Compares the letters and digits only: a PostScript name has no spaces.
    private string? FindFamily(string? name)
    {
        if (provider is null || string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (_families is null)
        {
            _families = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (FontFamilyInfo family in provider.GetFamilies())
            {
                _families.TryAdd(FontNames.MatchKey(family.Name), family.Name);
            }
        }

        return _families.GetValueOrDefault(FontNames.MatchKey(name));
    }

    private FontResolution? Resolve(string family, bool bold, bool italic)
    {
        if (!_resolutions.TryGetValue((family, bold, italic), out FontResolution? resolution))
        {
            resolution = provider?.Resolve(new FontRequest(family, bold, italic));
            _resolutions.Add((family, bold, italic), resolution);
        }

        return resolution;
    }
}
