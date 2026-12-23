// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Export.Svg.Text;

/// <summary>A face that a document writes text with, and the characters that it is used for.</summary>
internal sealed class SvgFontFace
{
    private readonly SortedSet<int> _codePoints = [];

    internal SvgFontFace(FontFace face, FontFaceIdentity identity, string family)
    {
        Face = face;
        Identity = identity;
        Family = family;
    }

    /// <summary>Gets the face as the font engine reads it.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the identity of the face.</summary>
    public FontFaceIdentity Identity { get; }

    /// <summary>Gets the family name that the document declares, <c>{prefix}ft{n}</c> or, for a file that a deck shares, <c>{prefix}ft{hash}</c>.</summary>
    public string Family { get; }

    /// <summary>Gets the characters written with the face.</summary>
    public IReadOnlySet<int> CodePoints => _codePoints;

    /// <summary>Gets a value indicating whether a cluster of several characters was written, which a browser shapes with the layout tables of the font.</summary>
    public bool NeedsLayout { get; private set; }

    /// <summary>Notes the characters of a segment.</summary>
    /// <param name="segment">The segment.</param>
    public void Add(SvgTextSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        AddAll(segment.Text);
        int characters = 0;
        foreach (Rune _ in segment.Text.EnumerateRunes())
        {
            characters++;
        }

        if (characters > segment.X.Length)
        {
            // A browser composes a letter and its marks when the font has the composed letter, and decomposes when it has not.
            NeedsLayout = true;
            AddAll(Normalizer.Normalize(segment.Text, UnicodeNormalizationForm.Nfc));
            AddAll(Normalizer.Normalize(segment.Text, UnicodeNormalizationForm.Nfd));
        }
    }

    private void AddAll(string text)
    {
        foreach (Rune rune in text.EnumerateRunes())
        {
            _ = _codePoints.Add(rune.Value);
        }
    }
}

/// <summary>Whether a face can be written with, and as what.</summary>
/// <param name="Font">The face, or <see langword="null"/> when its text is written as outlines.</param>
/// <param name="Engine">The face as the font engine reads it, or <see langword="null"/> when its program does not read.</param>
/// <param name="ByName">Whether the text names the family of the face and leaves the font to the viewer.</param>
internal readonly record struct SvgFontUse(SvgFontFace? Font, FontFace? Engine, bool ByName = false);

/// <summary>
/// The fonts of a document, or of a deck whose pages share font files (T29.08.02, FR-SVG-062, FR-SVG-064, FR-SVG-066): one family per face, declared
/// by an <c>@font-face</c> rule with normal weight and style, so that a browser synthesizes nothing.
/// </summary>
internal sealed class SvgFontFaces
{
    private static readonly SortedSet<int> s_probe = [' '];

    private readonly string _prefix;
    private readonly SvgFontMode _mode;
    private readonly DiagnosticsReporter? _reporter;
    private readonly bool _shared;
    private readonly Func<FontFace, bool>? _byName;
    private readonly Dictionary<FontFaceIdentity, SvgFontUse> _uses = [];
    private readonly HashSet<string> _families = new(StringComparer.Ordinal);
    private readonly List<SvgFontFace> _fonts = [];
    private readonly HashSet<SvgFontFace> _onPage = [];
    private readonly Dictionary<SvgFontFace, (string Path, string Href)> _links = [];

