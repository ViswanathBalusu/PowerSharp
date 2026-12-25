// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>
/// The source-level security rules of spec 35 (NFR-NFR-171, NFR-NFR-172, NFR-NFR-170), applied to the text of C# files. Every method
/// is a pure function of a path and a text and returns one message per violation; an empty list means the rule holds. The metadata
/// checks of <see cref="MetadataScans"/> cover what a source scan cannot see (calls without settings, references to banned APIs).
/// </summary>
internal static partial class SourceScans
{
    /// <summary>
    /// The files that may use <c>ZipArchive</c>: the limited factory. Spec 06 section 3.2 reads archives through <c>ZipReader</c>, which
    /// is constructed only over a pre-scanned <c>ZipDirectory</c> (central-directory validation, entry count, size and ratio limits,
    /// overlap and traversal defences) and an <c>OperationScope</c>. Partial files of the class are <c>ZipReader.*.cs</c>.
    /// </summary>
    public const string ZipFactoryPattern = "src/PowerSharp.Packaging/Zip/ZipReader.cs and src/PowerSharp.Packaging/Zip/ZipReader.*.cs";

    /// <summary>The comment that accepts <c>DtdProcessing.Ignore</c> for an <c>XmlReaderSettings</c> where the owning chapter allows it (spec 06 FR-PKG-440: ODF and imported HTML).</summary>
    public const string DtdIgnoreMarker = "PS-XML-DTD-IGNORE:";

    /// <summary>The comment that accepts <c>DtdProcessing.Parse</c> for an <c>XmlReaderSettings</c> where the owning chapter requires internal entities (spec 14 FR-IMG-500: SVG; the settings also need <c>XmlResolver = null</c> and an entity limit).</summary>
    public const string DtdParseMarker = "PS-XML-DTD-PARSE:";

    // The statement window after "new XmlReaderSettings": its initializer or the assignments that follow, up to the next settings object.
    private const int XmlSettingsWindowLines = 30;

    /// <summary>
    /// The one file outside the factory that may open a ZIP archive (T40.29.02): the template reader of the source generator. It runs in the compiler as netstandard2.0, cannot refer to
    /// PowerSharp.Packaging, and reads only a file that the developer names in the project. It has the bounds of NFR-NFR-172 itself, which TemplateReaderTests checks.
    /// </summary>
    public const string GeneratorTemplateReader = "src/PowerSharp.Generators/Reading/TemplateReader.cs";

    /// <summary>Gets whether a repository-relative path (forward slashes) is the limited ZIP factory.</summary>
    /// <param name="relativePath">The path below the repository root.</param>
    /// <returns><see langword="true"/> for <c>ZipReader.cs</c> and its partial files.</returns>
    public static bool IsZipFactory(string relativePath)
    {
        return ZipFactoryFile().IsMatch(relativePath);
    }

    /// <summary>
    /// Checks that every <c>XmlReaderSettings</c> constructed in the text prohibits DTDs and has no resolver (NFR-NFR-171). Two exceptions
    /// exist where the owning chapter says so, each marked by a comment in the two lines before the settings: <c>DtdProcessing.Ignore</c>
    /// (<see cref="DtdIgnoreMarker"/>) and <c>DtdProcessing.Parse</c> (<see cref="DtdParseMarker"/>); the resolver rule has no exception.
    /// </summary>
    /// <param name="path">The path shown in messages.</param>
    /// <param name="text">The file text.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckXmlReaderSettings(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        List<string> violations = [];
        MatchCollection constructions = XmlReaderSettingsConstruction().Matches(code);
        List<(int Start, int End)> parseAllowed = [];

