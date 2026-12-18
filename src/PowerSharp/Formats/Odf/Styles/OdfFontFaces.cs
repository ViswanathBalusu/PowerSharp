// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>The generic font family hint of a font-face declaration, <c>style:font-family-generic</c> (OASIS ODF 1.4 Part 1 section 19.485).</summary>
internal enum OdfFontGenericFamily
{
    /// <summary>The declaration gives no hint.</summary>
    None = 0,

    /// <summary><c>roman</c>: a serif face.</summary>
    Roman,

    /// <summary><c>swiss</c>: a sans-serif face.</summary>
    Swiss,

    /// <summary><c>modern</c>: a monospaced face.</summary>
    Modern,

    /// <summary><c>decorative</c>.</summary>
    Decorative,

    /// <summary><c>script</c>: a handwriting face.</summary>
    Script,

    /// <summary><c>system</c>: the face the system uses for its user interface.</summary>
    System,
}

/// <summary>The pitch hint of a font-face declaration, <c>style:font-pitch</c> (OASIS ODF 1.4 Part 1 section 19.491).</summary>
internal enum OdfFontPitch
{
    /// <summary>The declaration gives no hint.</summary>
    None = 0,

    /// <summary><c>fixed</c>: every glyph has the same advance.</summary>
    Fixed,

    /// <summary><c>variable</c>.</summary>
    Variable,
}

/// <summary>
/// A typeface that a <c>style:font-name</c> reference resolved to (FR-ODP-057): the family name and the hints of its declaration. When the document
/// declares no such face the typeface is the referenced name itself without hints (<see cref="IsDeclared"/> is <see langword="false"/>).
/// </summary>
/// <param name="Name">The family name, unquoted: the first family of <c>svg:font-family</c> that is not a generic CSS keyword, or the face name when the declaration has none.</param>
/// <param name="GenericFamily">The generic family hint.</param>
/// <param name="Pitch">The pitch hint.</param>
/// <param name="Charset">The <c>style:font-charset</c> value as written, or <see langword="null"/>.</param>
/// <param name="Panose">The <c>svg:panose-1</c> classification as 20 hexadecimal digits, or <see langword="null"/>.</param>
/// <param name="IsDeclared">Whether the document has a font-face declaration for the face.</param>
internal sealed record OdfTypeface(string Name, OdfFontGenericFamily GenericFamily, OdfFontPitch Pitch, string? Charset, string? Panose, bool IsDeclared)
{
    private const byte FixedPitch = 1;
    private const byte VariablePitch = 2;

    /// <summary>
    /// Gets the pitch and family byte that the model's <see cref="TextFont.PitchFamily"/> holds, the layout of the Windows <c>LOGFONT</c>
    /// <c>lfPitchAndFamily</c> member: the pitch in the low two bits (fixed 1, variable 2) and the family in the high nibble (roman 0x10, swiss
    /// 0x20, modern 0x30, script 0x40, decorative 0x50; <c>system</c> and no hint 0).
    /// </summary>
    /// <value>The byte, or <see langword="null"/> when the declaration gives neither a generic family nor a pitch.</value>
    public byte? PitchFamily
    {
        get
        {
            if (GenericFamily == OdfFontGenericFamily.None && Pitch == OdfFontPitch.None)
            {
                return null;
            }

            int pitch = Pitch switch
            {
                OdfFontPitch.Fixed => FixedPitch,
                OdfFontPitch.Variable => VariablePitch,
                _ => 0,
            };
            int family = GenericFamily switch
            {
                OdfFontGenericFamily.Roman => 0x10,
                OdfFontGenericFamily.Swiss => 0x20,
                OdfFontGenericFamily.Modern => 0x30,
                OdfFontGenericFamily.Script => 0x40,
                OdfFontGenericFamily.Decorative => 0x50,
                _ => 0,
            };
            return (byte)(pitch | family);
        }
    }

    /// <summary>Gets the character set byte that the model's <see cref="TextFont.Charset"/> holds, the Windows character set number of <see cref="Charset"/>, or <see langword="null"/> when there is none or it has no Windows number.</summary>
    public byte? WindowsCharset => OdfFontCharsets.TryGetWindowsCharset(Charset, out byte value) ? value : null;

