#!/usr/bin/env dotnet
// HtmlEntitiesGen: generates the named character reference tables of the Markdown parser (T40.10.03, FR-ENH-060), of
// the HTML tokenizer (T31.24.02, FR-IMP-344) and of the Markdown subset of text bodies (T11.12.01, FR-TXT-251).
//
//   dotnet run tools/HtmlEntitiesGen/HtmlEntitiesGen.cs -- [--check] [--input <file>] [--root <dir>]
//
// Reads the table of section "Named character references" of the WHATWG HTML Living Standard from the local copy
// docs/standards/cache/whatwg-html-living-standard.html (fetched by tools/fetch-standards, ignored by git) and writes
// src/PowerSharp.Import.Markdown/Parsing/HtmlEntities.cs, src/PowerSharp.Import.Html/Tokenizer/NamedEntities.g.cs and
// src/PowerSharp/RichText/Markdown/MarkdownEntities.g.cs:
// every name as the standard lists it (with the trailing semicolon, and the legacy forms without it), sorted ordinally,
// packed into one string with an offset table, and the replacement characters packed the same way. The files
// differ only in namespace, class name and comments, because each importer references only the core (spec 31
// section 3.3, spec 40), whose internals it does not see. The output depends only on the table, so a regeneration from the same standard is
// byte-identical.
//
//   --check        write nothing; exit 1 when the committed file differs from a regeneration
//   --input <file> the HTML Living Standard file (default: docs/standards/cache/whatwg-html-living-standard.html)
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage or input error. This tool reads local files only; it never uses the
// network. The table is licensed CC BY 4.0 by the WHATWG; the notice is in THIRD-PARTY-NOTICES.md.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

return HtmlEntitiesGenerator.Run(args, Console.Out, Console.Error);

/// <summary>One row of the table: the name as listed (without the ampersand) and the code points it stands for.</summary>
internal sealed record EntityRow(string Name, int[] CodePoints);

/// <summary>One generated file: where it goes, its namespace and class, the task line of its header and its type summary.</summary>
internal sealed record OutputSpec(string Path, string Namespace, string ClassName, string TaskReference, string Summary);

/// <summary>Extracts the WHATWG table and writes the C# source.</summary>
internal static partial class HtmlEntitiesGenerator
{
    private const string DefaultInput = "docs/standards/cache/whatwg-html-living-standard.html";
    private const int CharsPerLine = 96;

    private static readonly OutputSpec[] s_outputs =
    [
        new(
            "src/PowerSharp.Import.Markdown/Parsing/HtmlEntities.cs",
            "PowerSharp.Import.Markdown.Parsing",
            "HtmlEntities",
            "T40.10.03, FR-ENH-060",
            """
            /// The named character references of HTML (WHATWG HTML Living Standard, section "Named character references"):
            /// every name with the characters it stands for. Names are stored as the standard lists them, without the
            /// ampersand: with the trailing semicolon, and for the legacy references also without it. CommonMark recognizes
            /// only the forms with the semicolon (CommonMark 0.31.2, section 2.5).
            """),
        new(
            "src/PowerSharp.Import.Html/Tokenizer/NamedEntities.g.cs",
            "PowerSharp.Import.Html",
            "NamedEntities",
            "T31.24.02, FR-IMP-344",
            """
            /// The named character references of HTML (WHATWG HTML Living Standard, section 13.5 "Named character references"):
            /// every name with the characters it stands for. Names are stored as the standard lists them, without the
            /// ampersand: with the trailing semicolon, and for the legacy references also without it. The tokenizer looks up
            /// the longest name that the input starts with (section 13.2.5.78).
            """),
        new(
            "src/PowerSharp/RichText/Markdown/MarkdownEntities.g.cs",
            "PowerSharp.RichText.Markdown",
            "MarkdownEntities",
            "T11.12.01, FR-TXT-251",
            """
            /// The named character references of HTML (WHATWG HTML Living Standard, section "Named character references"):
            /// every name with the characters it stands for. Names are stored as the standard lists them, without the
            /// ampersand: with the trailing semicolon, and for the legacy references also without it. CommonMark recognizes
            /// only the forms with the semicolon (CommonMark 0.31.2, section 2.5).
            """),
    ];

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? input = null;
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
        if (!File.Exists(input))
        {
            error.WriteLine($"The HTML Living Standard is not cached at {input}. Run tools/fetch-standards first (it needs the owner's approval to use the network).");
            return 2;
        }

        List<EntityRow> rows;
        try
        {
            rows = Extract(File.ReadAllText(input, Encoding.UTF8));
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine(ex.Message);
            return 2;
        }

