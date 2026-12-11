#!/usr/bin/env dotnet
// PresetColors: generates the preset color enumeration and tables of PowerSharp.Primitives (T04.03.03, FR-CORE-139,
// FR-CORE-141, FR-CORE-143).
//
//   dotnet run tools/CodeGen/PresetColors.cs -- [--check] [--root <dir>] [--input <file>] [--css <file>]
//
// Reads eng/data/st-presetcolorval.tsv, the table of ST_PresetColorVal of ECMA-376-1:2016 (token, RGB value, whether the
// token is in the 1st edition, canonical full-name token), validates it and writes
//   src/PowerSharp.Primitives/Colors/PresetColor.g.cs    the enumeration: one member per token in token order, Unknown last
//   src/PowerSharp.Primitives/Colors/PresetColors.g.cs   GetRgb, GetCanonical, GetToken, GetTokenUtf8, FromToken, IsFirstEditionToken
// The output depends only on the table, so a regeneration from the same table is byte-identical.
//
// Cross-check (FR-CORE-141): when the cached CSS Color Module Level 4 (docs/standards/cache/w3c-css-color-module-level-4.html,
// fetched by tools/fetch-standards, ignored by git) is present, every token is compared with the CSS named color of the same
// name (dk, lt and med read as dark, light and medium), and every difference is printed: a token with
// another RGB value, a token that CSS has no name for, and a CSS name that has no token. Differences are findings for
// spec 04 section 6.11, not errors; without the cached file the cross-check is skipped and says so.
//
//   --check        write nothing; exit 1 when a committed file differs from a regeneration
//   --input <file> the table (default: eng/data/st-presetcolorval.tsv)
//   --css <file>   CSS Color 4 (default: docs/standards/cache/w3c-css-color-module-level-4.html)
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage or input error (including an invalid table). This tool reads local
// files only; it never uses the network.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

return PresetColorsGenerator.Run(args, Console.Out, Console.Error);

/// <summary>One row of the table.</summary>
internal sealed record PresetRow(string Token, string Rgb, bool FirstEdition, string Canonical)
{
    /// <summary>Gets the member name: the token with its first letter in upper case.</summary>
    public string Member => string.Concat(char.ToUpperInvariant(Token[0]).ToString(), Token.AsSpan(1));
}

