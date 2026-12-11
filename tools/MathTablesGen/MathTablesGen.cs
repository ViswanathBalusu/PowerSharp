#!/usr/bin/env dotnet
// MathTablesGen: generates the symbol and math class tables of the equation model (chapter 19, story S19.08).
//
//   dotnet run tools/MathTablesGen/MathTablesGen.cs -- [symbols | class | all | list] [--check] [options]
//
// Commands:
//   all      (default) both tables
//   symbols  T19.08.01 (FR-MTH-111): reads src/PowerSharp/Equations/Latex/Symbols.json, the team-authored map of at
//            least 600 LaTeX math commands to Unicode code points, validates it and writes
//            src/PowerSharp/Equations/Latex/LatexSymbols.g.cs. Validation:
//              - names are unique, a letter-only command or one non-letter character (the grammar of chapter 19 section 6.3);
//              - every code point is assigned in UnicodeData.txt of the pinned UCD (eng/unicode);
//              - every primary command has its own code point (a second name for the same character is an alias);
//              - every command that is also a W3C entity name (checked through the named character references of the
//                WHATWG HTML Living Standard, which are the W3C HTML MathML entity set) maps to the entity's character,
//                or is listed with a reason in "entityExceptions" of the JSON file, and every exception is real.
//            The entity check needs the cached standard (docs/standards/cache/whatwg-html-living-standard.html, fetched by
//            tools/fetch-standards, ignored by git); without it the check is skipped and says so. The output never
//            depends on it.
//   class    T19.08.02 (FR-MTH-183): reads MathClass.txt of UTR #25 (pinned by SHA-256 in MathClassGen.cs; looked up in
//            eng/unicode/17.0.0 and then docs/standards/cache) and writes src/PowerSharp/Equations/MathClass.g.cs.
//   list     prints every command of Symbols.json with its code point and Unicode character name (for review).
//
// Options:
//   --check                write nothing; exit 1 when a committed file differs from a regeneration
//   --root <dir>           repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//   --symbols <file>       Symbols.json (default: src/PowerSharp/Equations/Latex/Symbols.json)
//   --unicode-data <file>  UnicodeData.txt (default: eng/unicode/<current of versions.json>/UnicodeData.txt)
//   --entities <file>      the HTML Living Standard (default: docs/standards/cache/whatwg-html-living-standard.html)
//   --math-class <file>    MathClass.txt
//
// Exit codes: 0 success, 1 check mismatch or invalid data, 2 usage or input error. This tool reads local files only;
// it never uses the network. A regeneration from the same inputs is byte-identical.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:include MathClassGen.cs
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.MathTablesGen;

return MathTablesTool.Run(args, Console.Out, Console.Error);

/// <summary>One command of the symbol table.</summary>
/// <param name="Name">The command name without the backslash.</param>
/// <param name="CodePoint">The code point.</param>
/// <param name="Kind">The kind (a member of the generated <c>LatexSymbolKind</c>).</param>
/// <param name="Package">The package (a member of the generated <c>LatexPackage</c>).</param>
/// <param name="Target">The primary command for an alias; <see langword="null"/> for a primary command.</param>
internal sealed record SymbolEntry(string Name, int CodePoint, string Kind, string Package, string? Target)
{
    /// <summary>Gets whether the command is a second name for the character of another command.</summary>
    public bool IsAlias => Target is not null;
}

/// <summary>The parsed Symbols.json.</summary>
/// <param name="Kinds">The kind names, in enum order.</param>
/// <param name="Packages">The package names, in enum order.</param>
/// <param name="Entries">Every command, sorted ordinally by name.</param>
/// <param name="EntityExceptions">Commands whose character intentionally differs from the entity of the same name, with the reason.</param>
internal sealed record SymbolTable(IReadOnlyList<string> Kinds, IReadOnlyList<string> Packages, IReadOnlyList<SymbolEntry> Entries, IReadOnlyDictionary<string, string> EntityExceptions);

