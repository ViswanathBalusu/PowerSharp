// MathClassGen: the Unicode math class table of chapter 19 section 6.6.2 (T19.08.02, FR-MTH-183).
//
// Included by MathTablesGen.cs. Reads MathClass.txt of Unicode Technical Report #25 and writes
// src/PowerSharp/Equations/MathClass.g.cs: the 15 classes of the file as an enum, the atom classes of the TeX-style
// spacing table, the lookup by code point and the mapping of section 6.6.2 from the first to the second.
//
// MathClass.txt is "not formally part of the Unicode Character Database" (its own header) and lives under
// https://www.unicode.org/Public/math/<version>/ , named by the bibliography of UTR #25. The input is pinned here by
// its SHA-256 and by the "Data file version" line, so a different file fails the run instead of changing the table.
// The output depends only on the input bytes: a regeneration is byte-identical.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.MathTablesGen;

/// <summary>A run of consecutive code points that share one math class.</summary>
/// <param name="First">The first code point.</param>
/// <param name="Last">The last code point (inclusive).</param>
/// <param name="Class">The one-letter class of <c>MathClass.txt</c>.</param>
internal sealed record MathClassRun(int First, int Last, char Class);

/// <summary>Reads <c>MathClass.txt</c> and writes the C# source of the class table.</summary>
internal static class MathClassGenerator
{
    /// <summary>The Unicode version of the pinned data file.</summary>
    public const string DataVersion = "17.0.0";

    /// <summary>The SHA-256 of the pinned <c>MathClass.txt</c> of Unicode 17.0.0 (revision 17 of UTR #25).</summary>
    public const string ExpectedSha256 = "9799fa9018e6adea5f5fa0fba3b48b591df2d392268b67edefa8305c3ae9b5f7";

    /// <summary>The repository path of the generated file.</summary>
    public const string OutputPath = "src/PowerSharp/Equations/MathClass.g.cs";

    /// <summary>Where the pinned file is committed, next to the UCD files of the same version.</summary>
    public const string CommittedInput = "eng/unicode/17.0.0/MathClass.txt";

    /// <summary>The copy that tools/fetch-standards style caching leaves (git-ignored); used when the committed file is absent.</summary>
    public const string CachedInput = "docs/standards/cache/MathClass-17.0.0.txt";

    /// <summary>The class letters of <c>MathClass.txt</c> with the member names of the generated enum, in file order of the header.</summary>
    public static readonly (char Letter, string Name, string Summary)[] Classes =
    [
        ('N', "Normal", "includes all digits and symbols requiring only one form"),
        ('A', "Alphabetic", "letters"),
        ('B', "Binary", "binary operators"),
        ('C', "Closing", "usually paired with an opening delimiter"),
        ('D', "Diacritic", "accents and other marks"),
        ('F', "Fence", "unpaired delimiter, often used as opening or closing"),
        ('G', "GlyphPart", "piece of a large operator"),
        ('L', "Large", "n-ary or large operator, often takes limits"),
        ('O', "Opening", "usually paired with a closing delimiter"),
        ('P', "Punctuation", "punctuation"),
        ('R', "Relation", "relations, including arrows"),
        ('S', "Space", "spaces"),
        ('U', "Unary", "operators that are only unary"),
        ('V', "Vary", "operators that can be unary or binary depending on context"),
        ('X', "Special", "characters not covered by the other classes"),
    ];

    /// <summary>Gets the atom class of section 6.6.2 for each class letter (<c>F</c> is decided by position).</summary>
    private static string AtomOf(char letter)
    {
        return letter switch
        {
            'N' or 'A' or 'U' or 'D' or 'S' or 'G' or 'X' => "Ord",
            'B' or 'V' => "Bin",
            'R' => "Rel",
            'O' => "Open",
            'C' => "Close",
            'P' => "Punct",
            'L' => "Op",
            _ => throw new InvalidDataException($"The class {letter} has no atom class."),
        };
    }

