// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.CodeRegistry;

/// <summary>One thing that <c>CodeRegistry validate</c> found wrong: the rule that failed and a message that names the code, file and line.</summary>
/// <param name="Rule">The name of the rule (one of <see cref="RegistryValidator"/>'s rule constants).</param>
/// <param name="Message">What is wrong and where.</param>
internal sealed record ValidationFinding(string Rule, string Message);

/// <summary>The outcome of <see cref="RegistryValidator.Validate"/>.</summary>
internal sealed class ValidationResult
{
    /// <summary>Gets the findings in a deterministic order. The registry is valid when there are none.</summary>
    public List<ValidationFinding> Findings { get; } = [];

    /// <summary>Gets what is not wrong enough to fail the run, such as a PS code without remediation; a run with only warnings passes.</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>Gets what was checked and what could not be checked, for the report of a run that passes too.</summary>
    public List<string> Notes { get; } = [];
}

/// <summary>
/// The validation of <c>CodeRegistry validate</c> (spec 05 FR-DIA-080 to FR-DIA-082, FR-DIA-086, FR-DIA-087, TR-DIA-004). It reads the
/// registry leniently, so that one run lists every problem, and checks that
/// <list type="bullet">
/// <item><description>every code is well formed, is registered once, and has a name that is unique within its kind (<see cref="MalformedCode"/>, <see cref="DuplicateCode"/>, <see cref="DuplicateName"/>);</description></item>
/// <item><description>every code lies in a block of its chapter and the block table follows FR-DIA-081 (<see cref="Block"/>);</description></item>
/// <item><description>the entries are complete for their kind: templates, severity, category, status (<see cref="Entry"/>);</description></item>
/// <item><description>no code of the previous registry (<c>--previous</c>, the file as it is on the main branch) is missing or came back to life (<see cref="RemovedCode"/>);</description></item>
/// <item><description>the generated files are what <c>generate</c> would write (<see cref="Stale"/>);</description></item>
/// <item><description>the code tables of <c>docs/spec/*.md</c> agree with the registry in code, owning chapter, name and severity (<see cref="SpecTable"/>);</description></item>
/// <item><description>every code that any chapter of <c>docs/spec</c> mentions is registered once and for the chapter whose block holds it (FR-DIA-090; <see cref="SpecScan"/>);</description></item>
/// <item><description>the sources under <c>src</c> raise only registered codes, and pass exactly the placeholders of the template (<see cref="UnregisteredRaise"/>, <see cref="RaiseArguments"/>);</description></item>
/// <item><description>every active PSA and PSL code has remediation text of at least <see cref="MinimumRemediationLength"/> characters, and an active PS code without remediation is a warning (FR-DIA-088, T05.09.04; <see cref="Remediation"/>).</description></item>
/// </list>
/// The remediation rule has a ratchet for the seed registry, whose text is written by milestone M2: the codes that are listed in
/// <c>eng/diagnostics/remediation-debt.json</c> are counted and not reported, a code that is not listed and falls short is a finding, and an entry
/// that is no longer needed is a warning, so that the list only shrinks. A repository without that file has no exemptions.
/// The raise-site rules read the sources with a small C# tokenizer, not a compiler, and know two kinds of raise site. A string
/// literal that is exactly a code (<c>"PS0411"</c>) is a use of that code. A <c>DiagnosticDescriptors.Name</c> expression that is an
/// argument of a call is a raise site; the call's arguments are checked when they name their values, as the pairs
/// <c>("name", value)</c>, <c>new("name", value)</c>, <c>new KeyValuePair&lt;string, string&gt;("name", value)</c> or
/// <c>Arg("name", value)</c> (also inside a collection expression), with the placeholder names of the template. A call of the reporter
/// itself (<c>reporter.Report(DiagnosticDescriptors.Name, location, arguments, key)</c>) that leaves the arguments out, or gives
/// <c>default</c> or an empty collection, passes none, which is a finding when the template has placeholders. Every other raise site whose
/// arguments show no such pair, or a descriptor that is used outside a call, is listed in the notes with its place and not checked: its
/// arguments are made elsewhere, and the checks narrow what they accept rather than guess. A question to <c>IsEnabled</c> raises nothing.
/// Local files only; the tool never starts git or any other process.
/// </summary>
internal static class RegistryValidator
{
    public const string MalformedCode = "malformed-code";
    public const string DuplicateCode = "duplicate-code";
    public const string DuplicateName = "duplicate-name";
    public const string Block = "block";
    public const string Entry = "entry";
    public const string RemovedCode = "removed-code";
    public const string Stale = "stale-file";
    public const string SpecTable = "spec-table";
    public const string UnregisteredRaise = "unregistered-raise";
    public const string RaiseArguments = "raise-arguments";
    public const string RegistryRule = "registry";
    public const string Remediation = "remediation";

    /// <summary>The least number of characters (after trimming) of the remediation text of an active PSA or PSL code (FR-DIA-088).</summary>
    public const int MinimumRemediationLength = 40;