/// <summary>Command line of the tool.</summary>
internal static class MathTablesTool
{
    private const string SymbolsPath = "src/PowerSharp/Equations/Latex/Symbols.json";
    private const string OutputPath = "src/PowerSharp/Equations/Latex/LatexSymbols.g.cs";
    private const string EntitiesPath = "docs/standards/cache/whatwg-html-living-standard.html";

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string command = "all";
        bool check = false;
        string? root = null;
        string? symbols = null;
        string? unicodeData = null;
        string? entities = null;
        string? mathClass = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "all" or "symbols" or "class" or "list":
                    command = args[i];
                    break;
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                case "--symbols" when i + 1 < args.Length:
                    symbols = args[++i];
                    break;
                case "--unicode-data" when i + 1 < args.Length:
                    unicodeData = args[++i];
                    break;
                case "--entities" when i + 1 < args.Length:
                    entities = args[++i];
                    break;
                case "--math-class" when i + 1 < args.Length:
                    mathClass = args[++i];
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

        int result = 0;
        if (command is "all" or "symbols" or "list")
        {
            result = SymbolGenerator.Run(root, command == "list", check, symbols, unicodeData, entities, output, error);
        }

        if (result == 0 && command is "all" or "class")
        {
            result = MathClassGenerator.Run(root, mathClass, check, output, error);
        }

        return result;
    }

    internal static string? FindRoot(string? directory)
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

    internal static string DefaultSymbolsPath => SymbolsPath;

    internal static string DefaultOutputPath => OutputPath;

    internal static string DefaultEntitiesPath => EntitiesPath;
}

/// <summary>Reads, validates and writes the LaTeX symbol table.</summary>
internal static partial class SymbolGenerator
{
    /// <summary>FR-MTH-111: the table maps at least this many commands.</summary>
    public const int MinimumCommands = 600;

    private const int CharsPerLine = 96;

    public static int Run(string root, bool list, bool check, string? symbolsFile, string? unicodeDataFile, string? entitiesFile, TextWriter output, TextWriter error)
    {
        symbolsFile ??= Path.Combine(root, MathTablesTool.DefaultSymbolsPath);
        if (!File.Exists(symbolsFile))
        {
            error.WriteLine($"Symbols.json is missing: {symbolsFile}");
            return 2;
        }

        unicodeDataFile ??= FindUnicodeData(root);
        if (unicodeDataFile is null || !File.Exists(unicodeDataFile))
        {
            error.WriteLine("UnicodeData.txt of the pinned UCD (eng/unicode/<version>/) is missing; pass --unicode-data.");
            return 2;
        }

        SymbolTable table;
        try
        {
            table = Parse(File.ReadAllText(symbolsFile, Encoding.UTF8));
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException)
        {
            error.WriteLine($"{symbolsFile}: {ex.Message}");
            return 1;
        }

        Dictionary<int, string> names = ReadCharacterNames(File.ReadAllLines(unicodeDataFile, Encoding.UTF8), table.Entries.Select(e => e.CodePoint).ToHashSet());
        List<string> problems = [];
        foreach (SymbolEntry entry in table.Entries)
        {
            if (!names.ContainsKey(entry.CodePoint))
            {
                problems.Add($"\\{entry.Name}: U+{entry.CodePoint:X4} is not an assigned character in UnicodeData.txt.");
            }
        }

        if (list)
        {
            foreach (SymbolEntry entry in table.Entries)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{entry.Name,-22} U+{entry.CodePoint:X4}  {char.ConvertFromUtf32(entry.CodePoint),-3} {entry.Kind,-14} {entry.Package,-8} {(entry.IsAlias ? "=" + entry.Target : string.Empty),-18} {names.GetValueOrDefault(entry.CodePoint, "?")}"));
            }

            return problems.Count == 0 ? 0 : Report(problems, error);
        }

        string entityMessage = CheckEntities(table, entitiesFile ?? Path.Combine(root, MathTablesTool.DefaultEntitiesPath), problems);
        if (problems.Count > 0)
        {
            return Report(problems, error);
        }

        string source = Emit(table);
        string target = Path.Combine(root, MathTablesTool.DefaultOutputPath);
        int primary = table.Entries.Count(e => !e.IsAlias);
        if (check)
        {
            string current = File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : string.Empty;
            if (!string.Equals(current.ReplaceLineEndings("\n"), source, StringComparison.Ordinal))
            {
                error.WriteLine($"{MathTablesTool.DefaultOutputPath} differs from a regeneration; run the tool without --check.");
                return 1;
            }

            output.WriteLine($"{MathTablesTool.DefaultOutputPath} is up to date ({table.Entries.Count} commands, {primary} characters). {entityMessage}");
            return 0;
        }