        for (int i = 0; i < constructions.Count; i++)
        {
            Match construction = constructions[i];
            int end = i + 1 < constructions.Count ? constructions[i + 1].Index : code.Length;
            end = Math.Min(end, EndOfWindow(code, construction.Index, XmlSettingsWindowLines));
            string window = code[construction.Index..end];
            int line = CodeMasker.LineOf(text, construction.Index);

            string commentedWindow = text[StartOfLinesBefore(text, construction.Index, 2)..Math.Min(text.Length, end)];
            bool ignoresDtd = DtdProcessingIgnore().IsMatch(window);
            bool ignoreMarkerPresent = commentedWindow.Contains(DtdIgnoreMarker, StringComparison.Ordinal);
            bool parsesDtd = DtdProcessingParse().IsMatch(window);
            bool parseMarkerPresent = commentedWindow.Contains(DtdParseMarker, StringComparison.Ordinal);
            bool parseAccepted = parsesDtd && parseMarkerPresent;
            if (parseAccepted)
            {
                parseAllowed.Add((construction.Index, end));
            }

            if (!DtdProcessingProhibit().IsMatch(window) && !(ignoresDtd && ignoreMarkerPresent) && !parseAccepted)
            {
                string hint = ignoresDtd
                    ? $" DtdProcessing.Ignore is accepted only with a '// {DtdIgnoreMarker} <reason>' comment where the owning chapter allows it."
                    : string.Empty;
                violations.Add($"{path}:{line}: new XmlReaderSettings without DtdProcessing = DtdProcessing.Prohibit in the statement or the 30 lines after it (NFR-NFR-171).{hint}");
            }

            if (!XmlResolverNull().IsMatch(window))
            {
                violations.Add($"{path}:{line}: new XmlReaderSettings without XmlResolver = null in the statement or the 30 lines after it; external entities and schemas must never be resolved (NFR-NFR-171).");
            }
        }

        foreach (Match dtdParse in DtdProcessingParse().Matches(code))
        {
            if (parseAllowed.Any(range => dtdParse.Index >= range.Start && dtdParse.Index < range.End))
            {
                continue;
            }

            violations.Add($"{path}:{CodeMasker.LineOf(text, dtdParse.Index)}: DtdProcessing.Parse enables DTD processing; XML must prohibit DTDs (NFR-NFR-171). Use DtdProcessing.Prohibit, or mark settings that the owning chapter allows to parse with '// {DtdParseMarker} <reason>'.");
        }