    /// <summary>Makes the font reference of the model for this typeface.</summary>
    /// <returns>A font with the typeface name, the PANOSE digits, <see cref="PitchFamily"/> and <see cref="WindowsCharset"/>.</returns>
    public TextFont ToTextFont()
    {
        return new TextFont(Name, Panose, PitchFamily, WindowsCharset);
    }
}

/// <summary>The font references of a text-properties element, one for each script (FR-ODP-057).</summary>
/// <param name="Latin">The face of <c>style:font-name</c>, or <see langword="null"/> when the element has none.</param>
/// <param name="EastAsian">The face of <c>style:font-name-asian</c>, or <see langword="null"/>.</param>
/// <param name="Complex">The face of <c>style:font-name-complex</c>, or <see langword="null"/>.</param>
internal readonly record struct OdfFontReferences(OdfTypeface? Latin, OdfTypeface? EastAsian, OdfTypeface? Complex);

/// <summary>Where an embedded or named font of a font-face declaration comes from (<c>svg:font-face-src</c>, FR-ODP-258).</summary>
/// <param name="Href">The <c>xlink:href</c> of <c>svg:font-face-uri</c>: a path in the package (<c>Fonts/...</c>), or <see langword="null"/>.</param>
/// <param name="Format">The <c>svg:string</c> of the <c>svg:font-face-format</c> child (<c>truetype</c>, <c>opentype</c>, ...), or <see langword="null"/>.</param>
/// <param name="LocalName">The <c>svg:name</c> of <c>svg:font-face-name</c>: an installed font by name, or <see langword="null"/>.</param>
internal readonly record struct OdfFontFaceSource(string? Href, string? Format, string? LocalName);

/// <summary>The Windows character set numbers of the character set names that <c>style:font-charset</c> holds.</summary>
internal static class OdfFontCharsets
{
    private static readonly FrozenDictionary<string, byte> s_byName = BuildTable();

    /// <summary>Looks up the Windows character set number (the <c>lfCharSet</c> of <c>LOGFONT</c>) of an IANA character set name.</summary>
    /// <param name="name">The <c>style:font-charset</c> value; the comparison ignores case and does not depend on the culture.</param>
    /// <param name="value">The number, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> for <c>x-symbol</c> and the names of the Windows and ISO 8859 character sets and the East Asian multi-byte sets listed in the table.</returns>
    public static bool TryGetWindowsCharset(string? name, out byte value)
    {
        value = 0;
        return !string.IsNullOrEmpty(name) && s_byName.TryGetValue(name, out value);
    }