/// <summary>Reads and validates the table and writes the C# sources.</summary>
internal static partial class PresetColorsGenerator
{
    private const string DefaultInput = "eng/data/st-presetcolorval.tsv";
    private const string DefaultCss = "docs/standards/cache/w3c-css-color-module-level-4.html";
    private const string EnumPath = "src/PowerSharp.Primitives/Colors/PresetColor.g.cs";
    private const string TablesPath = "src/PowerSharp.Primitives/Colors/PresetColors.g.cs";

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? input = null;
        string? css = null;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--input" when i + 1 < args.Length:
                    input = args[++i];
                    break;
                case "--css" when i + 1 < args.Length:
                    css = args[++i];
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                default:
                    error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                    return 2;
            }
        }

        root ??= FindRoot(Directory.GetCurrentDirectory());
        if (root is null)
        {
            error.WriteLine("Cannot find the repository root (a directory that holds PowerSharp.slnx); pass --root.");
            return 2;
        }

        input ??= Path.Combine(root, DefaultInput);
        css ??= Path.Combine(root, DefaultCss);
        if (!File.Exists(input))
        {
            error.WriteLine($"The table {input} does not exist.");
            return 2;
        }

        List<PresetRow> rows;
        try
        {
            rows = ReadTable(File.ReadAllText(input, Encoding.UTF8));
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine($"{input}: {ex.Message}");
            return 2;
        }

        ReportCssDifferences(rows, css, output, error);

        string enumSource = EmitEnum(rows);
        string tablesSource = EmitTables(rows);
        if (check)
        {
            bool stale = false;
            foreach ((string path, string source) in new[] { (EnumPath, enumSource), (TablesPath, tablesSource) })
            {
                string target = Path.Combine(root, path);
                string current = File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : string.Empty;
                if (!string.Equals(current.ReplaceLineEndings("\n"), source, StringComparison.Ordinal))
                {
                    error.WriteLine($"{path} differs from a regeneration; run `dotnet run tools/CodeGen/PresetColors.cs` without --check.");
                    stale = true;
                }
            }

            if (stale)
            {
                return 1;
            }

            output.WriteLine($"{EnumPath} and {TablesPath} are up to date ({rows.Count} tokens).");
            return 0;
        }

        UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllText(Path.Combine(root, EnumPath), enumSource, utf8);
        File.WriteAllText(Path.Combine(root, TablesPath), tablesSource, utf8);
        output.WriteLine($"Wrote {EnumPath} and {TablesPath}: {rows.Count} tokens, {rows.Count(r => r.FirstEdition)} in the 1st edition, {rows.Count(r => r.Token != r.Canonical)} aliases.");
        return 0;
    }

    /// <summary>Parses and validates the table. Rows must be sorted by ordinal token order so that the file reads like the enumeration.</summary>
    public static List<PresetRow> ReadTable(string text)
    {
        List<PresetRow> rows = [];
        HashSet<string> tokens = new(StringComparer.Ordinal);
        HashSet<string> members = new(StringComparer.Ordinal);
        int lineNumber = 0;
        foreach (string line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length != 4)
            {
                throw new InvalidDataException($"line {lineNumber}: expected 4 tab-separated columns, found {fields.Length}.");
            }

            string token = fields[0];
            if (!TokenPattern().IsMatch(token))
            {
                throw new InvalidDataException($"line {lineNumber}: '{token}' is not a token (letters only, starting with a lower-case letter).");
            }

            if (!RgbPattern().IsMatch(fields[1]))
            {
                throw new InvalidDataException($"line {lineNumber}: '{fields[1]}' is not six upper-case hexadecimal digits.");
            }

            bool firstEdition = fields[2] switch
            {
                "1" => true,
                "0" => false,
                _ => throw new InvalidDataException($"line {lineNumber}: the firstEdition column must be 0 or 1."),
            };

            PresetRow row = new(token, fields[1], firstEdition, fields[3]);
            if (!tokens.Add(token) || !members.Add(row.Member))
            {
                throw new InvalidDataException($"line {lineNumber}: the token {token} is listed twice.");
            }

            if (rows.Count > 0 && string.CompareOrdinal(rows[^1].Token, token) >= 0)
            {
                throw new InvalidDataException($"line {lineNumber}: {token} is not in ordinal order after {rows[^1].Token}.");
            }

            rows.Add(row);
        }

        if (rows.Count is < 100 or > 255)
        {
            throw new InvalidDataException($"The table has {rows.Count} tokens; the canonical column is stored in one byte, so 100 to 255 are expected.");
        }

        var byToken = rows.ToDictionary(r => r.Token, StringComparer.Ordinal);
        foreach (PresetRow row in rows)
        {
            if (!byToken.TryGetValue(row.Canonical, out PresetRow? canonical))
            {
                throw new InvalidDataException($"{row.Token}: the canonical token {row.Canonical} is not in the table.");
            }

            if (canonical.Canonical != canonical.Token)
            {
                throw new InvalidDataException($"{row.Token}: the canonical token {row.Canonical} is itself an alias.");
            }

            if (canonical.Rgb != row.Rgb)
            {
                throw new InvalidDataException($"{row.Token}: an alias must have the RGB value of {row.Canonical} ({canonical.Rgb}), not {row.Rgb}.");
            }
        }

        return rows;
    }

    /// <summary>Compares the table with the CSS Color 4 named colors and prints the differences.</summary>
    private static void ReportCssDifferences(List<PresetRow> rows, string cssPath, TextWriter output, TextWriter error)
    {
        if (!File.Exists(cssPath))
        {
            output.WriteLine($"CSS Color 4 cross-check skipped: {cssPath} is not cached (tools/fetch-standards fetches it).");
            return;
        }

        Dictionary<string, string> css = ReadCssNamedColors(File.ReadAllText(cssPath, Encoding.UTF8));
        if (css.Count < 140)
        {
            error.WriteLine($"CSS Color 4 cross-check skipped: found only {css.Count} named colors in {cssPath}; the format of the page changed.");
            return;
        }

        int differences = 0;
        HashSet<string> covered = new(StringComparer.Ordinal);
        foreach (PresetRow row in rows)
        {
            string name = CssName(row.Token);
            covered.Add(name);
            if (!css.TryGetValue(name, out string? rgb))
            {
                output.WriteLine($"CSS difference: token {row.Token} has no CSS named color '{name}'.");
                differences++;
            }
            else if (!string.Equals(rgb, row.Rgb, StringComparison.Ordinal))
            {
                output.WriteLine($"CSS difference: token {row.Token} is {row.Rgb} but CSS '{name}' is {rgb}.");
                differences++;
            }
        }

        foreach (string name in css.Keys.Order(StringComparer.Ordinal))
        {
            if (!covered.Contains(name))
            {
                output.WriteLine($"CSS difference: CSS named color '{name}' ({css[name]}) has no token.");
                differences++;
            }
        }

        output.WriteLine($"CSS Color 4 cross-check: {rows.Count} tokens against {css.Count} named colors, {differences} difference(s).");
    }

    /// <summary>Maps a token to the CSS name that should have its value: dk, lt and med read as dark, light and medium; CSS has the grey spellings too.</summary>
    private static string CssName(string token)
    {
        string name = token;
        if (name.Length > 2 && name.StartsWith("dk", StringComparison.Ordinal) && char.IsUpper(name[2]))
        {
            name = "dark" + name[2..];
        }
        else if (name.Length > 2 && name.StartsWith("lt", StringComparison.Ordinal) && char.IsUpper(name[2]))
        {
            name = "light" + name[2..];
        }
        else if (name.Length > 3 && name.StartsWith("med", StringComparison.Ordinal) && char.IsUpper(name[3]))
        {
            name = "medium" + name[3..];
        }

        return name.ToLowerInvariant();
    }

    /// <summary>Reads the table of section "Named colors" of CSS Color 4: lower-case name to upper-case RRGGBB.</summary>
    private static Dictionary<string, string> ReadCssNamedColors(string html)
    {
        int start = html.IndexOf("id=\"named-colors\"", StringComparison.Ordinal);
        int end = start < 0 ? -1 : html.IndexOf("</table>", start, StringComparison.Ordinal);
        Dictionary<string, string> colors = new(StringComparer.Ordinal);
        if (end < 0)
        {
            return colors;
        }

        foreach (Match match in CssRowPattern().Matches(html[start..end]))
        {
            colors[match.Groups["name"].Value] = match.Groups["rgb"].Value.ToUpperInvariant();
        }

        return colors;
    }

    /// <summary>Writes the C# source of the enumeration; line endings are LF.</summary>
    public static string EmitEnum(List<PresetRow> rows)
    {
        StringBuilder s = new();
        s.Append("""
            // <auto-generated/>
            // Copyright (c) PowerSharp contributors. Licensed under the MIT license.
            // Generated by tools/CodeGen/PresetColors.cs from eng/data/st-presetcolorval.tsv (ST_PresetColorVal of ECMA-376-1:2016).
            // Do not edit: run `dotnet run tools/CodeGen/PresetColors.cs` (T04.03.03, FR-CORE-139).
            #nullable enable

            namespace PowerSharp.Primitives.Colors;

            /// <summary>
            /// A preset color: one member per <c>ST_PresetColorVal</c> token of ECMA-376-1:2016, aliases included, in token order
            /// (FR-CORE-139). <see cref="PresetColors"/> maps members to RGB values and tokens.
            /// </summary>
            /// <remarks>
            /// The abbreviated tokens of the 1st edition (<c>dkBlue</c>, <c>ltGray</c>, <c>medPurple</c>) and the later spellings
            /// (<c>darkBlue</c>, <c>lightGray</c>, <c>mediumPurple</c>, every <c>grey</c> spelling) are members of their own, so that a
            /// file is written back with the token it was read with (SR-CORE-006); <see cref="PresetColors.GetCanonical"/> maps an alias
            /// to its full-name member.
            /// </remarks>
            public enum PresetColor
            {

            """);
        foreach (PresetRow row in rows)
        {
            if (row.Token == row.Canonical)
            {
                s.Append(CultureInfo.InvariantCulture, $"    /// <summary>The preset color <c>{row.Token}</c> (<c>#{row.Rgb}</c>).</summary>\n");
            }
            else
            {
                string canonical = new PresetRow(row.Canonical, row.Rgb, false, row.Canonical).Member;
                s.Append(CultureInfo.InvariantCulture, $"    /// <summary>The preset color <c>{row.Token}</c> (<c>#{row.Rgb}</c>), an alias of <see cref=\"{canonical}\"/>.</summary>\n");
            }

            s.Append(CultureInfo.InvariantCulture, $"    {row.Member},\n\n");
        }

        s.Append("""
                /// <summary>A token that is not an <c>ST_PresetColorVal</c> value; it has no schema token of its own.</summary>
                Unknown,
            }

            """);
        return s.ToString();
    }

    /// <summary>Writes the C# source of <c>PresetColors</c>; line endings are LF.</summary>
    public static string EmitTables(List<PresetRow> rows)
    {
        StringBuilder utf8Tokens = new();
        List<int> starts = [];
        foreach (PresetRow row in rows)
        {
            starts.Add(utf8Tokens.Length);
            utf8Tokens.Append(row.Token);
        }

        starts.Add(utf8Tokens.Length);
        int maxToken = rows.Max(r => r.Token.Length);
        int firstEditionCount = rows.Count(r => r.FirstEdition);
        Dictionary<string, int> index = [];
        for (int i = 0; i < rows.Count; i++)
        {
            index[rows[i].Token] = i;
        }

        StringBuilder s = new();
        s.Append("""
            // <auto-generated/>
            // Copyright (c) PowerSharp contributors. Licensed under the MIT license.
            // Generated by tools/CodeGen/PresetColors.cs from eng/data/st-presetcolorval.tsv (ST_PresetColorVal of ECMA-376-1:2016).
            // Do not edit: run `dotnet run tools/CodeGen/PresetColors.cs` (T04.03.03, FR-CORE-139, FR-CORE-141, FR-CORE-143).
            #nullable enable

            using System;

            namespace PowerSharp.Primitives.Colors;

            /// <summary>
            /// The tables of <see cref="PresetColor"/>: RGB values, canonical members, schema tokens and the 1st-edition flag
            /// (FR-CORE-139, FR-CORE-141, FR-CORE-143).
            /// </summary>
            /// <remarks>
            /// The data is static and read-only. Looking up a token from UTF-16 or UTF-8 characters, and getting the token of a
            /// member, do not allocate. A token that is not in the schema, including one that differs only in case
            /// (<c>AliceBlue</c>), maps to <see cref="PresetColor.Unknown"/>; the caller keeps the raw token in
            /// <see cref="ColorSpec.UnknownToken"/>.
            /// </remarks>
            public static class PresetColors
            {

            """);
        s.Append(CultureInfo.InvariantCulture, $"    /// <summary>Gets the number of <c>ST_PresetColorVal</c> tokens, which is the number of <see cref=\"PresetColor\"/> members except <see cref=\"PresetColor.Unknown\"/>.</summary>\n");
        s.Append(CultureInfo.InvariantCulture, $"    public const int Count = {rows.Count};\n\n");
        s.Append(CultureInfo.InvariantCulture, $"    // The length of the longest token; a longer span cannot be a token.\n    private const int MaxTokenLength = {maxToken};\n\n");
        s.Append("    // Tokens in member order, which is ordinal token order, so that the member number is the position in the sorted table.\n");
        s.Append("    private static readonly string[] s_tokens =\n    [\n");
        foreach (PresetRow row in rows)
        {
            s.Append(CultureInfo.InvariantCulture, $"        \"{row.Token}\",\n");
        }

        s.Append("    ];\n\n");

        s.Append("    // The same tokens as ASCII bytes, one after the other; Utf8Starts holds the offset of each and one more for the end.\n");
        s.Append("    private static ReadOnlySpan<byte> Utf8Tokens =>\n");
        AppendUtf8Literal(s, utf8Tokens.ToString());
        AppendNumbers(s, "private static ReadOnlySpan<ushort> Utf8Starts =>", starts.Select(x => x.ToString(CultureInfo.InvariantCulture)).ToList());

        s.Append("    // Three bytes per member: red, green, blue.\n");
        AppendNumbers(s, "private static ReadOnlySpan<byte> RgbValues =>", rows.SelectMany(r => new[] { r.Rgb[..2], r.Rgb[2..4], r.Rgb[4..] }).Select(h => "0x" + h).ToList());

        s.Append("    // The member number of the canonical (full-name) member of each member.\n");
        AppendNumbers(s, "private static ReadOnlySpan<byte> CanonicalMembers =>", rows.Select(r => index[r.Canonical].ToString(CultureInfo.InvariantCulture)).ToList());

        s.Append(CultureInfo.InvariantCulture, $"    // 1 for the {firstEditionCount} tokens that ECMA-376:2006 (1st edition) lists, 0 for the others.\n");
        AppendNumbers(s, "private static ReadOnlySpan<byte> FirstEditionFlags =>", rows.Select(r => r.FirstEdition ? "1" : "0").ToList());

        s.Append("""
                /// <summary>Gets the RGB value that ECMA-376-1:2016 assigns to a preset color (FR-CORE-141).</summary>
                /// <param name="color">The preset color; an alias has the value of its full-name member.</param>
                /// <returns>The value as red, green and blue bytes.</returns>
                /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="PresetColor.Unknown"/> or not a defined member.</exception>
                public static Rgb24 GetRgb(PresetColor color)
                {
                    if ((uint)color >= Count)
                    {
                        throw CreateException(color);
                    }

                    ReadOnlySpan<byte> values = RgbValues;
                    int offset = (int)color * 3;
                    return new Rgb24(values[offset], values[offset + 1], values[offset + 2]);
                }

                /// <summary>Gets the full-name member that a preset color is an alias of (FR-CORE-139): <c>DkBlue</c> gives <c>DarkBlue</c> and <c>Grey</c> gives <c>Gray</c>.</summary>
                /// <param name="color">The preset color.</param>
                /// <returns>The full-name member; <paramref name="color"/> itself when it is not an alias; <see cref="PresetColor.Unknown"/> when <paramref name="color"/> is <see cref="PresetColor.Unknown"/> or not a defined member.</returns>
                public static PresetColor GetCanonical(PresetColor color)
                {
                    return (uint)color >= Count ? PresetColor.Unknown : (PresetColor)CanonicalMembers[(int)color];
                }

                /// <summary>Gets the schema token of a preset color, for example <c>aliceBlue</c> or <c>dkBlue</c>.</summary>
                /// <param name="color">The preset color.</param>
                /// <returns>The exact token. The same instance is returned on every call.</returns>
                /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="PresetColor.Unknown"/> or not a defined member.</exception>
                public static string GetToken(PresetColor color)
                {
                    if ((uint)color >= Count)
                    {
                        throw CreateException(color);
                    }

                    return s_tokens[(int)color];
                }

                /// <summary>Gets the schema token of a preset color as UTF-8 bytes.</summary>
                /// <param name="color">The preset color.</param>
                /// <returns>The token in ASCII. The memory belongs to the table and is never modified.</returns>
                /// <exception cref="ArgumentOutOfRangeException"><paramref name="color"/> is <see cref="PresetColor.Unknown"/> or not a defined member.</exception>
                public static ReadOnlySpan<byte> GetTokenUtf8(PresetColor color)
                {
                    if ((uint)color >= Count)
                    {
                        throw CreateException(color);
                    }

                    ReadOnlySpan<ushort> starts = Utf8Starts;
                    return Utf8Tokens.Slice(starts[(int)color], starts[(int)color + 1] - starts[(int)color]);
                }

                /// <summary>Finds the preset color of a schema token, comparing ordinally and case-sensitively.</summary>
                /// <param name="token">The token as UTF-16 characters, for example the value of <c>a:prstClr@val</c>.</param>
                /// <returns>The member, or <see cref="PresetColor.Unknown"/> when <paramref name="token"/> is not an <c>ST_PresetColorVal</c> token.</returns>
                public static PresetColor FromToken(ReadOnlySpan<char> token)
                {
                    if (token.Length == 0 || token.Length > MaxTokenLength)
                    {
                        return PresetColor.Unknown;
                    }

                    string[] tokens = s_tokens;
                    int low = 0;
                    int high = tokens.Length - 1;
                    while (low <= high)
                    {
                        int middle = low + ((high - low) >> 1);
                        int order = token.SequenceCompareTo(tokens[middle].AsSpan());
                        if (order == 0)
                        {
                            return (PresetColor)middle;
                        }

                        if (order < 0)
                        {
                            high = middle - 1;
                        }
                        else
                        {
                            low = middle + 1;
                        }
                    }

                    return PresetColor.Unknown;
                }

                /// <summary>Finds the preset color of a schema token, comparing ordinally and case-sensitively.</summary>
                /// <param name="utf8Token">The token as UTF-8 bytes.</param>
                /// <returns>The member, or <see cref="PresetColor.Unknown"/> when the bytes are not an <c>ST_PresetColorVal</c> token.</returns>
                public static PresetColor FromToken(ReadOnlySpan<byte> utf8Token)
                {
                    if (utf8Token.Length == 0 || utf8Token.Length > MaxTokenLength)
                    {
                        return PresetColor.Unknown;
                    }

                    ReadOnlySpan<byte> bytes = Utf8Tokens;
                    ReadOnlySpan<ushort> starts = Utf8Starts;
                    int low = 0;
                    int high = Count - 1;
                    while (low <= high)
                    {
                        int middle = low + ((high - low) >> 1);
                        int order = utf8Token.SequenceCompareTo(bytes.Slice(starts[middle], starts[middle + 1] - starts[middle]));
                        if (order == 0)
                        {
                            return (PresetColor)middle;
                        }

                        if (order < 0)
                        {
                            high = middle - 1;
                        }
                        else
                        {
                            low = middle + 1;
                        }
                    }

                    return PresetColor.Unknown;
                }

                /// <summary>Tells whether a preset color is in the <c>ST_PresetColorVal</c> enumeration of ECMA-376:2006 (1st edition), so that a writer in 1st-edition compatibility mode knows when to substitute a token (FR-CORE-143, SR-CORE-071).</summary>
                /// <param name="color">The preset color.</param>
                /// <returns><see langword="true"/> for the plain names and the <c>dk</c>, <c>lt</c> and <c>med</c> abbreviations; <see langword="false"/> for the <c>dark</c>, <c>light</c>, <c>medium</c> and <c>grey</c> spellings that later editions added, for <see cref="PresetColor.Unknown"/> and for undefined values.</returns>
                public static bool IsFirstEditionToken(PresetColor color)
                {
                    return (uint)color < Count && FirstEditionFlags[(int)color] != 0;
                }

                private static ArgumentOutOfRangeException CreateException(PresetColor color)
                {
                    return new ArgumentOutOfRangeException(
                        nameof(color),
                        color,
                        "The Unknown member and undefined values have no schema token or RGB value.");
                }
            }

            """);
        return s.ToString();
    }

    private static void AppendUtf8Literal(StringBuilder s, string value)
    {
        const int CharsPerLine = 96;
        for (int i = 0; i < value.Length; i += CharsPerLine)
        {
            s.Append("        \"");
            s.Append(value, i, Math.Min(CharsPerLine, value.Length - i));
            s.Append(i + CharsPerLine >= value.Length ? "\"u8;\n\n" : "\"u8 +\n");
        }
    }

    private static void AppendNumbers(StringBuilder s, string declaration, List<string> items)
    {
        const int PerLine = 16;
        s.Append("    ").Append(declaration).Append("\n    [\n");
        for (int i = 0; i < items.Count; i += PerLine)
        {
            s.Append("        ");
            s.AppendJoin(", ", items.Skip(i).Take(PerLine));
            s.Append(",\n");
        }

        s.Append("    ];\n\n");
    }

    private static string? FindRoot(string? directory)
    {
        for (; directory is not null; directory = Path.GetDirectoryName(directory))
        {
            if (File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
            {
                return directory;
            }
        }

        return null;
    }

    [GeneratedRegex("^[a-z][A-Za-z]*$", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();

    [GeneratedRegex("^[0-9A-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex RgbPattern();

    [GeneratedRegex("""id="valdef-color-(?<name>[a-z]+)"[^>]*>[a-z]+</dfn>\s*<td>#(?<rgb>[0-9a-fA-F]{6})""", RegexOptions.CultureInvariant)]
    private static partial Regex CssRowPattern();
}