        return violations;
    }
    /// <summary>
    /// Checks that <c>ZipArchive</c>, <c>ZipFile</c> and their extension methods are used only in the limited ZIP factory (NFR-NFR-172). A file that
    /// is the factory (<see cref="IsZipFactory"/>) is exempt, and so is <see cref="GeneratorTemplateReader"/>.
    /// </summary>
    /// <param name="path">The repository-relative path with forward slashes, used for the exemption and in messages.</param>
    /// <param name="text">The file text.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckZipUse(string path, string text)
    {
        if (IsZipFactory(path) || string.Equals(path, GeneratorTemplateReader, StringComparison.Ordinal))
        {
            return [];
        }

        string code = CodeMasker.Mask(text);
        List<string> violations = [];
        foreach (Match use in ZipApi().Matches(code))
        {
            violations.Add($"{path}:{CodeMasker.LineOf(text, use.Index)}: '{use.Value.Trim()}' reads or writes a ZIP archive outside the limited factory ({ZipFactoryPattern}); read packages through ZipReader over a pre-scanned ZipDirectory so that entry count, sizes, ratio and names are limited (NFR-NFR-172).");
        }

        return violations;
    }

    /// <summary>Finds the types that a text declares as fuzz targets: classes and structs whose base list names <c>IFuzzTarget</c> (FR-TST-211).</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The type names, in order of appearance.</returns>
    public static IReadOnlyList<string> FindFuzzTargetTypes(string text)
    {
        string code = CodeMasker.Mask(text);
        return [.. FuzzTargetDeclaration().Matches(code).Select(static match => match.Groups["name"].Value)];
    }

    /// <summary>Gets whether a text uses an identifier, outside comments and string literals.</summary>
    /// <param name="text">The file text.</param>
    /// <param name="identifier">The identifier, matched as a whole word.</param>
    /// <returns><see langword="true"/> when the identifier occurs in code.</returns>
    public static bool UsesIdentifier(string text, string identifier)
    {
        string code = CodeMasker.Mask(text);
        return Regex.IsMatch(code, @"(?<![\w])" + Regex.Escape(identifier) + @"(?![\w])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    }

    /// <summary>Enumerates the C# files of a folder below the repository root, without build output, in path order.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="relativeFolder">The folder, with forward slashes.</param>
    /// <returns>The repository-relative paths with forward slashes.</returns>
    public static IReadOnlyList<string> EnumerateCSharpFiles(string root, string relativeFolder)
    {
        string folder = Path.Combine(root, relativeFolder);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return
        [
            .. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
                .Where(static relative => !IsBuildOutput(relative))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>Gets whether a repository-relative path lies in a <c>bin</c> or <c>obj</c> folder.</summary>
    /// <param name="relativePath">The path with forward slashes.</param>
    /// <returns><see langword="true"/> for build output.</returns>
    public static bool IsBuildOutput(string relativePath)
    {
        return relativePath.Split('/').Any(static segment => segment is "bin" or "obj");
    }

    // The start of the line that is the given number of lines above the line of the offset (a marker comment sits above the statement).
    private static int StartOfLinesBefore(string text, int offset, int lines)
    {
        int lineStart = StartOfLine(text, offset);
        for (int i = 0; i < lines && lineStart > 0; i++)
        {
            lineStart = StartOfLine(text, lineStart - 1);
        }

        return lineStart;
    }

    private static int StartOfLine(string text, int position)
    {
        return position <= 0 ? 0 : text.LastIndexOf('\n', position - 1) + 1;
    }

    private static int EndOfWindow(string code, int start, int lines)
    {
        int position = start;
        for (int i = 0; i < lines && position < code.Length; i++)
        {
            int newline = code.IndexOf('\n', position);
            if (newline < 0)
            {
                return code.Length;
            }

            position = newline + 1;
        }

        return position;
    }

    // "new XmlReaderSettings" and the target-typed "XmlReaderSettings name = new(" and "XmlReaderSettings name { get; } = new(".
    [GeneratedRegex(@"\bnew\s+(?:System\.Xml\.)?XmlReaderSettings\b|\bXmlReaderSettings\??\s+\w+\s*(?:\{[^}]*\}\s*)?=\s*new\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex XmlReaderSettingsConstruction();

    [GeneratedRegex(@"\bDtdProcessing\s*=\s*(?:System\.Xml\.)?DtdProcessing\s*\.\s*Prohibit\b", RegexOptions.CultureInvariant)]
    private static partial Regex DtdProcessingProhibit();

    [GeneratedRegex(@"\bDtdProcessing\s*=\s*(?:System\.Xml\.)?DtdProcessing\s*\.\s*Ignore\b", RegexOptions.CultureInvariant)]
    private static partial Regex DtdProcessingIgnore();

    [GeneratedRegex(@"\bDtdProcessing\s*\.\s*Parse\b", RegexOptions.CultureInvariant)]
    private static partial Regex DtdProcessingParse();

    [GeneratedRegex(@"\bXmlResolver\s*=\s*null\b", RegexOptions.CultureInvariant)]
    private static partial Regex XmlResolverNull();

    // Any use of the ZIP API types: construction, parameters, locals, extension methods and the file-based helpers.
    [GeneratedRegex(@"\b(?:ZipArchive|ZipArchiveEntry|ZipArchiveMode|ZipFileExtensions)\b|\bZipFile\s*\.", RegexOptions.CultureInvariant)]
    private static partial Regex ZipApi();

    [GeneratedRegex(@"^src/PowerSharp\.Packaging/Zip/ZipReader(?:\.[^/]+)?\.cs$", RegexOptions.CultureInvariant)]
    private static partial Regex ZipFactoryFile();

    [GeneratedRegex(@"\b(?:class|struct|record)\s+(?<name>\w+)\s*(?:<[^>{]*>)?\s*(?:\([^)]*\)\s*)?:\s*[^{;=]*\bIFuzzTarget\b", RegexOptions.CultureInvariant)]
    private static partial Regex FuzzTargetDeclaration();
}