    private static FrozenDictionary<string, byte> BuildTable()
    {
        var table = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        void Add(byte number, params string[] names)
        {
            foreach (string name in names)
            {
                table.Add(name, number);
            }
        }

        Add(0, "windows-1252", "iso-8859-1", "us-ascii");
        Add(2, "x-symbol");
        Add(77, "macintosh", "x-mac-roman");
        Add(128, "shift_jis", "windows-31j", "windows-932");
        Add(129, "euc-kr", "windows-949");
        Add(130, "johab", "windows-1361");
        Add(134, "gb2312", "gbk", "windows-936");
        Add(136, "big5", "windows-950");
        Add(161, "windows-1253", "iso-8859-7");
        Add(162, "windows-1254", "iso-8859-9");
        Add(163, "windows-1258");
        Add(177, "windows-1255", "iso-8859-8");
        Add(178, "windows-1256", "iso-8859-6");
        Add(186, "windows-1257", "iso-8859-4", "iso-8859-13");
        Add(204, "windows-1251", "iso-8859-5", "koi8-r", "koi8-u");
        Add(222, "windows-874", "tis-620", "iso-8859-11");
        Add(238, "windows-1250", "iso-8859-2");
        return table.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// A <c>style:font-face</c> declaration of <c>office:font-face-decls</c> (FR-ODP-057): <c>style:name</c>, <c>svg:font-family</c>,
/// <c>style:font-family-generic</c>, <c>style:font-pitch</c>, <c>style:font-charset</c> and, for the embedded fonts of FR-ODP-258, the
/// <c>svg:font-face-src</c> sources and the face's style (<c>svg:font-weight</c>, <c>svg:font-style</c>, <c>svg:font-stretch</c>).
/// </summary>
internal sealed class OdfFontFace
{
    private const int MaxFamilies = 32;

    private static readonly string[] s_noFamilies = [];

    private OdfFontFace(
        string name,
        OdfStyleSource source,
        OdfStyleElement element,
        string[] families,
        OdfFontGenericFamily genericFamily,
        OdfFontPitch pitch,
        string? panose,
        OdfFontFaceSource[] sources)
    {
        Name = name;
        Source = source;
        Element = element;
        Families = families;
        GenericFamily = genericFamily;
        Pitch = pitch;
        Charset = NonEmpty(element.GetAttribute(OdfNamespace.Style, "font-charset"));
        Panose = panose;
        Sources = sources;
        StyleName = NonEmpty(element.GetAttribute(OdfNamespace.Style, "font-style-name"));
        Weight = NonEmpty(element.GetAttribute(OdfNamespace.Svg, "font-weight"));
        FontStyle = NonEmpty(element.GetAttribute(OdfNamespace.Svg, "font-style"));
        Stretch = NonEmpty(element.GetAttribute(OdfNamespace.Svg, "font-stretch"));
        Typeface = ChooseTypeface(families, name);
    }

    /// <summary>Gets the <c>style:name</c> that <c>style:font-name</c> references use, compared as given.</summary>
    public string Name { get; }

    /// <summary>Gets the file the declaration was read from.</summary>
    public OdfStyleSource Source { get; }

    /// <summary>Gets the element, whole, so that the declaration can be written back.</summary>
    public OdfStyleElement Element { get; }

    /// <summary>Gets the families of <c>svg:font-family</c>, unquoted, in order (at most 32); empty when the declaration has none.</summary>
    public IReadOnlyList<string> Families { get; }

    /// <summary>Gets the family name that the face stands for: the first family that is not a generic CSS keyword (<c>serif</c>, <c>sans-serif</c>, <c>monospace</c>, <c>cursive</c>, <c>fantasy</c>), else the first family, else <see cref="Name"/>.</summary>
    public string Typeface { get; }

    /// <summary>Gets the generic family hint: <c>style:font-family-generic</c>, or when that is missing the generic CSS keyword of <c>svg:font-family</c> (<c>serif</c> roman, <c>sans-serif</c> swiss, <c>monospace</c> modern, <c>cursive</c> script, <c>fantasy</c> decorative).</summary>
    public OdfFontGenericFamily GenericFamily { get; }

    /// <summary>Gets the pitch hint, <c>style:font-pitch</c>.</summary>
    public OdfFontPitch Pitch { get; }

    /// <summary>Gets <c>style:font-charset</c> as written (<c>x-symbol</c> for a symbol font), or <see langword="null"/>.</summary>
    public string? Charset { get; }

    /// <summary>Gets <c>svg:panose-1</c> as 20 hexadecimal digits, or <see langword="null"/> when the declaration has none or it is not ten numbers from 0 to 255.</summary>
    public string? Panose { get; }

    /// <summary>Gets <c>style:font-style-name</c> (<c>Bold Italic</c>), or <see langword="null"/>.</summary>
    public string? StyleName { get; }

    /// <summary>Gets <c>svg:font-weight</c> as written (<c>normal</c>, <c>bold</c>, <c>100</c> to <c>900</c>), or <see langword="null"/>.</summary>
    public string? Weight { get; }

    /// <summary>Gets <c>svg:font-style</c> as written (<c>normal</c>, <c>italic</c>, <c>oblique</c>), or <see langword="null"/>.</summary>
    public string? FontStyle { get; }

    /// <summary>Gets <c>svg:font-stretch</c> as written, or <see langword="null"/>.</summary>
    public string? Stretch { get; }

    /// <summary>Gets the <c>svg:font-face-src</c> sources, in document order: the embedded font files and the installed fonts the declaration names.</summary>
    public IReadOnlyList<OdfFontFaceSource> Sources { get; }

    /// <summary>Makes the typeface that references to this face resolve to.</summary>
    /// <returns>The typeface, declared.</returns>
    public OdfTypeface ToTypeface()
    {
        return new OdfTypeface(Typeface, GenericFamily, Pitch, Charset, Panose, IsDeclared: true);
    }

    /// <summary>Splits an <c>svg:font-family</c> value, a comma separated list of family names in the CSS syntax (a name with spaces is quoted).</summary>
    /// <param name="value">The attribute value.</param>
    /// <returns>The names without quotes and without white space around them; an empty entry is left out; at most 32 are returned.</returns>
    public static IReadOnlyList<string> ParseFamilyList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return s_noFamilies;
        }

        var families = new List<string>();
        var current = new StringBuilder();
        char quote = '\0';
        foreach (char c in value)
        {
            if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
                else
                {
                    _ = current.Append(c);
                }

                continue;
            }

            if (c is '\'' or '"')
            {
                quote = c;
                continue;
            }

            if (c == ',')
            {
                if (!Flush(families, current))
                {
                    return families;
                }

                continue;
            }

            _ = current.Append(c);
        }

