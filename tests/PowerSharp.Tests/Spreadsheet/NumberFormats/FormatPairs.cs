// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Spreadsheet;

namespace PowerSharp.Tests.Spreadsheet.NumberFormats;

/// <summary>The kind of the value of a conformance pair.</summary>
internal enum FormatPairValueKind
{
    /// <summary>A number (<c>n:</c> or a bare number).</summary>
    Number,

    /// <summary>A text value (<c>t:</c>).</summary>
    Text,

    /// <summary>A boolean (<c>b:TRUE</c> or <c>b:FALSE</c>).</summary>
    Boolean,

    /// <summary>An error literal such as <c>#N/A</c> (<c>e:</c>).</summary>
    Error,
}

/// <summary>The value of a conformance pair.</summary>
/// <param name="Kind">The kind of value.</param>
/// <param name="Number">The number, for <see cref="FormatPairValueKind.Number"/>.</param>
/// <param name="Text">The text or the error literal.</param>
/// <param name="Boolean">The boolean.</param>
internal readonly record struct FormatPairValue(FormatPairValueKind Kind, double Number = 0, string? Text = null, bool Boolean = false);

/// <summary>One line of a pair file: a code, a value and the text Excel shows for it (TR-CHM-013).</summary>
/// <param name="Category">The category of the file the pair comes from (its name without the extension).</param>
/// <param name="File">The file name, for messages.</param>
/// <param name="Line">The 1-based line number, for messages.</param>
/// <param name="Code">The format code.</param>
/// <param name="Value">The value to format.</param>
/// <param name="DateSystem">The date system of the context.</param>
/// <param name="Culture">The culture name of the context: <c>Invariant</c> or a language tag.</param>
/// <param name="Mode">The General mode of the context: <c>Chart</c> or <c>Cell</c>.</param>
/// <param name="Expected">The expected text.</param>
/// <param name="Source">Where the expected text comes from: the source workbook of an Excel export, or the rule it was derived from.</param>
internal sealed record FormatPair(
    string Category,
    string File,
    int Line,
    string Code,
    FormatPairValue Value,
    DateSystem DateSystem,
    string Culture,
    string Mode,
    string Expected,
    string Source)
{
    /// <summary>Gets a name for test output: file, line and code.</summary>
    public string Name => File + ":" + Line.ToString(CultureInfo.InvariantCulture) + " [" + Code + "]";
}

/// <summary>
/// The pair-file format of the number-format conformance suite and its loader (T16.24.01, TR-CHM-013). A pair file is UTF-8
/// text under <c>corpus/charts/numfmt/</c>, named <c>&lt;category&gt;.tsv</c>:
/// <list type="bullet">
/// <item>Lines without a tab are comments or blank (the files write them as <c># text</c>; a character cannot be the marker, because codes start with <c>#</c> and <c>;</c>).</item>
/// <item>The first other line is the header <see cref="Header"/>; every later line is one pair of seven tab-separated fields.</item>
/// <item>A field escapes tab as <c>\t</c>, line feed as <c>\n</c>, carriage return as <c>\r</c> and backslash as <c>\\</c>. Spaces are kept as they are, so an expected text may begin or end with spaces.</item>
/// <item><c>value</c> is <c>n:1234.5</c> (invariant number, <c>R</c> form, a bare number is accepted), <c>t:text</c>, <c>b:TRUE</c> or <c>e:#N/A</c>.</item>
/// <item><c>date_system</c> is <c>1900</c> or <c>1904</c>, <c>culture</c> is <c>Invariant</c> or a language tag, <c>mode</c> is <c>Chart</c> or <c>Cell</c>.</item>
/// </list>
/// </summary>
internal static class FormatPairs
{
    /// <summary>The header line.</summary>
    public const string Header = "code\tvalue\tdate_system\tculture\tmode\texpected\tsource";

    private const int FieldCount = 7;

    /// <summary>Gets the directory of the pair files in the repository the tests run in.</summary>
    public static string Directory => Path.Combine(FindRepositoryRoot(), "corpus", "charts", "numfmt");

    /// <summary>Loads every <c>*.tsv</c> file of <see cref="Directory"/>, in ordinal order of the file names.</summary>
    /// <returns>All pairs.</returns>
    public static IReadOnlyList<FormatPair> LoadAll()
    {
        var pairs = new List<FormatPair>();
        string[] files = System.IO.Directory.GetFiles(Directory, "*.tsv");
        Array.Sort(files, StringComparer.Ordinal);
        foreach (string file in files)
        {
            pairs.AddRange(LoadFile(file));
        }

        return pairs;
    }

    /// <summary>Loads one pair file. The category is the file name without the extension.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>The pairs of the file.</returns>
    /// <exception cref="FormatException">The file breaks the format.</exception>
    public static IReadOnlyList<FormatPair> LoadFile(string path)
    {
        return Parse(File.ReadAllText(path, new UTF8Encoding(false)), Path.GetFileNameWithoutExtension(path), Path.GetFileName(path));
    }