    /// <summary>Reads the file, checks the pin and writes or compares the output.</summary>
    public static int Run(string root, string? input, bool check, TextWriter output, TextWriter error)
    {
        input ??= ResolveInput(root);
        if (input is null || !File.Exists(input))
        {
            error.WriteLine($"MathClass.txt is missing: expected {CommittedInput} or {CachedInput} (a copy of https://www.unicode.org/Public/math/{DataVersion}/MathClass.txt, named by UTR #25).");
            return 2;
        }

        byte[] bytes = File.ReadAllBytes(input);
        string hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (!string.Equals(hash, ExpectedSha256, StringComparison.Ordinal))
        {
            error.WriteLine($"{input}: SHA-256 {hash} does not match the pinned {ExpectedSha256}. To adopt a new version, update DataVersion and ExpectedSha256 in tools/MathTablesGen/MathClassGen.cs together with the data.");
            return 1;
        }

        List<MathClassRun> runs;
        try
        {
            runs = Parse(new UTF8Encoding(false, true).GetString(bytes));
        }
        catch (InvalidDataException ex)
        {
            error.WriteLine($"{input}: {ex.Message}");
            return 1;
        }

        string source = Emit(runs);
        string target = Path.Combine(root, OutputPath);
        int characters = runs.Sum(r => r.Last - r.First + 1);
        if (check)
        {
            string current = File.Exists(target) ? File.ReadAllText(target, Encoding.UTF8) : string.Empty;
            if (!string.Equals(current.ReplaceLineEndings("\n"), source, StringComparison.Ordinal))
            {
                error.WriteLine($"{OutputPath} differs from a regeneration; run the tool without --check.");
                return 1;
            }

            output.WriteLine($"{OutputPath} is up to date ({characters} code points in {runs.Count} runs).");
            return 0;
        }

        File.WriteAllText(target, source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        output.WriteLine($"Wrote {OutputPath}: {characters} code points in {runs.Count} runs.");
        return 0;
    }

    /// <summary>Finds the input: the committed copy, else the cached one.</summary>
    public static string? ResolveInput(string root)
    {
        string committed = Path.Combine(root, CommittedInput);
        if (File.Exists(committed))
        {
            return committed;
        }

        string cached = Path.Combine(root, CachedInput);
        return File.Exists(cached) ? cached : null;
    }

    /// <summary>
    /// Parses <c>MathClass.txt</c>: lines of <c>code point or first..last ; class</c> with optional trailing comments,
    /// comment lines and blank lines. Neighbouring code points of one class are merged into a run. A malformed or
    /// overlapping line, an unknown class and a file of another Unicode version are errors.
    /// </summary>
    public static List<MathClassRun> Parse(string text)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        bool versionSeen = false;
        List<(int First, int Last, char Class, int Line)> entries = [];
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.StartsWith('#'))
            {
                versionSeen |= line.Contains($"Data file version: {DataVersion}", StringComparison.Ordinal);
                continue;
            }

            int hash = line.IndexOf('#', StringComparison.Ordinal);
            string data = (hash >= 0 ? line[..hash] : line).Trim();
            if (data.Length == 0)
            {
                continue;
            }

            string[] fields = data.Split(';');
            if (fields.Length != 2)
            {
                throw new InvalidDataException($"line {i + 1}: expected 2 fields.");
            }

            string range = fields[0].Trim();
            string cls = fields[1].Trim();
            if (cls.Length != 1 || !Classes.Any(c => c.Letter == cls[0]))
            {
                throw new InvalidDataException($"line {i + 1}: unknown class '{cls}'.");
            }

            int separator = range.IndexOf("..", StringComparison.Ordinal);
            int first = ParseCodePoint(range[..(separator < 0 ? range.Length : separator)], i + 1);
            int last = separator < 0 ? first : ParseCodePoint(range[(separator + 2)..], i + 1);
            if (last < first)
            {
                throw new InvalidDataException($"line {i + 1}: the range ends before it starts.");
            }