    /// <summary>Creates an empty registry.</summary>
    /// <param name="prefix">The ID prefix of the export.</param>
    /// <param name="mode">Where the fonts come from.</param>
    /// <param name="reporter">Receives <c>PS2911</c> for a font that may not be embedded, or <see langword="null"/>.</param>
    /// <param name="shared">Whether the registry belongs to a deck whose pages link the same font files.</param>
    /// <param name="byName">Says which faces are not carried but named, as in the mode <see cref="SvgFontMode.SystemOnly"/> (FR-WEB-073), or <see langword="null"/> for none.</param>
    public SvgFontFaces(string prefix, SvgFontMode mode, DiagnosticsReporter? reporter = null, bool shared = false, Func<FontFace, bool>? byName = null)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        _prefix = prefix;
        _mode = mode;
        _reporter = reporter;
        _shared = shared && mode == SvgFontMode.Link;
        _byName = byName;
    }

    /// <summary>Gets the faces in the order of first use.</summary>
    public IReadOnlyList<SvgFontFace> Fonts => _fonts;

    /// <summary>Gets the number of faces of the current page.</summary>
    public int PageFontCount => _onPage.Count;

    private bool IsWoff2 => _mode != SvgFontMode.EmbedWoff;

    /// <summary>Tells whether the current page writes text with a face.</summary>
    /// <param name="font">A face of this registry.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool IsOnPage(SvgFontFace font)
    {
        return _onPage.Contains(font);
    }

    /// <summary>Starts a page, which declares the fonts that it uses itself.</summary>
    public void BeginPage()
    {
        _onPage.Clear();
    }

    /// <summary>Finds out how text of a face is written.</summary>
    /// <param name="face">The face of a glyph run.</param>
    /// <returns>The face to write with; without one the text is outlines.</returns>
    public SvgFontUse Use(IFontFaceRef face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!_uses.TryGetValue(face.Identity, out SvgFontUse use))
        {
            use = Resolve(face);
            _uses.Add(face.Identity, use);
        }

        return use;
    }

    /// <summary>Notes text that is written with a face.</summary>
    /// <param name="font">The face.</param>
    /// <param name="segments">The segments of the text.</param>
    public void Add(SvgFontFace font, IReadOnlyList<SvgTextSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(segments);
        _ = _onPage.Add(font);
        foreach (SvgTextSegment segment in segments)
        {
            font.Add(segment);
        }
    }

    /// <summary>Writes the <c>style</c> element with the <c>@font-face</c> rules of the page; nothing when the page declares no font (FR-SVG-064).</summary>
    /// <param name="writer">The writer, inside <c>defs</c>.</param>
    /// <param name="profile">The SVG profile.</param>
    /// <param name="resources">The writer of linked files; needed in the mode <see cref="SvgFontMode.Link"/>.</param>
    public void WriteStyle(SvgXmlWriter writer, SvgProfile profile, SvgResourceWriter? resources = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_onPage.Count == 0 || _mode == SvgFontMode.SystemOnly)
        {
            return;
        }

        var css = new StringBuilder();
        foreach (SvgFontFace font in _fonts)
        {
            if (_onPage.Contains(font))
            {
                _ = css.Append("@font-face{font-family:\"").Append(font.Family).Append("\";src:url(");
                AppendSource(css, font, resources);
                _ = css.Append(") format(\"").Append(IsWoff2 ? "woff2" : "woff").Append("\");font-weight:normal;font-style:normal}");
            }
        }

        _ = writer.StartElement("style");
        if (profile == SvgProfile.Svg11)
        {
            _ = writer.Attribute("type", "text/css");
        }

        _ = writer.CData(css.ToString()).EndElement();
    }

    /// <summary>Writes the font files that the pages of a deck share, once the characters of every page are known (FR-SVG-064).</summary>
    /// <param name="resources">The writer of linked files.</param>
    public void WriteSharedFiles(SvgResourceWriter resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        foreach (SvgFontFace font in _fonts)
        {
            if (_links.TryGetValue(font, out (string Path, string Href) link))
            {
                resources.WriteFile(link.Path, SvgFontEmbedder.Woff2MediaType, SvgFontEmbedder.Build(font, woff2: true, _reporter));
            }
        }
    }

    /// <summary>Writes a string of a style sheet: the characters that end it, or that end a <c>style</c> element, are escaped (CSS Syntax Level 3).</summary>
    /// <param name="value">The value.</param>
    /// <param name="quote">The quotation mark.</param>
    /// <returns>The string with its quotation marks.</returns>
    public static string CssString(string value, char quote)
    {
        ArgumentNullException.ThrowIfNull(value);
        StringBuilder text = new StringBuilder(value.Length + 2).Append(quote);
        foreach (char c in value)
        {
            if (c is '\\' or '"' or '\'' or '<' or '>' or '&' || c < ' ' || c == '\u007F')
            {
                _ = text.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
            }
            else
            {
                _ = text.Append(c);
            }
        }

        return text.Append(quote).ToString();
    }

    private void AppendSource(StringBuilder css, SvgFontFace font, SvgResourceWriter? resources)
    {
        string mediaType = IsWoff2 ? SvgFontEmbedder.Woff2MediaType : SvgFontEmbedder.WoffMediaType;
        if (_mode != SvgFontMode.Link)
        {
            _ = css.Append(SvgDataUri.Create(mediaType, SvgFontEmbedder.Build(font, IsWoff2, _reporter)));
            return;
        }

        ArgumentNullException.ThrowIfNull(resources);
        string path = "fonts/" + font.Family + ".woff2";
        if (!_shared)
        {
            _ = css.Append(CssString(resources.Write(SvgResourceKind.Font, path, mediaType, SvgFontEmbedder.Build(font, woff2: true, _reporter)), '"'));
            return;
        }

        if (!_links.TryGetValue(font, out (string Path, string Href) link))
        {
            // The file grows until the last page, so the resource is identified by the program that it is cut from.
            link = resources.Reserve(SvgResourceKind.Font, path, mediaType, new BlobId(font.Identity.ContentHash));
            _links.Add(font, link);
        }

        _ = css.Append(CssString(link.Href, '"'));
    }

    private SvgFontUse Resolve(IFontFaceRef face)
    {
        FontFace? engine = Open(face);
        if (engine is null || _mode == SvgFontMode.SystemOnly)
        {
            return new SvgFontUse(null, engine);
        }

        if (_byName?.Invoke(engine) == true)
        {
            return new SvgFontUse(null, engine, ByName: true);
        }

        if (!SvgFontEmbedder.MayEmbed(engine))
        {
            // PS1205 of the font engine names the font and the permission; PS2911 says what the export did.
            _ = _reporter is null ? null : EmbeddingPolicy.Embed(engine, new SubsetRequest(s_probe), EmbeddingTarget.Svg, _reporter);
            _reporter?.Report(Diagnostics.DiagnosticDescriptors.FontMayNotBeEmbedded3, deduplicationKey: "PS2911|" + Key(face.Identity));
            return new SvgFontUse(null, engine);
        }

        if (!CanSubset(engine))
        {
            return new SvgFontUse(null, engine);
        }

        var font = new SvgFontFace(engine, face.Identity, Family(face.Identity));
        _fonts.Add(font);
        return new SvgFontUse(font, engine);
    }

    // The face as the font engine reads it; null when the program does not read, which leaves the outlines of the reference.
    private static FontFace? Open(IFontFaceRef face)
    {
        if (face is FontFace opened)
        {
            return opened;
        }

        try
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex });
            return faces.Count == 1 ? faces[0] : null;
        }
        catch (Exception exception) when (IsUnusable(exception))
        {
            return null;
        }
    }

    // Tried with one character before any text is written with the face, because at the end of the page it would be too late for outlines. The answer is kept with the subsets.
    private static bool CanSubset(FontFace face)
    {
        return SvgSubsetCache.For(face).CanSubset(face, TrySubset);
    }

    private static bool TrySubset(FontFace face)
    {
        try
        {
            _ = EmbeddingPolicy.Embed(face, new SubsetRequest(s_probe, LayoutClosure: false, KeepLayoutTables: false, Names: SubsetNameTable.Minimal), EmbeddingTarget.Svg);
            return true;
        }
        catch (Exception exception) when (IsUnusable(exception))
        {
            return false;
        }
    }

    private static bool IsUnusable(Exception exception)
    {
        return exception is CorruptDocumentException or InvalidOperationException or ArgumentException or NotSupportedException;
    }

    private static string Key(FontFaceIdentity identity)
    {
        return Convert.ToHexString(identity.ContentHash) + "#" + identity.FaceIndex.ToString(CultureInfo.InvariantCulture);
    }

    // {prefix}ft{n}, or for a deck the first eight digits of the hash of the face, which do not depend on the page (spec 29 section 6.6).
    private string Family(FontFaceIdentity identity)
    {
        if (!_shared)
        {
            return string.Concat(_prefix, "ft", (_fonts.Count + 1).ToString(CultureInfo.InvariantCulture));
        }

        string stem = string.Concat(_prefix, "ft", BlobId.Compute(Encoding.ASCII.GetBytes(Key(identity))).ToHexPrefix(8));
        string family = stem;
        for (int n = 2; !_families.Add(family); n++)
        {
            family = string.Concat(stem, "-", n.ToString(CultureInfo.InvariantCulture));
        }

        return family;
    }
}