        File.WriteAllText(target, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        output.WriteLine($"Wrote {MathTablesTool.DefaultOutputPath}: {table.Entries.Count} commands ({table.Entries.Count - primary} aliases), {primary} characters. {entityMessage}");
        return 0;
    }

    private static int Report(List<string> problems, TextWriter error)
    {
        foreach (string problem in problems)
        {
            error.WriteLine(problem);
        }

        error.WriteLine($"{problems.Count} problem(s).");
        return 1;
    }

    private static string? FindUnicodeData(string root)
    {
        string versions = Path.Combine(root, "eng", "unicode", "versions.json");
        if (!File.Exists(versions))
        {
            return null;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(versions, Encoding.UTF8));
        string? current = document.RootElement.TryGetProperty("current", out JsonElement element) ? element.GetString() : null;
        return current is null ? null : Path.Combine(root, "eng", "unicode", current, "UnicodeData.txt");
    }

    /// <summary>Reads the names of the requested code points from UnicodeData.txt lines (<c>&lt;..., First&gt;</c> ranges included).</summary>
    public static Dictionary<int, string> ReadCharacterNames(IEnumerable<string> lines, HashSet<int> wanted)
    {
        Dictionary<int, string> names = [];
        int rangeStart = -1;
        foreach (string line in lines)
        {
            string[] fields = line.Split(';');
            if (fields.Length < 2 || !int.TryParse(fields[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int codePoint))
            {
                continue;
            }

            string name = fields[1];
            if (name.EndsWith(", First>", StringComparison.Ordinal))
            {
                rangeStart = codePoint;
                continue;
            }

            if (name.EndsWith(", Last>", StringComparison.Ordinal) && rangeStart >= 0)
            {
                foreach (int cp in wanted.Where(cp => cp >= rangeStart && cp <= codePoint))
                {
                    names[cp] = name.Trim('<', '>').Replace(", Last", string.Empty, StringComparison.Ordinal);
                }

                rangeStart = -1;
                continue;
            }

            if (wanted.Contains(codePoint))
            {
                names[codePoint] = name;
            }
        }

        return names;
    }

    /// <summary>Reads and validates the JSON text.</summary>
    public static SymbolTable Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (!root.TryGetProperty("schema", out JsonElement schema) || schema.GetInt32() != 1)
        {
            throw new InvalidDataException("\"schema\" must be 1.");
        }

        string[] kinds = ReadIdentifierList(root, "kinds");
        string[] packages = ReadIdentifierList(root, "packages");
        Dictionary<string, string> exceptions = [];
        foreach (JsonProperty property in root.GetProperty("entityExceptions").EnumerateObject())
        {
            if (string.IsNullOrWhiteSpace(property.Value.GetString()))
            {
                throw new InvalidDataException($"The entity exception for {property.Name} needs a reason.");
            }

            exceptions[property.Name] = property.Value.GetString()!;
        }

        Dictionary<string, SymbolEntry> byName = new(StringComparer.Ordinal);
        Dictionary<int, SymbolEntry> primaryByCodePoint = [];
        List<(string Alias, string Target, string Kind, string Package)> aliases = [];
        foreach (JsonElement group in root.GetProperty("groups").EnumerateArray())
        {
            string id = group.GetProperty("id").GetString() ?? throw new InvalidDataException("A group has no id.");
            string kind = group.GetProperty("kind").GetString() ?? string.Empty;
            string package = group.GetProperty("package").GetString() ?? string.Empty;
            if (Array.IndexOf(kinds, kind) < 0)
            {
                throw new InvalidDataException($"Group {id}: unknown kind '{kind}'.");
            }

            if (Array.IndexOf(packages, package) < 0)
            {
                throw new InvalidDataException($"Group {id}: unknown package '{package}'.");
            }

            foreach (JsonProperty symbol in group.GetProperty("symbols").EnumerateObject())
            {
                CheckName(symbol.Name, id);
                int codePoint = ParseCodePoint(symbol.Value.GetString(), $"Group {id}, \\{symbol.Name}");
                SymbolEntry entry = new(symbol.Name, codePoint, kind, package, null);
                if (!byName.TryAdd(symbol.Name, entry))
                {
                    throw new InvalidDataException($"Group {id}: the command \\{symbol.Name} is defined twice.");
                }

                if (primaryByCodePoint.TryGetValue(codePoint, out SymbolEntry? other))
                {
                    throw new InvalidDataException($"Group {id}: \\{symbol.Name} and \\{other.Name} both map to U+{codePoint:X4}; declare the second as an alias.");
                }

                primaryByCodePoint[codePoint] = entry;
            }

            if (group.TryGetProperty("aliases", out JsonElement aliasObject))
            {
                foreach (JsonProperty alias in aliasObject.EnumerateObject())
                {
                    CheckName(alias.Name, id);
                    aliases.Add((alias.Name, alias.Value.GetString() ?? string.Empty, kind, package));
                }
            }
        }

        foreach ((string alias, string target, string kind, string package) in aliases)
        {
            if (!byName.TryGetValue(target, out SymbolEntry? primary) || primary.IsAlias)
            {
                throw new InvalidDataException($"The alias \\{alias} points to \\{target}, which is not a primary command.");
            }

            if (!byName.TryAdd(alias, new SymbolEntry(alias, primary.CodePoint, kind, package, target)))
            {
                throw new InvalidDataException($"The command \\{alias} is defined twice.");
            }
        }

        List<SymbolEntry> entries = [.. byName.Values];
        entries.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        if (entries.Count < MinimumCommands)
        {
            throw new InvalidDataException($"The table has {entries.Count} commands; FR-MTH-111 requires at least {MinimumCommands}.");
        }

        if (entries.Count > ushort.MaxValue)
        {
            throw new InvalidDataException("The table no longer fits 16-bit indexes.");
        }

        foreach (string exception in exceptions.Keys)
        {
            if (!byName.ContainsKey(exception))
            {
                throw new InvalidDataException($"The entity exception \\{exception} is not a command of the table.");
            }
        }

        return new SymbolTable(kinds, packages, entries, exceptions);
    }

