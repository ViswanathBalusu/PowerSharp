#!/usr/bin/env dotnet
// PptRecordTable: generates the record type table of the PPT reader (T22.01.02, FR-PPT-011, FR-PPT-012).
//
//   dotnet run tools/PptRecordTable/PptRecordTable.cs -- [--check] [--input <file>] [--root <dir>]
//
// Reads tools/PptRecordTable/ppt-records.csv, the hand-maintained list of every [MS-PPT] and [MS-ODRAW] record type with its name, whether it
// is a container or an atom, the recVer and recInstance the specification requires, and the record types it may lie in, and writes
//
//   src/PowerSharp/Formats/Ppt/Records/RecordType.cs       the RecordType enumeration (one member per record type)
//   src/PowerSharp/Formats/Ppt/Records/RecordTypeTable.cs  the static table: parallel read-only spans sorted by record type, so a lookup is a
//                                                          binary search that allocates nothing and uses no reflection
//
// The CSV records the revision of each specification it was written from; the generated files repeat it. The output depends only on the CSV,
// so a regeneration from the same file is byte-identical.
//
//   --check        write nothing; exit 1 when a committed file differs from a regeneration
//   --input <file> the CSV (default: tools/PptRecordTable/ppt-records.csv)
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success, 1 check mismatch, 2 usage or input error (the message names the CSV line). This tool reads local files only; it never
// uses the network.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository allows no packages beyond
// the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
using System.Globalization;
using System.Text;

return PptRecordTableGenerator.Run(args, Console.Out, Console.Error);

/// <summary>One row of the CSV.</summary>
internal sealed record RecordRow(
    int Line,
    int Value,
    string Name,
    string Kind,
    int? Version,
    int? Instance,
    string[] Parents,
    string Source)
{
    /// <summary>Gets the enumeration member: the specification's name without a leading <c>RT_</c>.</summary>
    public string Member => Name.StartsWith("RT_", StringComparison.Ordinal) ? Name[3..] : Name;
}

/// <summary>The parsed CSV: the rows sorted by record type and the revision lines.</summary>
internal sealed record RecordList(List<RecordRow> Rows, List<string> Revisions);