    /// <summary>Parses the text of a pair file.</summary>
    /// <param name="text">The text.</param>
    /// <param name="category">The category of the pairs.</param>
    /// <param name="fileName">The file name for messages.</param>
    /// <returns>The pairs.</returns>
    /// <exception cref="FormatException">The text breaks the format; the message names the file and the line.</exception>
    public static IReadOnlyList<FormatPair> Parse(string text, string category, string fileName)
    {
        var pairs = new List<FormatPair>();
        string[] lines = text.Split('\n');
        bool headerSeen = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            int number = i + 1;
            if (!line.Contains('\t', StringComparison.Ordinal))
            {
                // A pair line always has tabs. The comment marker cannot be a character, because codes start with # and ;.
                continue;
            }

            if (!headerSeen)
            {
                if (line != Header)
                {
                    throw Error(fileName, number, "the header must be '" + Header.Replace("\t", "<TAB>", StringComparison.Ordinal) + "'");
                }

                headerSeen = true;
                continue;
            }

            string[] fields = line.Split('\t');
            if (fields.Length != FieldCount)
            {
                throw Error(fileName, number, "expected " + FieldCount.ToString(CultureInfo.InvariantCulture) + " tab-separated fields but found " + fields.Length.ToString(CultureInfo.InvariantCulture));
            }

            for (int f = 0; f < fields.Length; f++)
            {
                fields[f] = Unescape(fields[f], fileName, number);
            }

            pairs.Add(new FormatPair(
                category,
                fileName,
                number,
                fields[0],
                ParseValue(fields[1], fileName, number),
                ParseDateSystem(fields[2], fileName, number),
                RequireNotEmpty(fields[3], "culture", fileName, number),
                ParseMode(fields[4], fileName, number),
                fields[5],
                RequireNotEmpty(fields[6], "source", fileName, number)));
        }

        if (!headerSeen)
        {
            throw Error(fileName, 1, "the file has no header line");
        }

        return pairs;
    }

    /// <summary>Writes a field for a pair file: the reverse of the unescaping of the loader.</summary>
    /// <param name="field">The field text.</param>
    /// <returns>The escaped text.</returns>
    public static string Escape(string field)
    {
        return field
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal);
    }

    private static string Unescape(string field, string fileName, int line)
    {
        if (!field.Contains('\\', StringComparison.Ordinal))
        {
            return field;
        }

        var builder = new StringBuilder(field.Length);
        for (int i = 0; i < field.Length; i++)
        {
            char c = field[i];
            if (c != '\\')
            {
                builder.Append(c);
                continue;
            }

            i++;
            char next = i < field.Length ? field[i] : '\0';
            switch (next)
            {
                case 't':
                    builder.Append('\t');
                    break;
                case 'n':
                    builder.Append('\n');
                    break;
                case 'r':
                    builder.Append('\r');
                    break;
                case '\\':
                    builder.Append('\\');
                    break;
                default:
                    throw Error(fileName, line, "unknown escape sequence in '" + field + "'");
            }
        }

        return builder.ToString();
    }

    private static FormatPairValue ParseValue(string field, string fileName, int line)
    {
        const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        if (field.StartsWith("t:", StringComparison.Ordinal))
        {
            return new FormatPairValue(FormatPairValueKind.Text, Text: field.Substring(2));
        }

        if (field.StartsWith("e:", StringComparison.Ordinal))
        {
            return new FormatPairValue(FormatPairValueKind.Error, Text: field.Substring(2));
        }

        if (field.StartsWith("b:", StringComparison.Ordinal))
        {
            return field.Substring(2) switch
            {
                "TRUE" => new FormatPairValue(FormatPairValueKind.Boolean, Boolean: true),
                "FALSE" => new FormatPairValue(FormatPairValueKind.Boolean, Boolean: false),
                _ => throw Error(fileName, line, "a boolean value is b:TRUE or b:FALSE, not '" + field + "'"),
            };
        }

        string number = field.StartsWith("n:", StringComparison.Ordinal) ? field.Substring(2) : field;
        if (double.TryParse(number, Styles, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value))
        {
            return new FormatPairValue(FormatPairValueKind.Number, value);
        }

        throw Error(fileName, line, "the value '" + field + "' is not n:<number>, t:<text>, b:TRUE|FALSE or e:<error>");
    }

    private static DateSystem ParseDateSystem(string field, string fileName, int line)
    {
        return field switch
        {
            "1900" => DateSystem.Excel1900,
            "1904" => DateSystem.Excel1904,
            _ => throw Error(fileName, line, "date_system must be 1900 or 1904, not '" + field + "'"),
        };
    }

    private static string ParseMode(string field, string fileName, int line)
    {
        return field is "Chart" or "Cell" ? field : throw Error(fileName, line, "mode must be Chart or Cell, not '" + field + "'");
    }

    private static string RequireNotEmpty(string field, string name, string fileName, int line)
    {
        return field.Length > 0 ? field : throw Error(fileName, line, name + " must not be empty");
    }

    private static FormatException Error(string fileName, int line, string message)
    {
        return new FormatException(fileName + ":" + line.ToString(CultureInfo.InvariantCulture) + ": " + message + ".");
    }

    private static string FindRepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
            {
                return directory;
            }

            directory = Path.GetDirectoryName(directory);
        }

        throw new DirectoryNotFoundException("The repository root (the directory with PowerSharp.slnx) was not found above " + AppContext.BaseDirectory + ".");
    }
}