    private static string[] ReadIdentifierList(JsonElement root, string property)
    {
        string[] values = [.. root.GetProperty(property).EnumerateArray().Select(e => e.GetString() ?? string.Empty)];
        if (values.Length is 0 or > 15 || values.Any(v => !IdentifierPattern().IsMatch(v)) || values.Distinct(StringComparer.Ordinal).Count() != values.Length)
        {
            throw new InvalidDataException($"\"{property}\" must list 1 to 15 distinct identifiers.");
        }

        return values;
    }

    private static void CheckName(string name, string group)
    {
        bool letters = name.Length > 0 && name.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');
        bool controlSymbol = name.Length == 1 && name[0] is > ' ' and <= '~' and not '\\' and not '"';
        if (!letters && !controlSymbol)
        {
            throw new InvalidDataException($"Group {group}: '{name}' is neither letters only nor one printable ASCII non-letter.");
        }
    }

    private static int ParseCodePoint(string? text, string where)
    {
        if (text is null || text.Length is < 4 or > 6 || text.Any(char.IsLower)
            || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value)
            || value is < 0x20 or > 0x10FFFF or (>= 0xD800 and <= 0xDFFF))
        {
            throw new InvalidDataException($"{where}: '{text}' is not an upper-case hexadecimal code point.");
        }