internal static class PptRecordTableGenerator
{
    private const string DefaultInput = "tools/PptRecordTable/ppt-records.csv";
    private const string EnumPath = "src/PowerSharp/Formats/Ppt/Records/RecordType.cs";
    private const string TablePath = "src/PowerSharp/Formats/Ppt/Records/RecordTypeTable.cs";
    private const string Header = "value,name,kind,version,instance,parents,source";
    private const string RootMarker = "$root";
    private const string Warning = "Do not edit: run `dotnet run tools/PptRecordTable/PptRecordTable.cs` (T22.01.02, FR-PPT-011, FR-PPT-012).";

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
            error.WriteLine($"The record list {input} does not exist.");
            return 2;
        }

        RecordList list;
        try
        {
            list = Parse(File.ReadAllText(input, Encoding.UTF8));
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine($"{input}: {ex.Message}");
            return 2;
        }

        (string Path, string Text)[] outputs =
        [
            (EnumPath, EmitEnum(list)),
            (TablePath, EmitTable(list)),
        ];

        int status = 0;
        foreach ((string path, string text) in outputs)
        {
            string target = Path.Combine(root, path);
            if (check)
            {
                string current = File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : string.Empty;
                if (!string.Equals(current.ReplaceLineEndings("\n"), text, StringComparison.Ordinal))
                {
                    error.WriteLine($"{path} differs from a regeneration; run the tool without --check.");
                    status = 1;
                }
                else
                {
                    output.WriteLine($"{path} is up to date ({list.Rows.Count} record types).");
                }

                continue;
            }

            File.WriteAllText(target, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            output.WriteLine($"Wrote {path}: {list.Rows.Count} record types.");
        }

        return status;
    }

    /// <summary>Reads the CSV, validates every row and the references between rows, and sorts the rows by record type.</summary>
    public static RecordList Parse(string text)
    {
        List<RecordRow> rows = [];
        List<string> revisions = [];
        bool sawHeader = false;
        int lineNumber = 0;
        foreach (string rawLine in text.ReplaceLineEndings("\n").Split('\n'))
        {
            lineNumber++;
            string line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("#revision,", StringComparison.Ordinal))
            {
                string[] parts = line.Split(',', 3);
                if (parts.Length != 3 || parts[1].Length == 0 || parts[2].Length == 0)
                {
                    throw new InvalidDataException($"line {lineNumber}: a #revision line is `#revision,<specification>,<text>`.");
                }

                revisions.Add($"{parts[1]}: {parts[2]}");
                continue;
            }

            if (line[0] == '#')
            {
                continue;
            }

            if (!sawHeader)
            {
                if (!string.Equals(line, Header, StringComparison.Ordinal))
                {
                    throw new InvalidDataException($"line {lineNumber}: expected the header `{Header}`.");
                }

                sawHeader = true;
                continue;
            }

            rows.Add(ParseRow(lineNumber, line));
        }

        if (!sawHeader || rows.Count == 0)
        {
            throw new InvalidDataException("the file has no header or no rows.");
        }

        if (revisions.Count == 0)
        {
            throw new InvalidDataException("the file records no specification revision (#revision lines).");
        }

        rows.Sort(static (a, b) => a.Value.CompareTo(b.Value));
        Validate(rows);
        return new RecordList(rows, revisions);
    }

    private static RecordRow ParseRow(int line, string text)
    {
        string[] f = text.Split(',');
        if (f.Length != 7)
        {
            throw new InvalidDataException($"line {line}: expected 7 fields, found {f.Length}.");
        }

        if (!f[0].StartsWith("0x", StringComparison.Ordinal)
            || !int.TryParse(f[0].AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value)
            || value is < 0 or > 0xFFFF)
        {
            throw new InvalidDataException($"line {line}: the record type `{f[0]}` is not a 16-bit hexadecimal value with 0x.");
        }

        string name = f[1];
        if (name.Length == 0 || !IsIdentifier(name))
        {
            throw new InvalidDataException($"line {line}: the name `{name}` is not an identifier.");
        }

        string kind = f[2];
        if (kind is not ("atom" or "container" or "either"))
        {
            throw new InvalidDataException($"line {line}: the kind `{kind}` is not atom, container or either.");
        }

        int? version = ParseNumber(line, "version", f[3], 15);
        int? instance = ParseNumber(line, "instance", f[4], 4095);
        if (kind == "container")
        {
            if (version is not null and not 15)
            {
                throw new InvalidDataException($"line {line}: a container has recVer 15 (0xF), not {version}.");
            }

            version = 15;
        }

        if (instance is not null && version is null)
        {
            throw new InvalidDataException($"line {line}: an expected instance needs an expected version.");
        }

        string[] parents = f[5].Length == 0 ? [] : f[5].Split(';');
        string source = f[6];
        if (source is not ("MS-PPT" or "MS-ODRAW"))
        {
            throw new InvalidDataException($"line {line}: the source `{source}` is not MS-PPT or MS-ODRAW.");
        }

        return new RecordRow(line, value, name, kind, version, instance, parents, source);
    }

    private static int? ParseNumber(int line, string column, string text, int max)
    {
        if (text.Length == 0)
        {
            return null;
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n > max)
        {
            throw new InvalidDataException($"line {line}: the {column} `{text}` is not a number from 0 to {max}.");
        }

        return n;
    }

    private static bool IsIdentifier(string name)
    {
        if (!(char.IsAsciiLetter(name[0]) || name[0] == '_'))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
            {
                return false;
            }
        }

        return true;
    }

    private static void Validate(List<RecordRow> rows)
    {
        Dictionary<int, RecordRow> byValue = [];
        Dictionary<string, RecordRow> byName = new(StringComparer.Ordinal);
        HashSet<string> members = new(StringComparer.Ordinal);
        foreach (RecordRow row in rows)
        {
            if (!byValue.TryAdd(row.Value, row))
            {
                throw new InvalidDataException($"line {row.Line}: the record type 0x{row.Value:X4} is already listed on line {byValue[row.Value].Line}.");
            }

            if (!byName.TryAdd(row.Name, row))
            {
                throw new InvalidDataException($"line {row.Line}: the name {row.Name} is already listed on line {byName[row.Name].Line}.");
            }

            if (!members.Add(row.Member))
            {
                throw new InvalidDataException($"line {row.Line}: the enumeration member {row.Member} is already used.");
            }
        }

        foreach (RecordRow row in rows)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (string parent in row.Parents)
            {
                if (!seen.Add(parent))
                {
                    throw new InvalidDataException($"line {row.Line}: the parent {parent} is listed twice.");
                }

                if (parent == RootMarker)
                {
                    continue;
                }

                // An atom may enclose a record too: OfficeArtFBSE holds an embedded blip after its fixed fields.
                if (!byName.ContainsKey(parent))
                {
                    throw new InvalidDataException($"line {row.Line}: the parent {parent} is not a record in the file.");
                }
            }
        }
    }

    private static string FormatRevisions(RecordList list)
    {
        return string.Join("; ", list.Revisions);
    }

    /// <summary>Writes the enumeration.</summary>
    public static string EmitEnum(RecordList list)
    {
        StringBuilder sb = new();
        AppendHeader(sb, list);
        sb.Append("namespace PowerSharp.Formats.Ppt.Records;\n\n");
        sb.Append("/// <summary>\n");
        sb.Append("/// The <c>recType</c> of every [MS-PPT] and [MS-ODRAW] record the reader knows (FR-PPT-011): the <c>RecordType</c> enumeration of [MS-PPT]\n");
        sb.Append("/// without the <c>RT_</c> prefix, and the OfficeArt record types of [MS-ODRAW] under their specification names. A value outside this\n");
        sb.Append("/// enumeration is an unknown record (FR-PPT-012); <see cref=\"RecordTypeTable\"/> holds what is known about each member.\n");
        sb.Append("/// </summary>\n");
        sb.Append("internal enum RecordType : ushort\n{\n");
        foreach (RecordRow row in list.Rows)
        {
            sb.Append("    /// <summary>").Append(Summary(row)).Append("</summary>\n");
            sb.Append("    ").Append(row.Member).Append(" = 0x").Append(row.Value.ToString("X4", CultureInfo.InvariantCulture)).Append(",\n\n");
        }

        // Drop the blank line after the last member.
        sb.Length -= 1;
        sb.Append("}\n");
        return sb.ToString();
    }

    private static string Summary(RecordRow row)
    {
        string kind = row.Kind switch
        {
            "container" => "a container",
            "atom" => "an atom",
            _ => "a container or an atom",
        };
        return $"<c>{row.Name}</c> ({row.Source}), {kind}.";
    }

    private static void AppendHeader(StringBuilder sb, RecordList list)
    {
        sb.Append("// <auto-generated/>\n");
        sb.Append("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n");
        sb.Append("// Generated by tools/PptRecordTable from tools/PptRecordTable/ppt-records.csv.\n");
        sb.Append("// Specification revisions: ").Append(FormatRevisions(list)).Append('\n');
        sb.Append("// ").Append(Warning).Append('\n');
        sb.Append("#nullable enable\n\n");
    }

    /// <summary>Writes the table.</summary>
    public static string EmitTable(RecordList list)
    {
        List<RecordRow> rows = list.Rows;
        var parentValue = rows.ToDictionary(static r => r.Name, static r => r.Value, StringComparer.Ordinal);
        parentValue[RootMarker] = 0;

        StringBuilder names = new();
        List<int> nameStarts = [];
        List<int> parentStarts = [];
        List<int> parentData = [];
        foreach (RecordRow row in rows)
        {
            nameStarts.Add(names.Length);
            names.Append(row.Name);
            parentStarts.Add(parentData.Count);
            foreach (string parent in row.Parents)
            {
                parentData.Add(parentValue[parent]);
            }
        }

        nameStarts.Add(names.Length);
        parentStarts.Add(parentData.Count);

        StringBuilder sb = new();
        AppendHeader(sb, list);
        sb.Append("using System;\n\n");
        sb.Append("namespace PowerSharp.Formats.Ppt.Records;\n\n");
        sb.Append("/// <summary>\n");
        sb.Append("/// The static table of the record types of [MS-PPT] and [MS-ODRAW] (FR-PPT-011): per type its name, whether it is a container or an atom,\n");
        sb.Append("/// the <c>recVer</c> and <c>recInstance</c> the specification requires and the types it may lie in. Look a type up with\n");
        sb.Append("/// <see cref=\"TryGet(ushort, out RecordTypeInfo)\"/>.\n");
        sb.Append("/// </summary>\n");
        sb.Append("/// <remarks>\n");
        sb.Append("/// The columns are parallel read-only spans sorted by record type, kept in the data section of the assembly, so a lookup is a binary\n");
        sb.Append("/// search that allocates nothing and uses no reflection (NativeAOT and trimming safe). The expected version is 255 and the expected\n");
        sb.Append("/// instance 65535 where the specification does not fix them or the list has not confirmed them; the parent list is empty where the\n");
        sb.Append("/// placement is not checked, and record type 0 stands for the top level of a stream (<see cref=\"RootParent\"/>).\n");
        sb.Append("/// </remarks>\n");
        sb.Append("internal static class RecordTypeTable\n{\n");
        sb.Append("    /// <summary>The specification revisions the table was written from.</summary>\n");
        sb.Append("    internal const string SpecificationRevision = \"").Append(Escape(FormatRevisions(list))).Append("\";\n\n");
        sb.Append("    /// <summary>The number of record types in the table.</summary>\n");
        sb.Append("    internal const int Count = ").Append(rows.Count.ToString(CultureInfo.InvariantCulture)).Append(";\n\n");
        sb.Append("    /// <summary>The parent type that stands for the top level of a stream: a persist object or a record of the Pictures stream.</summary>\n");
        sb.Append("    internal const ushort RootParent = 0;\n\n");
        sb.Append("    /// <summary>The <see cref=\"ExpectedVersionAt\"/> value of a record whose <c>recVer</c> is not checked.</summary>\n");
        sb.Append("    internal const byte AnyVersion = 255;\n\n");
        sb.Append("    /// <summary>The <see cref=\"ExpectedInstanceAt\"/> value of a record whose <c>recInstance</c> is not checked.</summary>\n");
        sb.Append("    internal const ushort AnyInstance = 65535;\n\n");
        sb.Append("    private const string NameData =\n");
        AppendNameData(sb, names.ToString(), rows);
        sb.Append('\n');

        sb.Append("    /// <summary>Finds the entry of a record type.</summary>\n");
        sb.Append("    /// <param name=\"recordType\">The <c>recType</c> of a record header.</param>\n");
        sb.Append("    /// <param name=\"info\">The entry, or <see langword=\"default\"/> when the type is not in the table.</param>\n");
        sb.Append("    /// <returns><see langword=\"true\"/> when the type is known.</returns>\n");
        sb.Append("    internal static bool TryGet(ushort recordType, out RecordTypeInfo info)\n    {\n");
        sb.Append("        int index = Types.BinarySearch(recordType);\n");
        sb.Append("        if (index < 0)\n        {\n            info = default;\n            return false;\n        }\n\n");
        sb.Append("        info = new RecordTypeInfo(index);\n        return true;\n    }\n\n");

        sb.Append("    /// <summary>Gets the entry at a position of the table, in ascending order of record type.</summary>\n");
        sb.Append("    /// <param name=\"index\">0 to <see cref=\"Count\"/> minus 1.</param>\n");
        sb.Append("    /// <returns>The entry.</returns>\n");
        sb.Append("    /// <exception cref=\"ArgumentOutOfRangeException\"><paramref name=\"index\"/> is outside the table.</exception>\n");
        sb.Append("    internal static RecordTypeInfo At(int index)\n    {\n");
        sb.Append("        ArgumentOutOfRangeException.ThrowIfNegative(index);\n");
        sb.Append("        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);\n");
        sb.Append("        return new RecordTypeInfo(index);\n    }\n\n");

        sb.Append("    /// <summary>Gets the record type at a position of the table.</summary>\n");
        sb.Append("    internal static ushort TypeAt(int index) => Types[index];\n\n");
        sb.Append("    /// <summary>Gets the specification name at a position of the table, as a slice of one shared string.</summary>\n");
        sb.Append("    internal static ReadOnlySpan<char> NameAt(int index) => NameData.AsSpan(NameStarts[index], NameStarts[index + 1] - NameStarts[index]);\n\n");
        sb.Append("    /// <summary>Gets the kind (0 atom, 1 container, 2 either) at a position of the table.</summary>\n");
        sb.Append("    internal static byte KindAt(int index) => Kinds[index];\n\n");
        sb.Append("    /// <summary>Gets the source specification (0 [MS-PPT], 1 [MS-ODRAW]) at a position of the table.</summary>\n");
        sb.Append("    internal static byte SourceAt(int index) => Sources[index];\n\n");
        sb.Append("    /// <summary>Gets the required <c>recVer</c> at a position of the table, or <see cref=\"AnyVersion\"/>.</summary>\n");
        sb.Append("    internal static byte ExpectedVersionAt(int index) => Versions[index];\n\n");
        sb.Append("    /// <summary>Gets the required <c>recInstance</c> at a position of the table, or <see cref=\"AnyInstance\"/>.</summary>\n");
        sb.Append("    internal static ushort ExpectedInstanceAt(int index) => Instances[index];\n\n");
        sb.Append("    /// <summary>Gets the types a record may lie in at a position of the table; empty when the placement is not checked.</summary>\n");
        sb.Append("    internal static ReadOnlySpan<ushort> ParentsAt(int index) => ParentData.Slice(ParentStarts[index], ParentStarts[index + 1] - ParentStarts[index]);\n\n");

        AppendSpan(sb, "ushort", "Types", "The record types, ascending.", rows.Select(static r => (long)r.Value), 4, hex: true);
        AppendSpan(sb, "ushort", "NameStarts", "The offset of each name in NameData, and one more for the end.", nameStarts.Select(static n => (long)n), 4, hex: false);
        AppendSpan(sb, "byte", "Kinds", "0 atom, 1 container, 2 either.", rows.Select(static r => r.Kind switch { "atom" => 0L, "container" => 1L, _ => 2L }), 2, hex: false);
        AppendSpan(sb, "byte", "Sources", "0 [MS-PPT], 1 [MS-ODRAW].", rows.Select(static r => r.Source == "MS-PPT" ? 0L : 1L), 2, hex: false);
        AppendSpan(sb, "byte", "Versions", "The required recVer, or 255.", rows.Select(static r => (long)(r.Version ?? 255)), 2, hex: false);
        AppendSpan(sb, "ushort", "Instances", "The required recInstance, or 65535.", rows.Select(static r => (long)(r.Instance ?? 65535)), 4, hex: false);
        AppendSpan(sb, "ushort", "ParentStarts", "The offset of the parents of each record in ParentData, and one more for the end.", parentStarts.Select(static n => (long)n), 4, hex: false);
        if (parentData.Count == 0)
        {
            throw new InvalidDataException("no record lists a parent.");
        }

        AppendSpan(sb, "ushort", "ParentData", "The allowed parent types of every record, one after the other; 0 is the top level of a stream.", parentData.Select(static n => (long)n), 4, hex: true, last: true);
        sb.Append("}\n");
        return sb.ToString();
    }

    private static void AppendNameData(StringBuilder sb, string all, List<RecordRow> rows)
    {
        // One literal per record keeps the line short and the diff readable; the names are concatenated at compile time.
        for (int i = 0; i < rows.Count; i++)
        {
            sb.Append("        \"").Append(rows[i].Name).Append('"').Append(i == rows.Count - 1 ? ";\n" : " +\n");
        }

        if (all.Length > 0xFFFF)
        {
            throw new InvalidDataException("the names no longer fit 16-bit offsets.");
        }
    }

    private static void AppendSpan(StringBuilder sb, string type, string name, string doc, IEnumerable<long> values, int perLine, bool hex, bool last = false)
    {
        sb.Append("    // ").Append(doc).Append('\n');
        sb.Append("    private static ReadOnlySpan<").Append(type).Append("> ").Append(name).Append(" =>\n    [\n");
        long[] all = [.. values];
        for (int i = 0; i < all.Length; i += perLine)
        {
            sb.Append("       ");
            for (int j = i; j < Math.Min(i + perLine, all.Length); j++)
            {
                string literal = hex
                    ? "0x" + all[j].ToString("X4", CultureInfo.InvariantCulture)
                    : all[j].ToString(CultureInfo.InvariantCulture);
                sb.Append(' ').Append(literal).Append(',');
            }

            sb.Append('\n');
        }

        sb.Append("    ];\n");
        if (!last)
        {
            sb.Append('\n');
        }
    }

    private static string Escape(string text)
    {
        return text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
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
}