        int result = 0;
        foreach (OutputSpec spec in s_outputs)
        {
            string source = Emit(rows, spec);
            string target = Path.Combine(root, spec.Path);
            if (check)
            {
                string current = File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : string.Empty;
                if (!string.Equals(current.ReplaceLineEndings("\n"), source, StringComparison.Ordinal))
                {
                    error.WriteLine($"{spec.Path} differs from a regeneration; run the tool without --check.");
                    result = 1;
                    continue;
                }

                output.WriteLine($"{spec.Path} is up to date ({rows.Count} names).");
                continue;
            }

            File.WriteAllText(target, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            output.WriteLine($"Wrote {spec.Path}: {rows.Count} names, {rows.Count(r => r.Name.EndsWith(';'))} with a semicolon.");
        }

        return result;
    }

    /// <summary>Reads the rows of the table that follows <c>id="named-character-references-table"</c>.</summary>
    public static List<EntityRow> Extract(string html)
    {
        int start = html.IndexOf("id=\"named-character-references-table\"", StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidDataException("The file has no element with id=\"named-character-references-table\".");
        }

        int end = html.IndexOf("</table>", start, StringComparison.Ordinal);
        if (end < 0)
        {
            throw new InvalidDataException("The named character reference table is not closed.");
        }

        string table = html[start..end];
        List<EntityRow> rows = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (Match match in RowPattern().Matches(table))
        {
            string name = match.Groups["name"].Value;
            int[] codePoints = [.. match.Groups["cp"].Value
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(cp => int.Parse(cp.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))];
            if (codePoints.Length is < 1 or > 2 || codePoints.Any(cp => cp is < 1 or > 0x10FFFF or (>= 0xD800 and <= 0xDFFF)))
            {
                throw new InvalidDataException($"Unexpected code points for {name}: {match.Groups["cp"].Value}");
            }

            if (!seen.Add(name))
            {
                throw new InvalidDataException($"The name {name} is listed twice.");
            }

            rows.Add(new EntityRow(name, codePoints));
        }

        int rowCount = CountOccurrences(table, "<tr id=\"entity-");
        if (rows.Count != rowCount || rows.Count < 2000)
        {
            throw new InvalidDataException($"Read {rows.Count} names but the table has {rowCount} rows; the format of the standard changed.");
        }

        foreach (EntityRow row in rows)
        {
            if (!row.Name.EndsWith(';') && !seen.Contains(row.Name + ";"))
            {
                throw new InvalidDataException($"The legacy name {row.Name} has no form with a semicolon.");
            }
        }

        rows.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return rows;
    }