            entries.Add((first, last, cls[0], i + 1));
        }

        if (!versionSeen)
        {
            throw new InvalidDataException($"the header does not say \"Data file version: {DataVersion}\".");
        }

        entries.Sort((a, b) => a.First.CompareTo(b.First));
        List<MathClassRun> runs = [];
        int previousLast = -1;
        foreach ((int first, int last, char cls, int line) in entries)
        {
            if (first <= previousLast)
            {
                throw new InvalidDataException($"line {line}: U+{first:X4} is classified twice.");
            }

            if (runs.Count > 0 && runs[^1].Last + 1 == first && runs[^1].Class == cls)
            {
                runs[^1] = runs[^1] with { Last = last };
            }
            else
            {
                runs.Add(new MathClassRun(first, last, cls));
            }

            previousLast = last;
        }

        if (runs.Count == 0)
        {
            throw new InvalidDataException("the file has no data lines.");
        }

        return runs;
    }

    private static int ParseCodePoint(string text, int line)
    {
        if (text.Length is < 4 or > 6
            || !int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value)
            || value > 0x10FFFF
            || value is >= 0xD800 and <= 0xDFFF)
        {
            throw new InvalidDataException($"line {line}: '{text}' is not a code point.");
        }

        return value;
    }

    /// <summary>Writes the C# source of <c>UnicodeMathClass</c>, <c>MathAtomClass</c> and <c>MathClass</c>; line endings are LF.</summary>
    public static string Emit(List<MathClassRun> runs)
    {
        int characters = runs.Sum(r => r.Last - r.First + 1);
        StringBuilder s = new();
        s.Append(CultureInfo.InvariantCulture, $$"""
            // <auto-generated/>
            // Copyright (c) PowerSharp contributors. Licensed under the MIT license.
            // Generated by tools/MathTablesGen (MathClassGen.cs) from MathClass.txt, Unicode {{DataVersion}} (data file of
            // Unicode Technical Report #25, revision 17; (c) Unicode, Inc., Unicode License v3, see THIRD-PARTY-NOTICES.md).
            // Do not edit: run `dotnet run tools/MathTablesGen/MathTablesGen.cs` (T19.08.02, FR-MTH-183).
            #nullable enable

            using System;

            namespace PowerSharp.Equations;

            /// <summary>The math class of a character in Unicode's <c>MathClass.txt</c> (UTR #25): how the character is used in mathematical notation.</summary>
            internal enum UnicodeMathClass : byte
            {

            """);
        foreach ((char letter, string name, string summary) in Classes)
        {
            s.Append(CultureInfo.InvariantCulture, $"    /// <summary>{letter}: {summary}.</summary>\n    {name},\n\n");
        }

        s.Length -= 1;
        s.Append("""
            }

            /// <summary>The atom classes that drive inter-atom spacing (chapter 19 section 6.6.2).</summary>
            internal enum MathAtomClass : byte
            {
                /// <summary>An ordinary atom.</summary>
                Ord,

                /// <summary>A large operator or a function name.</summary>
                Op,

                /// <summary>A binary operator.</summary>
                Bin,

                /// <summary>A relation.</summary>
                Rel,

                /// <summary>An opening delimiter.</summary>
                Open,

                /// <summary>A closing delimiter.</summary>
                Close,

                /// <summary>Punctuation.</summary>
                Punct,

                /// <summary>A fraction, a delimited group or a matrix; never the result of a character lookup.</summary>
                Inner,
            }


            """);
        s.Append(CultureInfo.InvariantCulture, $$"""
            /// <summary>
            /// The math class of every character that <c>MathClass.txt</c> of Unicode {{DataVersion}} lists, and the atom classes of
            /// chapter 19 section 6.6.2. A character the file does not list is <see cref="UnicodeMathClass.Normal"/> (an ordinary atom).
            /// </summary>
            /// <remarks>
            /// The file lists {{characters}} code points, stored as {{runs.Count}} runs of consecutive code points with one class.
            /// A lookup is a binary search over the run starts without allocation. The arrays live in the data section of
            /// the assembly (NativeAOT and trimming safe).
            /// </remarks>
            internal static class MathClass
            {
                /// <summary>The number of code points the data file lists.</summary>
                public const int ListedCount = {{characters}};

                /// <summary>The number of runs of consecutive code points with one class.</summary>
                public const int RunCount = {{runs.Count}};


            """);
        AppendInts(s, "RunStarts", runs.Select(r => r.First).ToList());
        AppendInts(s, "RunEnds", runs.Select(r => r.Last).ToList());
        s.Append("    private static ReadOnlySpan<byte> RunClasses =>\n    [\n");
        const int PerLine = 24;
        for (int i = 0; i < runs.Count; i += PerLine)
        {
            s.Append("        ");
            s.AppendJoin(", ", runs.Skip(i).Take(PerLine).Select(r => ClassValue(r.Class).ToString(CultureInfo.InvariantCulture)));
            s.Append(",\n");
        }

        s.Append("    ];\n\n");
        s.Append("""
                /// <summary>Gets the math class of a code point, if the data file lists it.</summary>
                /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
                /// <param name="mathClass">The class when the file lists the code point; otherwise <see cref="UnicodeMathClass.Normal"/>.</param>
                /// <returns><see langword="true"/> when <c>MathClass.txt</c> lists the code point.</returns>
                public static bool TryGet(int codePoint, out UnicodeMathClass mathClass)
                {
                    ReadOnlySpan<int> starts = RunStarts;
                    int low = 0;
                    int high = starts.Length - 1;
                    while (low <= high)
                    {
                        int middle = low + ((high - low) >> 1);
                        if (starts[middle] > codePoint)
                        {
                            high = middle - 1;
                        }
                        else if (RunEnds[middle] < codePoint)
                        {
                            low = middle + 1;
                        }
                        else
                        {
                            mathClass = (UnicodeMathClass)RunClasses[middle];
                            return true;
                        }
                    }

                    mathClass = UnicodeMathClass.Normal;
                    return false;
                }

                /// <summary>Gets the math class of a code point; unlisted code points are <see cref="UnicodeMathClass.Normal"/>.</summary>
                /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
                /// <returns>The math class.</returns>
                public static UnicodeMathClass Get(int codePoint)
                {
                    TryGet(codePoint, out UnicodeMathClass mathClass);
                    return mathClass;
                }

                /// <summary>Maps a math class to its atom class by the rule of chapter 19 section 6.6.2.</summary>
                /// <param name="mathClass">The class from the data file.</param>
                /// <param name="fenceOpens">For <see cref="UnicodeMathClass.Fence"/> only: <see langword="true"/> when the fence stands where an opening delimiter does (the start of a group), <see langword="false"/> for a closing position.</param>
                /// <returns>The atom class; never <see cref="MathAtomClass.Inner"/>.</returns>
                public static MathAtomClass ToAtomClass(UnicodeMathClass mathClass, bool fenceOpens = true)
                {
                    switch (mathClass)
                    {
                        @@ATOM_CASES@@
                        default:
                            throw new ArgumentOutOfRangeException(nameof(mathClass), mathClass, "Not a math class.");
                    }
                }

                /// <summary>Gets the atom class of a character: its math class mapped by <see cref="ToAtomClass"/>.</summary>
                /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
                /// <param name="fenceOpens">See <see cref="ToAtomClass"/>.</param>
                /// <returns>The atom class; never <see cref="MathAtomClass.Inner"/>.</returns>
                public static MathAtomClass GetAtomClass(int codePoint, bool fenceOpens = true)
                {
                    return ToAtomClass(Get(codePoint), fenceOpens);
                }
            }

            """);
        return s.ToString().Replace("            @@ATOM_CASES@@\n", AtomCases(), StringComparison.Ordinal);
    }

    /// <summary>Writes the cases of <c>ToAtomClass</c> from the table of chapter 19 section 6.6.2, so the rule exists once.</summary>
    private static string AtomCases()
    {
        StringBuilder cases = new();
        foreach (IGrouping<string, (char Letter, string Name, string Summary)> group in Classes.Where(c => c.Letter != 'F').GroupBy(c => AtomOf(c.Letter)))
        {
            foreach ((char _, string name, string _) in group)
            {
                cases.Append(CultureInfo.InvariantCulture, $"            case UnicodeMathClass.{name}:\n");
            }

            cases.Append(CultureInfo.InvariantCulture, $"                return MathAtomClass.{group.Key};\n");
        }

        cases.Append("            case UnicodeMathClass.Fence:\n                return fenceOpens ? MathAtomClass.Open : MathAtomClass.Close;\n");
        return cases.ToString();
    }

    private static int ClassValue(char letter)
    {
        return Array.FindIndex(Classes, c => c.Letter == letter);
    }

    private static void AppendInts(StringBuilder s, string identifier, List<int> values)
    {
        s.Append(CultureInfo.InvariantCulture, $"    private static ReadOnlySpan<int> {identifier} =>\n    [\n");
        const int PerLine = 12;
        for (int i = 0; i < values.Count; i += PerLine)
        {
            s.Append("        ");
            s.AppendJoin(", ", values.Skip(i).Take(PerLine).Select(v => "0x" + v.ToString("X", CultureInfo.InvariantCulture)));
            s.Append(",\n");
        }

        s.Append("    ];\n\n");
    }
}