        _ = Flush(families, current);
        return families;
    }

    /// <summary>Reads the declaration of an element.</summary>
    /// <param name="element">The <c>style:font-face</c> element.</param>
    /// <param name="source">The file it was read from.</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <returns>The declaration, or <see langword="null"/> when it has no <c>style:name</c> (reported with PS2308).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public static OdfFontFace? Create(OdfStyleElement element, OdfStyleSource source, OperationScope scope, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(scope);
        string? rawName = element.GetAttribute(OdfNamespace.Style, "name");
        if (!OdfName.TryRead(rawName, scope, "style:name", location, out string name))
        {
            if (rawName is null)
            {
                OdfValueSupport.ReportInvalid(scope, "style:name", location);
            }

            return null;
        }

        IReadOnlyList<string> families = ParseFamilyList(element.GetAttribute(OdfNamespace.Svg, "font-family"));
        OdfFontGenericFamily generic = ReadGeneric(element, scope, location);
        if (generic == OdfFontGenericFamily.None)
        {
            generic = GenericOfKeywords(families);
        }

        OdfFontPitch pitch = ReadPitch(element, scope, location);
        string? panose = ReadPanose(element, scope, location);
        return new OdfFontFace(name, source, element, [.. families], generic, pitch, panose, ReadSources(element));
    }

    // Adds the family collected so far; returns false when the list is full and the rest of the value is to be ignored.
    private static bool Flush(List<string> families, StringBuilder current)
    {
        string text = current.ToString().Trim();
        _ = current.Clear();
        if (text.Length > 0)
        {
            families.Add(text);
        }

        return families.Count < MaxFamilies;
    }

    private static string ChooseTypeface(string[] families, string name)
    {
        foreach (string family in families)
        {
            if (KeywordGeneric(family) == OdfFontGenericFamily.None)
            {
                return family;
            }
        }

        return families.Length > 0 ? families[0] : name;
    }

    private static OdfFontGenericFamily KeywordGeneric(string family)
    {
        if (string.Equals(family, "serif", StringComparison.OrdinalIgnoreCase))
        {
            return OdfFontGenericFamily.Roman;
        }

        if (string.Equals(family, "sans-serif", StringComparison.OrdinalIgnoreCase))
        {
            return OdfFontGenericFamily.Swiss;
        }

        if (string.Equals(family, "monospace", StringComparison.OrdinalIgnoreCase))
        {
            return OdfFontGenericFamily.Modern;
        }

        if (string.Equals(family, "cursive", StringComparison.OrdinalIgnoreCase))
        {
            return OdfFontGenericFamily.Script;
        }

        return string.Equals(family, "fantasy", StringComparison.OrdinalIgnoreCase) ? OdfFontGenericFamily.Decorative : OdfFontGenericFamily.None;
    }

    private static OdfFontGenericFamily GenericOfKeywords(IReadOnlyList<string> families)
    {
        foreach (string family in families)
        {
            OdfFontGenericFamily generic = KeywordGeneric(family);
            if (generic != OdfFontGenericFamily.None)
            {
                return generic;
            }
        }

        return OdfFontGenericFamily.None;
    }

    private static OdfFontGenericFamily ReadGeneric(OdfStyleElement element, OperationScope scope, DiagnosticLocation? location)
    {
        string? text = element.GetAttribute(OdfNamespace.Style, "font-family-generic");
        if (text is null)
        {
            return OdfFontGenericFamily.None;
        }

        switch (text)
        {
            case "roman":
                return OdfFontGenericFamily.Roman;
            case "swiss":
                return OdfFontGenericFamily.Swiss;
            case "modern":
                return OdfFontGenericFamily.Modern;
            case "decorative":
                return OdfFontGenericFamily.Decorative;
            case "script":
                return OdfFontGenericFamily.Script;
            case "system":
                return OdfFontGenericFamily.System;
            default:
                OdfValueSupport.ReportInvalid(scope, "style:font-family-generic", location);
                return OdfFontGenericFamily.None;
        }
    }

    private static OdfFontPitch ReadPitch(OdfStyleElement element, OperationScope scope, DiagnosticLocation? location)
    {
        string? text = element.GetAttribute(OdfNamespace.Style, "font-pitch");
        switch (text)
        {
            case null:
                return OdfFontPitch.None;
            case "fixed":
                return OdfFontPitch.Fixed;
            case "variable":
                return OdfFontPitch.Variable;
            default:
                OdfValueSupport.ReportInvalid(scope, "style:font-pitch", location);
                return OdfFontPitch.None;
        }
    }

    // svg:panose-1 is ten numbers separated by spaces; the model holds the ten bytes as 20 hexadecimal digits.
    private static string? ReadPanose(OdfStyleElement element, OperationScope scope, DiagnosticLocation? location)
    {
        string? text = element.GetAttribute(OdfNamespace.Svg, "panose-1");
        if (text is null)
        {
            return null;
        }

        var digits = new StringBuilder(20);
        int count = 0;
        foreach (string part in text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!OdfNumber.TryParseInt32(part, out int number) || number is < 0 or > 255 || ++count > 10)
            {
                count = -1;
                break;
            }

            _ = digits.Append(number.ToString("X2", CultureInfo.InvariantCulture));
        }

        if (count != 10)
        {
            OdfValueSupport.ReportInvalid(scope, "svg:panose-1", location);
            return null;
        }

        return digits.ToString();
    }

    private static OdfFontFaceSource[] ReadSources(OdfStyleElement element)
    {
        List<OdfFontFaceSource>? sources = null;
        foreach (OdfStyleElement src in element.Children)
        {
            if (!src.Is(OdfNamespace.Svg, "font-face-src"))
            {
                continue;
            }

            foreach (OdfStyleElement child in src.Children)
            {
                if (child.Is(OdfNamespace.Svg, "font-face-uri"))
                {
                    string? format = NonEmpty(child.FindChild(OdfNamespace.Svg, "font-face-format")?.GetAttribute(OdfNamespace.Svg, "string"));
                    (sources ??= []).Add(new OdfFontFaceSource(NonEmpty(child.GetAttribute(OdfNamespace.Xlink, "href")), format, null));
                }
                else if (child.Is(OdfNamespace.Svg, "font-face-name"))
                {
                    (sources ??= []).Add(new OdfFontFaceSource(null, null, NonEmpty(child.GetAttribute(OdfNamespace.Svg, "name"))));
                }
            }
        }

        return sources is null ? [] : [.. sources];
    }

    private static string? NonEmpty(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

/// <summary>
/// The font-face declarations of a document (FR-ODP-050, FR-ODP-057): the <c>style:font-face</c> elements of <c>office:font-face-decls</c> of
/// <c>styles.xml</c> and of <c>content.xml</c>, and the resolution of <c>style:font-name</c>, <c>style:font-name-asian</c> and
/// <c>style:font-name-complex</c> references to typefaces.
/// </summary>
/// <remarks>
/// <para>
/// Each file declares the faces its own styles use, so the declarations are scoped to the file like automatic styles are. A lookup that names a
/// file finds the declaration of that file first and, when the file has none, the declaration of the other file: producers repeat the
/// declarations in both files, and a style of one file may use a face that only the other declares.
/// </para>
/// <para>
/// A name that is declared more than once in one file keeps the first declaration and reports PS2306. A reference to a face that no file
/// declares is not an error: ODF allows the face name to be the family name itself, so the reference resolves to a typeface of that name without
/// hints, with <see cref="OdfTypeface.IsDeclared"/> false.
/// </para>
/// </remarks>
internal sealed class OdfFontFaces
{
    private readonly OperationScope _scope;
    private readonly Dictionary<string, OdfFontFace>[] _bySource = [new(StringComparer.Ordinal), new(StringComparer.Ordinal)];
    private readonly List<OdfFontFace> _faces = [];

    /// <summary>Initializes an empty set of declarations.</summary>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    public OdfFontFaces(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
    }

    /// <summary>Gets every declaration read, including repeated ones, in the order they were read.</summary>
    public IReadOnlyList<OdfFontFace> Faces => _faces;

    /// <summary>Adds the declaration of a <c>style:font-face</c> element.</summary>
    /// <param name="element">The element.</param>
    /// <param name="source">The file it was read from.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <returns>The declaration; <see langword="null"/> when the element has no name (PS2308). A repeated name is returned too, and reported with PS2306.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public OdfFontFace? Add(OdfStyleElement element, OdfStyleSource source, DiagnosticLocation? location = null)
    {
        Dictionary<string, OdfFontFace> map = MapOf(source);
        var face = OdfFontFace.Create(element, source, _scope, location);
        if (face is null)
        {
            return null;
        }

        _faces.Add(face);
        if (!map.TryAdd(face.Name, face))
        {
            _scope.Diagnostics.Report(
                DiagnosticDescriptors.UnresolvedOrDuplicateReference,
                location,
                deduplicationKey: "duplicate-font-face:" + source.ToString() + ":" + face.Name);
        }

        return face;
    }

    /// <summary>Finds a declaration by its <c>style:name</c>.</summary>
    /// <param name="name">The face name; the comparison is ordinal.</param>
    /// <param name="scope">The file of the style that refers to it; its declarations are looked at first.</param>
    /// <param name="face">The declaration, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when either file declares the face.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryGetFace(string? name, OdfStyleSource scope, out OdfFontFace face)
    {
        Dictionary<string, OdfFontFace> own = MapOf(scope);
        face = null!;
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        OdfStyleSource otherSource = scope == OdfStyleSource.Styles ? OdfStyleSource.Content : OdfStyleSource.Styles;
        if (own.TryGetValue(name, out OdfFontFace? found) || MapOf(otherSource).TryGetValue(name, out found))
        {
            face = found;
            return true;
        }

        return false;
    }

    /// <summary>Resolves the face name of a <c>style:font-name</c>, <c>style:font-name-asian</c> or <c>style:font-name-complex</c> attribute to a typeface (FR-ODP-057).</summary>
    /// <param name="fontName">The attribute value.</param>
    /// <param name="scope">The file of the style that refers to it.</param>
    /// <returns>The typeface; one named like the reference and without hints when no file declares the face; <see langword="null"/> when <paramref name="fontName"/> is missing or empty.</returns>
    public OdfTypeface? Resolve(string? fontName, OdfStyleSource scope)
    {
        if (string.IsNullOrEmpty(fontName))
        {
            return null;
        }

        return TryGetFace(fontName, scope, out OdfFontFace? face)
            ? face.ToTypeface()
            : new OdfTypeface(fontName, OdfFontGenericFamily.None, OdfFontPitch.None, null, null, IsDeclared: false);
    }

    /// <summary>Resolves the three font references of a <c>style:text-properties</c> element (FR-ODP-057).</summary>
    /// <param name="textProperties">The element, or <see langword="null"/>.</param>
    /// <param name="scope">The file of the style that has it.</param>
    /// <returns>The typeface of each script; <see langword="null"/> for a reference that the element does not have.</returns>
    public OdfFontReferences ResolveReferences(OdfStyleElement? textProperties, OdfStyleSource scope)
    {
        if (textProperties is null)
        {
            return default;
        }

        return new OdfFontReferences(
            Resolve(textProperties.GetAttribute(OdfNamespace.Style, "font-name"), scope),
            Resolve(textProperties.GetAttribute(OdfNamespace.Style, "font-name-asian"), scope),
            Resolve(textProperties.GetAttribute(OdfNamespace.Style, "font-name-complex"), scope));
    }

    private Dictionary<string, OdfFontFace> MapOf(OdfStyleSource source)
    {
        int index = (int)source;
        return (uint)index < (uint)_bySource.Length ? _bySource[index] : throw new ArgumentOutOfRangeException(nameof(source));
    }
}