    /// <summary>The file with the codes whose remediation text is still to be written, relative to the repository root.</summary>
    public const string RemediationDebtPath = "eng/diagnostics/remediation-debt.json";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly Regex s_code = new(@"^PS[AL]?[0-9]{4}$", RegexOptions.CultureInvariant);
    private static readonly Regex s_pascalName = new(@"^[A-Z][A-Za-z0-9]*$", RegexOptions.CultureInvariant);
    private static readonly Regex s_placeholderName = new(@"^[a-z][A-Za-z0-9]*$", RegexOptions.CultureInvariant);
    private static readonly Regex s_chapterFile = new(@"^(?<n>[0-9]{2})-.+\.md$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);
    private static readonly string[] s_pairFactories = ["Arg", "Argument", "Pair", "Create", "KeyValuePair", "DiagnosticArgument"];

    /// <summary>Validates the registry and everything that must agree with it.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="previousRegistryPath">The registry as it is on the main branch, or <see langword="null"/> to skip the removed-code rule.</param>
    /// <returns>The findings and notes.</returns>
    public static ValidationResult Validate(string root, string? previousRegistryPath)
    {
        ArgumentNullException.ThrowIfNull(root);
        var result = new ValidationResult();
        string registryPath = Path.Combine(root, "eng", "diagnostics", "registry.json");
        if (!File.Exists(registryPath))
        {
            result.Findings.Add(new ValidationFinding(RegistryRule, "eng/diagnostics/registry.json does not exist."));
            return result;
        }

        string text = File.ReadAllText(registryPath, s_utf8);
        var registry = RawRegistry.Read(text, "the registry", result.Findings);
        if (registry is null)
        {
            return result;
        }

        int before = result.Findings.Count;
        CheckRegistry(registry, result.Findings);
        bool registryIsValid = result.Findings.Count == before;
        result.Notes.Add(Format($"{registry.Codes.Count} codes in {registry.Blocks.Count} blocks checked."));

        if (previousRegistryPath is null)
        {
            result.Notes.Add("The removed-code rule was skipped: no --previous registry was given.");
        }
        else
        {
            CheckPrevious(registry, previousRegistryPath, result);
        }

        CheckGeneratedFiles(root, text, registryIsValid, result);
        CheckSpecTables(root, registry, result);
        CheckSpecMentions(root, registry, result);
        CheckRaiseSites(root, registry, result);
        CheckRemediation(root, registry, result);
        return result;
    }

    private static void CheckRegistry(RawRegistry registry, List<ValidationFinding> findings)
    {
        foreach (RawBlock block in registry.Blocks.Values.OrderBy(b => b.Key, StringComparer.Ordinal))
        {
            if (block.Key.Length != 2 || !char.IsAsciiDigit(block.Key[0]) || !char.IsAsciiDigit(block.Key[1]))
            {
                findings.Add(new ValidationFinding(Block, Format($"Block {block.Key} is not a two-digit block number.")));
            }
            else if (int.Parse(block.Key, CultureInfo.InvariantCulture) <= 41 && block.Chapter != int.Parse(block.Key, CultureInfo.InvariantCulture))
            {
                findings.Add(new ValidationFinding(Block, Format($"Block {block.Key} belongs to chapter {int.Parse(block.Key, CultureInfo.InvariantCulture)} (FR-DIA-081) but the block table assigns it to {Describe(block.Chapter)}.")));
            }
        }

        foreach (IGrouping<string, RawCode> group in registry.Codes.GroupBy(c => c.Code, StringComparer.Ordinal).Where(g => g.Count() > 1).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            findings.Add(new ValidationFinding(DuplicateCode, Format($"The code {group.Key} is registered {group.Count()} times.")));
        }

        foreach (IGrouping<string, RawCode> kind in registry.Codes.Where(c => c.Name is not null).GroupBy(c => KindOf(c), StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            foreach (IGrouping<string, RawCode> name in kind.GroupBy(c => c.Name!, StringComparer.Ordinal).Where(g => g.Count() > 1).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                findings.Add(new ValidationFinding(DuplicateName, Format($"The name {name.Key} is used by {string.Join(", ", name.Select(c => c.Code).Order(StringComparer.Ordinal))}; names are unique within the kind {kind.Key}.")));
            }
        }

        foreach (RawCode code in registry.Codes.OrderBy(c => c.Code, StringComparer.Ordinal))
        {
            CheckEntry(code, registry, findings);
        }
    }

    private static void CheckEntry(RawCode code, RawRegistry registry, List<ValidationFinding> findings)
    {
        bool wellFormed = s_code.IsMatch(code.Code) && !code.Code.EndsWith("00", StringComparison.Ordinal);
        if (!wellFormed)
        {
            findings.Add(new ValidationFinding(MalformedCode, "The code " + code.Code + " is malformed: PS, PSA or PSL followed by four digits NNxx with xx from 01 to 99."));
        }

        string expectedKind = wellFormed ? KindOf(code) : string.Empty;
        if (wellFormed && !string.Equals(code.Kind, expectedKind, StringComparison.Ordinal))
        {
            findings.Add(new ValidationFinding(Entry, code.Code + " has the kind " + (code.Kind ?? "(none)") + " but its prefix means " + expectedKind + "."));
        }

        if (code.Name is null || !s_pascalName.IsMatch(code.Name))
        {
            findings.Add(new ValidationFinding(Entry, code.Code + " has the name " + (code.Name ?? "(none)") + ", which is not a PascalCase identifier."));
        }

        if (code.Message is null)
        {
            findings.Add(new ValidationFinding(Entry, code.Code + " has no message template."));
        }
        else if (!TemplateSyntax.TryGetPlaceholders(code.Message, out _, out string? templateError))
        {
            findings.Add(new ValidationFinding(Entry, code.Code + " has a malformed message template: " + templateError + "."));
        }

        if (code.Status is not ("active" or "retired"))
        {
            findings.Add(new ValidationFinding(Entry, code.Code + " has the status " + (code.Status ?? "(none)") + "; it must be active or retired."));
        }
        else if (string.Equals(code.Status, "retired", StringComparison.Ordinal) != (code.RetiredIn is not null))
        {
            findings.Add(new ValidationFinding(Entry, code.Code + (code.RetiredIn is null ? " is retired but has no retiredIn version (FR-DIA-082)." : " is active but has a retiredIn version.")));
        }

        if (wellFormed)
        {
            bool needsSeverity = expectedKind is RegistryFile.KindDiagnostic or RegistryFile.KindLintRule;
            bool needsCategory = expectedKind == RegistryFile.KindDiagnostic;
            if (needsSeverity != (code.Severity is not null) || code.Severity is not (null or "info" or "warning" or "error"))
            {
                findings.Add(new ValidationFinding(Entry, code.Code + (needsSeverity ? " needs a severity of info, warning or error." : " is not a diagnostic or lint rule and must not have a severity.")));
            }

            if (needsCategory != (code.Category is not null))
            {
                findings.Add(new ValidationFinding(Entry, code.Code + (needsCategory ? " is a diagnostic and needs a category." : " is not a diagnostic and must not have a category.")));
            }

            string key = code.Code.Substring(code.Code.Length - 4, 2);
            if (!registry.Blocks.TryGetValue(key, out RawBlock? block))
            {
                findings.Add(new ValidationFinding(Block, code.Code + " lies in block " + key + ", which the block table does not list."));
            }
            else if (block.Chapter is null)
            {
                findings.Add(new ValidationFinding(Block, code.Code + " lies in block " + key + ", an overflow block that no chapter owns yet."));
            }
            else if (code.Chapter != block.Chapter)
            {
                findings.Add(new ValidationFinding(Block, Format($"{code.Code} is registered for {Describe(code.Chapter)} but lies in block {key}, which chapter {block.Chapter} owns.")));
            }
        }
    }

    private static void CheckPrevious(RawRegistry registry, string previousPath, ValidationResult result)
    {
        if (!File.Exists(previousPath))
        {
            result.Findings.Add(new ValidationFinding(RegistryRule, "The previous registry " + previousPath + " does not exist."));
            return;
        }

        var previousFindings = new List<ValidationFinding>();
        var previous = RawRegistry.Read(File.ReadAllText(previousPath, s_utf8), "the previous registry", previousFindings);
        result.Findings.AddRange(previousFindings);
        if (previous is null)
        {
            return;
        }

        var current = new Dictionary<string, RawCode>(StringComparer.Ordinal);
        foreach (RawCode code in registry.Codes)
        {
            current.TryAdd(code.Code, code);
        }

        foreach (RawCode old in previous.Codes.OrderBy(c => c.Code, StringComparer.Ordinal))
        {
            if (!current.TryGetValue(old.Code, out RawCode? now))
            {
                result.Findings.Add(new ValidationFinding(RemovedCode, old.Code + " " + (old.Name ?? string.Empty) + " was in the previous registry and is gone; a code is never removed or reused, retire it instead (FR-DIA-082)."));
            }
            else if (string.Equals(old.Status, "retired", StringComparison.Ordinal) && !string.Equals(now.Status, "retired", StringComparison.Ordinal))
            {
                result.Findings.Add(new ValidationFinding(RemovedCode, old.Code + " was retired in the previous registry and is active again; a retired code is never reused (FR-DIA-082)."));
            }
        }

        result.Notes.Add(Format($"{previous.Codes.Count} codes of the previous registry compared."));
    }

    private static void CheckGeneratedFiles(string root, string registryText, bool registryIsValid, ValidationResult result)
    {
        if (!registryIsValid)
        {
            result.Notes.Add("The generated files were not checked: the registry has findings.");
            return;
        }

        try
        {
            var registry = RegistryFile.Parse(registryText);
            GeneratorSettings settings = RepositoryProbe.ReadSettings(root);
            IReadOnlyList<GeneratedFile> files = RegistryGenerator.Generate(registry, settings);
            var expected = new HashSet<string>(files.Select(f => f.Path), StringComparer.Ordinal);
            foreach (GeneratedFile file in files)
            {
                string path = Path.Combine(root, file.Path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(s_utf8.GetBytes(file.Content)))
                {
                    result.Findings.Add(new ValidationFinding(Stale, file.Path + " is stale; run 'dotnet run tools/CodeRegistry/CodeRegistry.cs -- generate'."));
                }
            }

            foreach (string leftover in RepositoryProbe.FindDescriptorFiles(root).Where(p => !expected.Contains(p)))
            {
                result.Findings.Add(new ValidationFinding(Stale, leftover + " is stale: no assembly is assigned to it any more; run 'dotnet run tools/CodeRegistry/CodeRegistry.cs -- generate'."));
            }

            result.Notes.Add(Format($"{files.Count} generated files compared."));
        }
        catch (RegistryException ex)
        {
            result.Findings.Add(new ValidationFinding(RegistryRule, ex.Message));
        }
    }

    private static void CheckSpecTables(string root, RawRegistry registry, ValidationResult result)
    {
        string spec = Path.Combine(root, "docs", "spec");
        if (!Directory.Exists(spec))
        {
            result.Notes.Add("The spec tables were not checked: docs/spec does not exist.");
            return;
        }

        var byCode = new Dictionary<string, RawCode>(StringComparer.Ordinal);
        foreach (RawCode code in registry.Codes)
        {
            byCode.TryAdd(code.Code, code);
        }

        var tabled = new Dictionary<int, HashSet<string>>();
        int rows = 0;
        foreach (string file in Directory.GetFiles(spec, "*.md").Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            Match match = s_chapterFile.Match(name);
            if (!match.Success)
            {
                continue;
            }

            int chapter = int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
            var inFile = new HashSet<string>(StringComparer.Ordinal);
            tabled[chapter] = inFile;
            foreach (SpecRow row in ReadCodeRows(File.ReadAllLines(file, s_utf8)))
            {
                rows++;
                string where = "docs/spec/" + name + ":" + row.Line.ToString(CultureInfo.InvariantCulture);
                inFile.Add(row.Code);
                if (!byCode.TryGetValue(row.Code, out RawCode? entry))
                {
                    result.Findings.Add(new ValidationFinding(SpecTable, where + " lists " + row.Code + ", which is not in the registry."));
                    continue;
                }

                if (entry.Chapter != chapter)
                {
                    result.Findings.Add(new ValidationFinding(SpecTable, Format($"{where} lists {row.Code} in chapter {chapter}, but the registry owns it for {Describe(entry.Chapter)}.")));
                }

                if (row.Name is not null && s_pascalName.IsMatch(row.Name) && !string.Equals(row.Name, entry.Name, StringComparison.Ordinal))
                {
                    result.Findings.Add(new ValidationFinding(SpecTable, where + " names " + row.Code + " " + row.Name + ", the registry says " + (entry.Name ?? "(none)") + "."));
                }

                if (row.Severity is "info" or "warning" or "error" && entry.Severity is not null && !string.Equals(row.Severity, entry.Severity, StringComparison.Ordinal))
                {
                    result.Findings.Add(new ValidationFinding(SpecTable, where + " gives " + row.Code + " the severity " + row.Severity + ", the registry says " + entry.Severity + "."));
                }
            }
        }

        int inProse = registry.Codes.Count(c => c.Chapter is int chapter && tabled.TryGetValue(chapter, out HashSet<string>? inFile) && !inFile.Contains(c.Code));
        result.Notes.Add(Format($"{rows} spec code table rows compared; {inProse} registered codes are defined outside a code table (prose or lists) and were not compared."));
    }

    private static void CheckSpecMentions(string root, RawRegistry registry, ValidationResult result)
    {
        string spec = Path.Combine(root, "docs", "spec");
        if (!Directory.Exists(spec))
        {
            result.Notes.Add("The spec was not scanned for codes: docs/spec does not exist.");
            return;
        }

        SpecScanEntry[] entries = [.. registry.Codes.Select(c => new SpecScanEntry(c.Code, c.Chapter, !string.Equals(c.Status, "retired", StringComparison.Ordinal)))];
        var owners = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (RawBlock block in registry.Blocks.Values)
        {
            owners[block.Key] = block.Chapter;
        }

        SpecScanResult scan = SpecScan.Scan(spec, entries, owners);
        result.Findings.AddRange(scan.Findings);
        result.Notes.AddRange(scan.Notes);
    }

    /// <summary>Reads the table rows whose first cell is a code. A table with a header whose first cell is "Code" also yields its Name and Severity cells.</summary>
    private static IEnumerable<SpecRow> ReadCodeRows(string[] lines)
    {
        bool inFence = false;
        int nameColumn = -1;
        int severityColumn = -1;
        bool previousWasTableRow = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                previousWasTableRow = false;
                continue;
            }

            if (inFence || !line.StartsWith('|'))
            {
                previousWasTableRow = false;
                continue;
            }

            List<string> cells = SplitRow(line);
            if (!previousWasTableRow)
            {
                nameColumn = cells.FindIndex(c => string.Equals(c, "Name", StringComparison.Ordinal));
                severityColumn = cells.FindIndex(c => string.Equals(c, "Severity", StringComparison.Ordinal));
                if (cells.Count == 0 || !string.Equals(cells[0], "Code", StringComparison.Ordinal))
                {
                    nameColumn = -1;
                    severityColumn = -1;
                }
            }

            previousWasTableRow = true;
            if (cells.Count == 0)
            {
                continue;
            }

            string code = cells[0].Trim('`', '*', ' ');
            if (!s_code.IsMatch(code))
            {
                continue;
            }

            string? name = nameColumn > 0 && nameColumn < cells.Count ? cells[nameColumn].Trim('`', '*', ' ') : null;
            string? severity = severityColumn > 0 && severityColumn < cells.Count ? cells[severityColumn].Trim('`', '*', ' ').ToLowerInvariant() : null;
            yield return new SpecRow(i + 1, code, name, severity);
        }
    }