        return value;
    }

    /// <summary>
    /// Compares every command that is also an entity name with the entity's character. Returns the sentence for the
    /// summary line; adds a problem for every disagreement without an exception and for every stale exception.
    /// </summary>
    private static string CheckEntities(SymbolTable table, string entitiesFile, List<string> problems)
    {
        if (!File.Exists(entitiesFile))
        {
            return "Entity check skipped (the HTML Living Standard is not cached; run tools/fetch-standards).";
        }

        Dictionary<string, int> entities = ReadEntities(File.ReadAllText(entitiesFile, Encoding.UTF8));
        int confirmed = 0;
        int excepted = 0;
        foreach (SymbolEntry entry in table.Entries)
        {
            if (!entities.TryGetValue(entry.Name, out int entityCodePoint))
            {
                if (table.EntityExceptions.ContainsKey(entry.Name))
                {
                    problems.Add($"\\{entry.Name}: listed in entityExceptions, but no entity of that name has one character.");
                }

                continue;
            }

            bool same = entityCodePoint == entry.CodePoint;
            bool listed = table.EntityExceptions.ContainsKey(entry.Name);
            if (same && listed)
            {
                problems.Add($"\\{entry.Name}: listed in entityExceptions, but U+{entry.CodePoint:X4} equals the entity.");
            }
            else if (!same && !listed)
            {
                problems.Add($"\\{entry.Name}: U+{entry.CodePoint:X4} differs from the entity &{entry.Name}; = U+{entityCodePoint:X4}; fix the code point or list the command in entityExceptions with a reason.");
            }
            else if (same)
            {
                confirmed++;
            }
            else
            {
                excepted++;
            }
        }

        return $"{confirmed} commands confirmed by the entity of the same name, {excepted} documented exceptions.";
    }

    /// <summary>Reads the names (without the semicolon) of the named character references that stand for exactly one character.</summary>
    public static Dictionary<string, int> ReadEntities(string html)
    {
        int start = html.IndexOf("id=\"named-character-references-table\"", StringComparison.Ordinal);
        int end = start < 0 ? -1 : html.IndexOf("</table>", start, StringComparison.Ordinal);
        if (end < 0)
        {
            throw new InvalidDataException("The HTML Living Standard has no named character reference table.");
        }

        Dictionary<string, int> entities = new(StringComparer.Ordinal);
        foreach (Match match in EntityRowPattern().Matches(html[start..end]))
        {
            string[] code = match.Groups["cp"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (code.Length == 1)
            {
                entities[match.Groups["name"].Value] = int.Parse(code[0].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
        }

        if (entities.Count < 1500)
        {
            throw new InvalidDataException($"Read only {entities.Count} entities; the format of the standard changed.");
        }

        return entities;
    }

    /// <summary>Writes the C# source of <c>LatexSymbols</c>; line endings are LF.</summary>
    public static string Emit(SymbolTable table)
    {
        IReadOnlyList<SymbolEntry> entries = table.Entries;
        StringBuilder names = new();
        List<int> nameStarts = [];
        foreach (SymbolEntry entry in entries)
        {
            nameStarts.Add(names.Length);
            names.Append(entry.Name);
        }

        nameStarts.Add(names.Length);
        List<int> info = [.. entries.Select(e => Array.IndexOf(table.Kinds.ToArray(), e.Kind) | (Array.IndexOf(table.Packages.ToArray(), e.Package) << 4) | (e.IsAlias ? 0x80 : 0))];
        List<(int CodePoint, int Index)> reverse = [.. entries.Select((e, i) => (e.CodePoint, i)).Where(p => !entries[p.i].IsAlias).OrderBy(p => p.CodePoint)];
        int primary = reverse.Count;
        int maxName = entries.Max(e => e.Name.Length);

        StringBuilder s = new();
        s.Append(CultureInfo.InvariantCulture, $$"""
            // <auto-generated/>
            // Copyright (c) PowerSharp contributors. Licensed under the MIT license.
            // Generated by tools/MathTablesGen from src/PowerSharp/Equations/Latex/Symbols.json, a team-authored table whose
            // code points were taken from the Unicode Standard (UCD UnicodeData.txt) and Unicode Technical Report #25 and
            // cross-checked against the W3C XML Entity Definitions for Characters (HTML MathML set).
            // Do not edit: run `dotnet run tools/MathTablesGen/MathTablesGen.cs` (T19.08.01, FR-MTH-111).
            #nullable enable

            using System;

            namespace PowerSharp.Equations;

            /// <summary>What a LaTeX symbol command stands for.</summary>
            internal enum LatexSymbolKind : byte
            {

            """);
        for (int i = 0; i < table.Kinds.Count; i++)
        {
            s.Append(CultureInfo.InvariantCulture, $"    /// <summary>{Describe(table.Kinds[i])}.</summary>\n    {table.Kinds[i]},\n\n");
        }

        s.Length -= 1;
        s.Append("""
            }

            /// <summary>The package that defines a LaTeX symbol command.</summary>
            internal enum LatexPackage : byte
            {

            """);
        foreach (string package in table.Packages)
        {
            string text = package switch
            {
                "Latex" => "The LaTeX kernel and latexsym",
                "Amssymb" => "amssymb (amsfonts)",
                _ => "amsmath, mathtools, stmaryrd or unicode-math",
            };
            s.Append(CultureInfo.InvariantCulture, $"    /// <summary>{text}.</summary>\n    {package},\n\n");
        }

        s.Length -= 1;
        s.Append("""
            }

            /// <summary>A LaTeX symbol command's character and classification.</summary>
            internal readonly struct LatexSymbol
            {
                /// <summary>Initializes a new instance of the <see cref="LatexSymbol"/> struct.</summary>
                /// <param name="codePoint">The code point the command stands for.</param>
                /// <param name="kind">The kind of symbol.</param>
                /// <param name="package">The package that defines the command.</param>
                /// <param name="isAlias">Whether the command is a second name for a character that has a preferred command.</param>
                public LatexSymbol(int codePoint, LatexSymbolKind kind, LatexPackage package, bool isAlias)
                {
                    CodePoint = codePoint;
                    Kind = kind;
                    Package = package;
                    IsAlias = isAlias;
                }

                /// <summary>Gets the code point the command stands for.</summary>
                public int CodePoint { get; }

                /// <summary>Gets the kind of symbol.</summary>
                public LatexSymbolKind Kind { get; }

                /// <summary>Gets the package that defines the command.</summary>
                public LatexPackage Package { get; }

                /// <summary>Gets a value indicating whether the command is a second name; the preferred command of the character is the one that <see cref="LatexSymbols.TryGetCommand"/> returns.</summary>
                public bool IsAlias { get; }
            }


            """);
        s.Append(CultureInfo.InvariantCulture, $$"""
            /// <summary>
            /// The map of LaTeX math symbol commands to Unicode (FR-MTH-111): {{entries.Count}} commands for {{primary}} characters.
            /// Command names are written without the backslash (<c>alpha</c>, <c>leq</c>, <c>{</c>).
            /// </summary>
            /// <remarks>
            /// The names are sorted ordinally and packed into one string; <c>NameStarts</c> holds the offset of each name and
            /// one more for the end, so a lookup is a binary search without allocation. The tables live in the data section
            /// of the assembly (NativeAOT and trimming safe).
            /// </remarks>
            internal static class LatexSymbols
            {
                /// <summary>The number of commands, aliases included.</summary>
                public const int Count = {{entries.Count}};

                /// <summary>The number of characters that have a preferred command.</summary>
                public const int CharacterCount = {{primary}};

                /// <summary>The length of the longest command name.</summary>
                public const int MaxCommandLength = {{maxName}};


            """);
        AppendString(s, "Names", names.ToString());
        AppendNumbers(s, "ushort", "NameStarts", nameStarts, hex: false, perLine: 16);
        AppendNumbers(s, "int", "CodePoints", entries.Select(e => e.CodePoint).ToList(), hex: true, perLine: 12);
        AppendNumbers(s, "byte", "Info", info, hex: true, perLine: 16);
        AppendNumbers(s, "int", "ReverseCodePoints", reverse.Select(r => r.CodePoint).ToList(), hex: true, perLine: 12);
        AppendNumbers(s, "ushort", "ReverseIndexes", reverse.Select(r => r.Index).ToList(), hex: false, perLine: 16);
        s.Append("""
                /// <summary>Gets the symbol a command stands for.</summary>
                /// <param name="command">The command name without the backslash; names are case-sensitive.</param>
                /// <param name="symbol">The symbol when the table has the command.</param>
                /// <returns><see langword="true"/> when the table has the command.</returns>
                public static bool TryGetSymbol(ReadOnlySpan<char> command, out LatexSymbol symbol)
                {
                    int index = IndexOf(command);
                    if (index < 0)
                    {
                        symbol = default;
                        return false;
                    }

                    symbol = GetSymbol(index);
                    return true;
                }

                /// <summary>Gets the code point a command stands for.</summary>
                /// <param name="command">The command name without the backslash; names are case-sensitive.</param>
                /// <param name="codePoint">The code point when the table has the command.</param>
                /// <returns><see langword="true"/> when the table has the command.</returns>
                public static bool TryGetCodePoint(ReadOnlySpan<char> command, out int codePoint)
                {
                    int index = IndexOf(command);
                    codePoint = index < 0 ? 0 : CodePoints[index];
                    return index >= 0;
                }

                /// <summary>Gets the preferred command of a character, the one that <c>ToLatex</c> writes.</summary>
                /// <param name="codePoint">The code point.</param>
                /// <param name="command">The command name without the backslash when the character has one.</param>
                /// <returns><see langword="true"/> when the table has a command for the character.</returns>
                public static bool TryGetCommand(int codePoint, out ReadOnlySpan<char> command)
                {
                    ReadOnlySpan<int> characters = ReverseCodePoints;
                    int low = 0;
                    int high = characters.Length - 1;
                    while (low <= high)
                    {
                        int middle = low + ((high - low) >> 1);
                        if (characters[middle] == codePoint)
                        {
                            command = GetCommand(ReverseIndexes[middle]);
                            return true;
                        }

                        if (characters[middle] < codePoint)
                        {
                            low = middle + 1;
                        }
                        else
                        {
                            high = middle - 1;
                        }
                    }

                    command = default;
                    return false;
                }

                /// <summary>Gets the command at a position of the sorted table.</summary>
                /// <param name="index">The position, from 0 to <see cref="Count"/> - 1.</param>
                /// <returns>The command name without the backslash.</returns>
                public static ReadOnlySpan<char> GetCommand(int index)
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(index);
                    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                    ReadOnlySpan<ushort> starts = NameStarts;
                    return Names.AsSpan(starts[index], starts[index + 1] - starts[index]);
                }

                /// <summary>Gets the symbol at a position of the sorted table.</summary>
                /// <param name="index">The position, from 0 to <see cref="Count"/> - 1.</param>
                /// <returns>The symbol.</returns>
                public static LatexSymbol GetSymbol(int index)
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(index);
                    ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                    int info = Info[index];
                    return new LatexSymbol(CodePoints[index], (LatexSymbolKind)(info & 0x0F), (LatexPackage)((info >> 4) & 0x07), (info & 0x80) != 0);
                }

                private static int IndexOf(ReadOnlySpan<char> command)
                {
                    if (command.IsEmpty || command.Length > MaxCommandLength)
                    {
                        return -1;
                    }

                    ReadOnlySpan<ushort> starts = NameStarts;
                    int low = 0;
                    int high = Count - 1;
                    while (low <= high)
                    {
                        int middle = low + ((high - low) >> 1);
                        int order = Names.AsSpan(starts[middle], starts[middle + 1] - starts[middle]).SequenceCompareTo(command);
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

    private static string Describe(string kind)
    {
        return kind switch
        {
            "Greek" => "A Greek letter (class Alphabetic)",
            "Letter" => "A letter-like symbol such as aleph or ell",
            "Ordinary" => "An ordinary symbol",
            "Relation" => "A relation",
            "BinaryOperator" => "A binary operator",
            "Arrow" => "An arrow or harpoon",
            "LargeOperator" => "A large operator that takes limits",
            "Delimiter" => "A delimiter",
            "Punctuation" => "Punctuation or a control symbol",
            "Space" => "A space",
            _ => kind,
        };
    }

    private static void AppendString(StringBuilder s, string identifier, string value)
    {
        s.Append(CultureInfo.InvariantCulture, $"    private const string {identifier} =\n");
        for (int i = 0; i < value.Length; i += CharsPerLine)
        {
            s.Append("        \"");
            for (int j = i; j < Math.Min(value.Length, i + CharsPerLine); j++)
            {
                char c = value[j];
                if (c < ' ' || c > '~' || c is '"' or '\\')
                {
                    s.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
                }
                else
                {
                    s.Append(c);
                }
            }

            s.Append(i + CharsPerLine >= value.Length ? "\";\n\n" : "\" +\n");
        }
    }

    private static void AppendNumbers(StringBuilder s, string type, string identifier, List<int> values, bool hex, int perLine)
    {
        s.Append(CultureInfo.InvariantCulture, $"    private static ReadOnlySpan<{type}> {identifier} =>\n    [\n");
        for (int i = 0; i < values.Count; i += perLine)
        {
            s.Append("        ");
            s.AppendJoin(", ", values.Skip(i).Take(perLine).Select(v => hex ? "0x" + v.ToString(v > 0xFF ? "X4" : "X2", CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture)));
            s.Append(",\n");
        }

        s.Append("    ];\n\n");
    }

    [GeneratedRegex("""<tr id="entity-[^"]*"(?: class="impl")?><td> <code>(?<name>[A-Za-z0-9]+);</code> </td><td> (?<cp>U\+[0-9A-F]{4,6}(?: U\+[0-9A-F]{4,6})*) </td>""", RegexOptions.CultureInvariant)]
    private static partial Regex EntityRowPattern();

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant)]
    private static partial Regex IdentifierPattern();
}