    /// <summary>Writes the C# source of one table class; line endings are LF.</summary>
    public static string Emit(List<EntityRow> rows, OutputSpec spec)
    {
        StringBuilder names = new();
        StringBuilder values = new();
        List<int> nameStarts = [];
        List<int> valueStarts = [];
        int maxName = 0;
        foreach (EntityRow row in rows)
        {
            nameStarts.Add(names.Length);
            valueStarts.Add(values.Length);
            names.Append(row.Name);
            foreach (int cp in row.CodePoints)
            {
                values.Append(char.ConvertFromUtf32(cp));
            }

            maxName = Math.Max(maxName, row.Name.Length);
        }

        nameStarts.Add(names.Length);
        valueStarts.Add(values.Length);
        if (names.Length > ushort.MaxValue || values.Length > ushort.MaxValue)
        {
            throw new InvalidDataException("The packed table no longer fits 16-bit offsets.");
        }

        int withSemicolon = rows.Count(r => r.Name.EndsWith(';'));
        StringBuilder s = new();
        s.Append("""
            // <auto-generated/>
            // Copyright (c) PowerSharp contributors. Licensed under the MIT license.
            // Generated by tools/HtmlEntitiesGen from the table of section "Named character references" of the WHATWG HTML
            // Living Standard (Copyright WHATWG (Apple, Google, Mozilla, Microsoft), CC BY 4.0; see THIRD-PARTY-NOTICES.md).

            """);
        s.Append(CultureInfo.InvariantCulture, $"// Do not edit: run `dotnet run tools/HtmlEntitiesGen/HtmlEntitiesGen.cs` ({spec.TaskReference}).\n");
        s.Append("""
            #nullable enable

            using System;


            """);
        s.Append(CultureInfo.InvariantCulture, $"namespace {spec.Namespace};\n\n");
        s.Append("/// <summary>\n");
        s.Append(spec.Summary.ReplaceLineEndings("\n"));
        s.Append('\n');
        s.Append("""
            /// </summary>
            /// <remarks>
            /// The names are sorted ordinally and packed into one string; <c>NameStarts</c> holds the offset of each name
            /// and one more for the end, so a lookup is a binary search without allocation. The replacement characters
            /// are packed the same way. Both offset tables live in the data section of the assembly (NativeAOT and
            /// trimming safe).
            /// </remarks>

            """);
        s.Append(CultureInfo.InvariantCulture, $"internal static class {spec.ClassName}\n{{\n");
        s.Append(CultureInfo.InvariantCulture, $"    /// <summary>The number of names: {rows.Count}, of which {withSemicolon} end with a semicolon.</summary>\n");
        s.Append(CultureInfo.InvariantCulture, $"    public const int Count = {rows.Count};\n\n");
        s.Append(CultureInfo.InvariantCulture, $"    /// <summary>The length of the longest name, including its semicolon.</summary>\n");
        s.Append(CultureInfo.InvariantCulture, $"    public const int MaxNameLength = {maxName};\n\n");
        AppendString(s, "Names", names.ToString(), escapeAll: false);
        AppendOffsets(s, "NameStarts", nameStarts);
        AppendString(s, "Values", values.ToString(), escapeAll: true);
        AppendOffsets(s, "ValueStarts", valueStarts);
        s.Append("""
                /// <summary>Looks up a name.</summary>
                /// <param name="name">The name without the ampersand; it includes the semicolon when the reference has one.</param>
                /// <param name="value">The characters the name stands for (one or two code points).</param>
                /// <returns><see langword="true"/> when the standard lists the name exactly as given (names are case-sensitive).</returns>
                public static bool TryGetValue(ReadOnlySpan<char> name, out ReadOnlySpan<char> value)
                {
                    int index = IndexOf(name);
                    if (index < 0)
                    {
                        value = default;
                        return false;
                    }

                    ReadOnlySpan<ushort> starts = ValueStarts;
                    value = Values.AsSpan(starts[index], starts[index + 1] - starts[index]);
                    return true;
                }

                /// <summary>Gets the name at a position of the sorted table.</summary>
                /// <param name="index">The position, from 0 to <see cref="Count"/> - 1.</param>
                /// <returns>The name, without the ampersand.</returns>
                public static ReadOnlySpan<char> GetName(int index)
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(index);
                    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                    ReadOnlySpan<ushort> starts = NameStarts;
                    return Names.AsSpan(starts[index], starts[index + 1] - starts[index]);
                }

                private static int IndexOf(ReadOnlySpan<char> name)
                {
                    if (name.IsEmpty || name.Length > MaxNameLength)
                    {
                        return -1;
                    }

                    ReadOnlySpan<ushort> starts = NameStarts;
                    int low = 0;
                    int high = Count - 1;
                    while (low <= high)
                    {
                        int middle = low + ((high - low) >> 1);
                        int order = Names.AsSpan(starts[middle], starts[middle + 1] - starts[middle]).SequenceCompareTo(name);
                        if (order == 0)
                        {
                            return middle;
                        }

                        if (order < 0)
                        {
                            low = middle + 1;
                        }
                        else
                        {
                            high = middle - 1;
                        }
                    }

                    return -1;
                }
            }

            """);
        return s.ToString();
    }

    private static void AppendString(StringBuilder s, string identifier, string value, bool escapeAll)
    {
        s.Append(CultureInfo.InvariantCulture, $"    private const string {identifier} =\n");
        int perLine = escapeAll ? CharsPerLine / 6 : CharsPerLine;
        for (int i = 0; i < value.Length; i += perLine)
        {
            s.Append("        \"");
            for (int j = i; j < Math.Min(value.Length, i + perLine); j++)
            {
                char c = value[j];
                if (escapeAll || c < ' ' || c > '~' || c is '"' or '\\')
                {
                    s.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
                }
                else
                {
                    s.Append(c);
                }
            }

            s.Append(i + perLine >= value.Length ? "\";\n\n" : "\" +\n");
        }
    }

    private static void AppendOffsets(StringBuilder s, string identifier, List<int> offsets)
    {
        s.Append(CultureInfo.InvariantCulture, $"    private static ReadOnlySpan<ushort> {identifier} =>\n    [\n");
        const int PerLine = 16;
        for (int i = 0; i < offsets.Count; i += PerLine)
        {
            s.Append("        ");
            s.AppendJoin(", ", offsets.Skip(i).Take(PerLine).Select(o => o.ToString(CultureInfo.InvariantCulture)));
            s.Append(",\n");
        }

        s.Append("    ];\n\n");
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value, StringComparison.Ordinal); i >= 0; i = text.IndexOf(value, i + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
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

    [GeneratedRegex("""<tr id="entity-[^"]*"(?: class="impl")?><td> <code>(?<name>[A-Za-z0-9]+;?)</code> </td><td> (?<cp>U\+[0-9A-F]{4,6}(?: U\+[0-9A-F]{4,6})*) </td>""", RegexOptions.CultureInvariant)]
    private static partial Regex RowPattern();
}