    private static List<string> SplitRow(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        for (int i = line.StartsWith('|') ? 1 : 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '\\' && i + 1 < line.Length && line[i + 1] == '|')
            {
                cell.Append('|');
                i++;
            }
            else if (c == '|')
            {
                cells.Add(cell.ToString().Trim());
                cell.Clear();
            }
            else
            {
                cell.Append(c);
            }
        }

        if (cell.ToString().Trim().Length > 0)
        {
            cells.Add(cell.ToString().Trim());
        }

        return cells;
    }

    private static void CheckRemediation(string root, RawRegistry registry, ValidationResult result)
    {
        HashSet<string> debt = ReadRemediationDebt(root, result);
        int owed = 0;
        int withoutText = 0;
        foreach (RawCode code in registry.Codes.OrderBy(c => c.Code, StringComparer.Ordinal))
        {
            if (!string.Equals(code.Status, "active", StringComparison.Ordinal))
            {
                continue;
            }

            int length = (code.Remediation ?? string.Empty).Trim().Length;
            if (KindOf(code) == RegistryFile.KindDiagnostic)
            {
                if (length == 0)
                {
                    withoutText++;
                    result.Warnings.Add(code.Code + " " + (code.Name ?? string.Empty) + " has no remediation text; a PS code should say how to avoid or fix what it reports (FR-DIA-088).");
                }

                continue;
            }

            if (length >= MinimumRemediationLength)
            {
                continue;
            }

            if (debt.Contains(code.Code))
            {
                owed++;
                continue;
            }

            string has = length == 0 ? "no remediation text" : "only " + length.ToString(CultureInfo.InvariantCulture) + " characters of remediation text";
            result.Findings.Add(new ValidationFinding(Remediation, code.Code + " " + (code.Name ?? string.Empty) + " has " + has + "; every active PSA and PSL code needs at least " + MinimumRemediationLength.ToString(CultureInfo.InvariantCulture) + " characters that state what was expected and how to fix it (FR-DIA-088)."));
        }

        var byCode = new Dictionary<string, RawCode>(StringComparer.Ordinal);
        foreach (RawCode code in registry.Codes)
        {
            byCode.TryAdd(code.Code, code);
        }

        foreach (string listed in debt.Order(StringComparer.Ordinal))
        {
            if (!byCode.TryGetValue(listed, out RawCode? entry) || KindOf(entry) == RegistryFile.KindDiagnostic || !string.Equals(entry.Status, "active", StringComparison.Ordinal))
            {
                result.Warnings.Add(listed + " is listed in " + RemediationDebtPath + " but is not an active PSA or PSL code of the registry; remove the entry.");
            }
            else if ((entry.Remediation ?? string.Empty).Trim().Length >= MinimumRemediationLength)
            {
                result.Warnings.Add(listed + " now has remediation text and is still listed in " + RemediationDebtPath + "; remove the entry so that the list only shrinks.");
            }
        }

        result.Notes.Add(Format($"Remediation: {owed} active PSA and PSL codes are still on the debt list {RemediationDebtPath} (due by milestone M2), {withoutText} active PS codes have no remediation text."));
    }

    private static HashSet<string> ReadRemediationDebt(string root, ValidationResult result)
    {
        var debt = new HashSet<string>(StringComparer.Ordinal);
        string path = Path.Combine(root, RemediationDebtPath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
        {
            return debt;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path, s_utf8), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("codes", out JsonElement codes) || codes.ValueKind != JsonValueKind.Array)
            {
                result.Findings.Add(new ValidationFinding(RegistryRule, RemediationDebtPath + " must be an object with a codes array of code strings."));
                return debt;
            }

            foreach (JsonElement item in codes.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && s_code.IsMatch(item.GetString()!))
                {
                    debt.Add(item.GetString()!);
                }
                else
                {
                    result.Findings.Add(new ValidationFinding(RegistryRule, RemediationDebtPath + " holds an entry that is not a code: " + item.GetRawText() + "."));
                }
            }
        }
        catch (JsonException ex)
        {
            result.Findings.Add(new ValidationFinding(RegistryRule, RemediationDebtPath + " is not valid JSON: " + ex.Message));
        }

        return debt;
    }

    private static void CheckRaiseSites(string root, RawRegistry registry, ValidationResult result)
    {
        string src = Path.Combine(root, "src");
        if (!Directory.Exists(src))
        {
            result.Notes.Add("The raise sites were not checked: src does not exist.");
            return;
        }

        var codes = new Dictionary<string, RawCode>(StringComparer.Ordinal);
        var diagnosticNames = new Dictionary<string, RawCode>(StringComparer.Ordinal);
        foreach (RawCode code in registry.Codes)
        {
            codes.TryAdd(code.Code, code);
            if (code.Name is not null && string.Equals(code.Kind, RegistryFile.KindDiagnostic, StringComparison.Ordinal))
            {
                diagnosticNames.TryAdd(code.Name, code);
            }
        }

        int files = 0;
        int literals = 0;
        int uses = 0;
        int checkedSites = 0;
        var notChecked = new List<string>();
        foreach (string file in SourceFiles(src))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (string.Equals(Path.GetFileName(file), RegistryGenerator.DescriptorsFileName, StringComparison.Ordinal))
            {
                continue;
            }

            files++;
            List<Token> tokens = Tokenize(File.ReadAllText(file, s_utf8));
            for (int i = 0; i < tokens.Count; i++)
            {
                Token token = tokens[i];
                if (token.Kind == TokenKind.String && s_code.IsMatch(token.Text))
                {
                    literals++;
                    if (!codes.ContainsKey(token.Text))
                    {
                        result.Findings.Add(new ValidationFinding(UnregisteredRaise, relative + ":" + Line(token) + " uses the code " + token.Text + ", which is not in the registry."));
                    }
                }
                else if (token.Kind == TokenKind.Identifier && token.Text == "DiagnosticDescriptors" && i + 2 < tokens.Count && IsPunct(tokens[i + 1], '.') && tokens[i + 2].Kind == TokenKind.Identifier)
                {
                    uses++;
                    string member = tokens[i + 2].Text;
                    if (!diagnosticNames.TryGetValue(member, out RawCode? entry))
                    {
                        result.Findings.Add(new ValidationFinding(UnregisteredRaise, relative + ":" + Line(token) + " uses DiagnosticDescriptors." + member + ", which is not a registered diagnostic."));
                        continue;
                    }

                    switch (CheckArguments(tokens, i, entry, out string? problem))
                    {
                        case ArgumentCheck.Checked:
                            checkedSites++;
                            break;
                        case ArgumentCheck.Mismatch:
                            checkedSites++;
                            result.Findings.Add(new ValidationFinding(RaiseArguments, relative + ":" + Line(token) + " raises " + entry.Code + " " + member + " with " + problem));
                            break;
                        case ArgumentCheck.NoRaise:
                            break;
                        default:
                            notChecked.Add(relative + ":" + Line(token) + " " + entry.Code + " " + member);
                            break;
                    }
                }
            }
        }

        result.Notes.Add(Format($"{files} source files scanned: {literals} code literals, {uses} DiagnosticDescriptors uses ({checkedSites} raise sites with their arguments compared, {notChecked.Count} without a recognizable argument list)."));
        result.Notes.AddRange(notChecked.Select(static site => "Not resolved: " + site + "."));
    }

    private static ArgumentCheck CheckArguments(List<Token> tokens, int descriptorIndex, RawCode entry, out string? problem)
    {
        problem = null;
        TemplateSyntax.TryGetPlaceholders(entry.Message ?? string.Empty, out IReadOnlyList<string> placeholders, out _);
        ArgumentCheck unresolved = placeholders.Count == 0 ? ArgumentCheck.NoRaise : ArgumentCheck.NotChecked;
        int start = descriptorIndex;
        while (start >= 2 && IsPunct(tokens[start - 1], '.') && tokens[start - 2].Kind == TokenKind.Identifier)
        {
            start -= 2;
        }

        // "name: X" names a parameter; "b ? X : Y" gives one of two descriptors, and the arguments of the call go with both.
        bool isNamed = start >= 3 && IsPunct(tokens[start - 1], ':') && tokens[start - 2].Kind == TokenKind.Identifier
            && (IsPunct(tokens[start - 3], '(') || IsPunct(tokens[start - 3], ','));
        bool isConditional = !isNamed && start > 0 && (IsPunct(tokens[start - 1], '?') || IsPunct(tokens[start - 1], ':'));
        if (isNamed)
        {
            start -= 2;
        }

        if (start == 0 || !(isConditional || IsPunct(tokens[start - 1], '(') || IsPunct(tokens[start - 1], ',')))
        {
            return unresolved;
        }

        int open = -1;
        int depth = 0;
        bool isFirst = true;
        for (int k = start - 1; k >= 0 && open < 0; k--)
        {
            Token token = tokens[k];
            if (token.Kind != TokenKind.Punctuation)
            {
                continue;
            }

            switch (token.Text[0])
            {
                case ')' or ']' or '}':
                    depth++;
                    break;
                case '(':
                    if (depth == 0)
                    {
                        open = k;
                    }
                    else
                    {
                        depth--;
                    }

                    break;
                case '[' or '{':
                    if (depth == 0)
                    {
                        return unresolved;
                    }

                    depth--;
                    break;
                case ';':
                    if (depth == 0)
                    {
                        return unresolved;
                    }

                    break;
                case ',':
                    isFirst &= depth > 0;
                    break;
                default:
                    break;
            }
        }

        if (open < 0)
        {
            return unresolved;
        }

        if (open > 0 && tokens[open - 1].Text == "IsEnabled")
        {
            return ArgumentCheck.NoRaise;
        }

        HashSet<string> named = ReadNamedArguments(tokens, open);
        if (named.Count == 0 && placeholders.Count > 0 && !(isFirst && IsReporterCall(tokens, open) && PassesNoArguments(tokens, open)))
        {
            return ArgumentCheck.NotChecked;
        }

        string[] missing = [.. placeholders.Where(p => !named.Contains(p)).Order(StringComparer.Ordinal)];
        string[] extra = [.. named.Where(n => !placeholders.Contains(n)).Order(StringComparer.Ordinal)];
        if (missing.Length == 0 && extra.Length == 0)
        {
            return ArgumentCheck.Checked;
        }

        var parts = new List<string>();
        if (missing.Length > 0)
        {
            parts.Add("the placeholder " + string.Join(", ", missing) + " of the template missing");
        }

        if (extra.Length > 0)
        {
            parts.Add("the argument " + string.Join(", ", extra) + " that the template does not have");
        }

        problem = string.Join(" and ", parts) + " (template: " + entry.Message + ").";
        return ArgumentCheck.Mismatch;
    }

    /// <summary>Says whether a call is <c>Report</c> of a diagnostics reporter and not of a helper with a list of parameters of its own.</summary>
    private static bool IsReporterCall(List<Token> tokens, int open)
    {
        if (open < 3 || tokens[open - 1].Text != "Report" || !IsPunct(tokens[open - 2], '.'))
        {
            return false;
        }

        Token receiver = tokens[IsPunct(tokens[open - 3], '?') || IsPunct(tokens[open - 3], '!') ? open - 4 : open - 3];
        return receiver.Kind == TokenKind.Identifier
            && (receiver.Text.EndsWith("reporter", StringComparison.OrdinalIgnoreCase) || receiver.Text.TrimStart('_').Equals("diagnostics", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Says whether a call of <c>Report(descriptor, location, arguments, ...)</c> leaves the arguments out or gives an empty list.</summary>
    private static bool PassesNoArguments(List<Token> tokens, int open)
    {
        int depth = 0;
        int position = 0;
        int first = open + 1;
        for (int k = open + 1; k < tokens.Count; k++)
        {
            bool ends = depth == 0 && (IsPunct(tokens[k], ',') || IsPunct(tokens[k], ')'));
            if (ends)
            {
                bool isNamed = k - first > 2 && tokens[first].Kind == TokenKind.Identifier && IsPunct(tokens[first + 1], ':');
                if (isNamed ? tokens[first].Text == "arguments" : position == 2)
                {
                    int value = isNamed ? first + 2 : first;
                    return (k - value == 1 && tokens[value].Text == "default") || (k - value == 2 && IsPunct(tokens[value], '[') && IsPunct(tokens[value + 1], ']'));
                }

                if (IsPunct(tokens[k], ')'))
                {
                    return true;
                }

                position++;
                first = k + 1;
            }
            else if (tokens[k].Kind == TokenKind.Punctuation)
            {
                depth += tokens[k].Text[0] switch
                {
                    '(' or '[' or '{' => 1,
                    ')' or ']' or '}' => -1,
                    _ => 0,
                };
            }
        }

        return false;
    }

    /// <summary>Finds the names of the name and value pairs in a call's argument list, without those that are nested in an inner call.</summary>
    private static HashSet<string> ReadNamedArguments(List<Token> tokens, int open)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<char>();
        stack.Push('(');
        for (int k = open + 1; k < tokens.Count && stack.Count > 0; k++)
        {
            Token token = tokens[k];
            if (token.Kind != TokenKind.Punctuation)
            {
                continue;
            }

            char c = token.Text[0];
            if (c is '(' or '[' or '{')
            {
                if (c == '(' && stack.Count(s => s == '(') == 1 && IsPair(tokens, k))
                {
                    names.Add(tokens[k + 1].Text);
                }

                stack.Push(c);
            }
            else if (c is ')' or ']' or '}')
            {
                stack.Pop();
            }
        }

        return names;
    }

    private static bool IsPair(List<Token> tokens, int paren)
    {
        if (paren + 2 >= tokens.Count || tokens[paren + 1].Kind != TokenKind.String || !IsPunct(tokens[paren + 2], ',') || !s_placeholderName.IsMatch(tokens[paren + 1].Text))
        {
            return false;
        }

        Token before = tokens[paren - 1];
        return before.Kind == TokenKind.Punctuation
            ? before.Text is "(" or "," or "[" or "{" or ">" or "="
            : before.Text == "new" || s_pairFactories.Contains(before.Text, StringComparer.Ordinal);
    }

    private static IEnumerable<string> SourceFiles(string src)
    {
        var pending = new Stack<string>();
        pending.Push(src);
        var files = new List<string>();
        while (pending.Count > 0)
        {
            string directory = pending.Pop();
            foreach (string sub in Directory.GetDirectories(directory))
            {
                string name = Path.GetFileName(sub);
                if (name is not ("bin" or "obj" or "node_modules") && !name.StartsWith('.'))
                {
                    pending.Push(sub);
                }
            }

            files.AddRange(Directory.GetFiles(directory, "*.cs"));
        }

        return files.Order(StringComparer.Ordinal);
    }

    private static bool IsPunct(Token token, char c)
    {
        return token.Kind == TokenKind.Punctuation && token.Text.Length == 1 && token.Text[0] == c;
    }

    private static string Line(Token token)
    {
        return token.Line.ToString(CultureInfo.InvariantCulture);
    }

    private static string Describe(int? chapter)
    {
        return chapter is null ? "no chapter" : "chapter " + chapter.Value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Format(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    private static string KindOf(RawCode code)
    {
        if (code.Code.StartsWith("PSA", StringComparison.Ordinal))
        {
            return RegistryFile.KindOperationError;
        }

        return code.Code.StartsWith("PSL", StringComparison.Ordinal) ? RegistryFile.KindLintRule : RegistryFile.KindDiagnostic;
    }

    /// <summary>Splits C# source into identifiers, string literals (with their value between the quotes), numbers and single punctuation characters; comments, directives and character literals are dropped.</summary>
    /// <param name="text">The source text.</param>
    /// <returns>The tokens with their line numbers.</returns>
    internal static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        int i = 0;
        int line = 1;
        bool lineStart = true;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\n')
            {
                line++;
                i++;
                lineStart = true;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '#' && lineStart)
            {
                i = SkipLine(text, i);
                continue;
            }

            lineStart = false;
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                i = SkipLine(text, i);
                continue;
            }

            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? text.Length : end + 2;
                line += CountLines(text, i, end);
                i = end;
                continue;
            }

            if (c == '\'')
            {
                i++;
                while (i < text.Length && text[i] != '\'' && text[i] != '\n')
                {
                    i += text[i] == '\\' ? 2 : 1;
                }

                i++;
                continue;
            }

            int prefixEnd = i;
            bool verbatim = false;
            bool interpolated = false;
            while (prefixEnd < text.Length && text[prefixEnd] is '@' or '$')
            {
                verbatim |= text[prefixEnd] == '@';
                interpolated |= text[prefixEnd] == '$';
                prefixEnd++;
            }

            if (prefixEnd < text.Length && text[prefixEnd] == '"' && prefixEnd - i <= 3)
            {
                int startLine = line;
                string value = ReadString(text, prefixEnd, verbatim, interpolated, out int next);
                tokens.Add(new Token(TokenKind.String, value, startLine));
                line += CountLines(text, i, next);
                i = next;
                continue;
            }

            if (char.IsLetter(c) || c == '_' || (c == '@' && i + 1 < text.Length && (char.IsLetter(text[i + 1]) || text[i + 1] == '_')))
            {
                int end = i + 1;
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_'))
                {
                    end++;
                }

                tokens.Add(new Token(TokenKind.Identifier, text.Substring(i, end - i).TrimStart('@'), line));
                i = end;
                continue;
            }

            if (char.IsAsciiDigit(c))
            {
                int end = i + 1;
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] is '.' or '_'))
                {
                    end++;
                }

                tokens.Add(new Token(TokenKind.Other, text.Substring(i, end - i), line));
                i = end;
                continue;
            }

            tokens.Add(new Token(TokenKind.Punctuation, c.ToString(), line));
            i++;
        }

        return tokens;
    }

    private static string ReadString(string text, int quote, bool verbatim, bool interpolated, out int next)
    {
        int quotes = 0;
        while (quote + quotes < text.Length && text[quote + quotes] == '"')
        {
            quotes++;
        }

        if (quotes >= 3)
        {
            int close = text.IndexOf(new string('"', quotes), quote + quotes, StringComparison.Ordinal);
            if (close < 0)
            {
                next = text.Length;
                return text.Substring(quote + quotes);
            }

            next = close + quotes;
            return NormalizeRaw(text.Substring(quote + quotes, close - quote - quotes));
        }

        int i = quote + 1;
        int depth = 0;
        var value = new StringBuilder();
        while (i < text.Length)
        {
            char c = text[i];
            if (depth > 0)
            {
                if (c == '"')
                {
                    i = SkipNestedString(text, i + 1);
                    continue;
                }

                if (c == '{')
                {
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                }

                i++;
                continue;
            }

            if (interpolated && c == '{')
            {
                if (i + 1 < text.Length && text[i + 1] == '{')
                {
                    value.Append(c);
                    i += 2;
                    continue;
                }

                depth = 1;
                i++;
                continue;
            }

            if (verbatim)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        value.Append('"');
                        i += 2;
                        continue;
                    }

                    break;
                }
            }
            else
            {
                if (c == '\\' && i + 1 < text.Length)
                {
                    value.Append(c).Append(text[i + 1]);
                    i += 2;
                    continue;
                }

                if (c == '"' || c == '\n')
                {
                    break;
                }
            }

            value.Append(c);
            i++;
        }

        next = Math.Min(i + 1, text.Length);
        return value.ToString();
    }

    /// <summary>The value of a multi-line raw string literal: without the first and last line and the indentation of the closing quotes.</summary>
    private static string NormalizeRaw(string content)
    {
        string[] lines = content.Split('\n');
        if (lines.Length < 3 || lines[0].Trim().Length > 0 || lines[^1].Trim().Length > 0)
        {
            return content;
        }

        string indent = lines[^1].TrimEnd('\r');
        var kept = new List<string>();
        for (int i = 1; i < lines.Length - 1; i++)
        {
            string line = lines[i].TrimEnd('\r');
            kept.Add(line.StartsWith(indent, StringComparison.Ordinal) ? line.Substring(indent.Length) : line);
        }

        return string.Join("\n", kept);
    }

    private static int SkipNestedString(string text, int i)
    {
        while (i < text.Length && text[i] != '"' && text[i] != '\n')
        {
            i += text[i] == '\\' ? 2 : 1;
        }

        return i + 1;
    }

    private static int SkipLine(string text, int i)
    {
        int end = text.IndexOf('\n', i);
        return end < 0 ? text.Length : end;
    }

    private static int CountLines(string text, int from, int to)
    {
        int count = 0;
        for (int i = from; i < to && i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                count++;
            }
        }

        return count;
    }

    internal enum TokenKind
    {
        Identifier,
        String,
        Other,
        Punctuation,
    }

    internal readonly record struct Token(TokenKind Kind, string Text, int Line);

    private enum ArgumentCheck
    {
        NotChecked,
        NoRaise,
        Checked,
        Mismatch,
    }

    private sealed record SpecRow(int Line, string Code, string? Name, string? Severity);

    private sealed record RawBlock(string Key, int? Chapter);

    private sealed record RawCode(string Code, string? Name, string? Kind, int? Chapter, string? Severity, string? Category, string? Message, string? Status, string? RetiredIn, string? Remediation);

    /// <summary>The registry read as leniently as possible: a wrong member type is a finding, not an exception, so that one run reports every problem.</summary>
    private sealed class RawRegistry
    {
        private RawRegistry(Dictionary<string, RawBlock> blocks, List<RawCode> codes)
        {
            Blocks = blocks;
            Codes = codes;
        }

        public Dictionary<string, RawBlock> Blocks { get; }

        public List<RawCode> Codes { get; }

        public static RawRegistry? Read(string json, string label, List<ValidationFinding> findings)
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Disallow });
            }
            catch (JsonException ex)
            {
                findings.Add(new ValidationFinding(RegistryRule, label + " is not valid JSON: " + ex.Message));
                return null;
            }

            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("blocks", out JsonElement blocksElement) || blocksElement.ValueKind != JsonValueKind.Object
                    || !root.TryGetProperty("codes", out JsonElement codesElement) || codesElement.ValueKind != JsonValueKind.Array)
                {
                    findings.Add(new ValidationFinding(RegistryRule, label + " must be an object with a blocks object and a codes array."));
                    return null;
                }

                var blocks = new Dictionary<string, RawBlock>(StringComparer.Ordinal);
                foreach (JsonProperty property in blocksElement.EnumerateObject())
                {
                    int? chapter = null;
                    if (property.Value.ValueKind == JsonValueKind.Object && property.Value.TryGetProperty("chapter", out JsonElement chapterElement) && chapterElement.ValueKind == JsonValueKind.Number && chapterElement.TryGetInt32(out int number))
                    {
                        chapter = number;
                    }

                    blocks[property.Name] = new RawBlock(property.Name, chapter);
                }

                var codes = new List<RawCode>();
                int index = 0;
                foreach (JsonElement element in codesElement.EnumerateArray())
                {
                    index++;
                    string? code = element.ValueKind == JsonValueKind.Object ? String(element, "code") : null;
                    if (code is null)
                    {
                        findings.Add(new ValidationFinding(MalformedCode, label + ": entry " + index.ToString(CultureInfo.InvariantCulture) + " of codes has no code."));
                        continue;
                    }

                    int? entryChapter = element.TryGetProperty("chapter", out JsonElement entryChapterElement) && entryChapterElement.ValueKind == JsonValueKind.Number && entryChapterElement.TryGetInt32(out int entryNumber) ? entryNumber : null;
                    codes.Add(new RawCode(code, String(element, "name"), String(element, "kind"), entryChapter, String(element, "severity"), String(element, "category"), String(element, "message"), String(element, "status"), String(element, "retiredIn"), String(element, "remediation")));
                }

                return new RawRegistry(blocks, codes);
            }
        }

        private static string? String(JsonElement element, string key)
        {
            return element.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
    }
}
