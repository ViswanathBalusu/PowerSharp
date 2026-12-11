// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Fuzz.Regressions;

/// <summary>One regression input: a file under <c>fuzz/regressions/&lt;target&gt;/</c> that a fixed finding left behind (FR-TST-215).</summary>
public sealed class RegressionInput
{
    internal RegressionInput(string target, string name, string path, ReadOnlyMemory<byte> content)
    {
        Target = target;
        Name = name;
        Path = path;
        Content = content;
    }

    /// <summary>Gets the name of the target that the input runs against (the name of its folder).</summary>
    public string Target { get; }

    /// <summary>Gets the file name without the extension.</summary>
    public string Name { get; }

    /// <summary>Gets the full path of the input file.</summary>
    public string Path { get; }

    /// <summary>Gets the content of the file.</summary>
    public ReadOnlyMemory<byte> Content { get; }

    /// <summary>Gets <c>&lt;target&gt;/&lt;name&gt;</c>, which names the input in reports.</summary>
    public string Id => string.Concat(Target, "/", Name);
}

/// <summary>The files of a regression folder: the inputs, and what is wrong with the folder.</summary>
/// <param name="Inputs">The inputs, in ordinal order of target and file name.</param>
/// <param name="Problems">One line for every file or folder that does not follow the layout of <see cref="RegressionCorpus"/>; empty for a folder that does.</param>
public sealed record RegressionScan(IReadOnlyList<RegressionInput> Inputs, IReadOnlyList<string> Problems);

/// <summary>The oracle's judgement of one regression input.</summary>
/// <param name="Input">The input.</param>
/// <param name="Execution">What running it did.</param>
public sealed record RegressionResult(RegressionInput Input, FuzzExecution Execution)
{
    /// <summary>Gets a value indicating whether the oracle accepts the run: the finding is fixed.</summary>
    public bool Passed => !Execution.Verdict.IsFailure;

    /// <summary>Gets one line that describes the failure, or <see langword="null"/> when the input passed.</summary>
    public string? Failure => Execution.Verdict.Primary is { } violation
        ? string.Concat(Input.Id, ": ", violation.Kind.ToString(), " ", violation.Signature.Hash, ": ", violation.Message)
        : null;
}

/// <summary>The outcome of <see cref="RegressionCorpus.Run"/>.</summary>
/// <param name="Results">The result of every input that ran.</param>
/// <param name="Problems">The layout problems of the folder, and the inputs whose target is not registered.</param>
public sealed record RegressionReport(IReadOnlyList<RegressionResult> Results, IReadOnlyList<string> Problems)
{
    /// <summary>Gets the results that failed: findings that are not fixed.</summary>
    public IReadOnlyList<RegressionResult> Failures => [.. Results.Where(static result => !result.Passed)];

    /// <summary>Gets a value indicating whether every input passed and the folder has no problems.</summary>
    public bool Succeeded => Problems.Count == 0 && Results.All(static result => result.Passed);

    /// <summary>Describes what is wrong, one line each, for a test message or the command line; empty when <see cref="Succeeded"/>.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        var text = new StringBuilder();
        foreach (string problem in Problems)
        {
            _ = text.Append("problem: ").Append(problem).Append('\n');
        }

        foreach (RegressionResult failure in Failures)
        {
            _ = text.Append("failed: ").Append(failure.Failure).Append('\n');
        }

        return text.ToString();
    }
}

/// <summary>What <see cref="RegressionCorpus.Add"/> did.</summary>
public enum RegressionAction
{
    /// <summary>The input was written.</summary>
    Added,

    /// <summary>The same input is in the folder already.</summary>
    AlreadyPresent,

    /// <summary>The input still fails, so the finding is not fixed: nothing was written.</summary>
    StillFailing,
}

/// <summary>The outcome of <see cref="RegressionCorpus.Add"/>.</summary>
/// <param name="Action">What happened.</param>
/// <param name="Path">The path of the input file (where it was or would be written).</param>
/// <param name="Execution">The run that checked the input.</param>
public sealed record RegressionAddResult(RegressionAction Action, string Path, FuzzExecution Execution);

/// <summary>
/// The regression inputs of the fuzzer (FR-TST-215): every fixed finding becomes a file under <c>fuzz/regressions/&lt;target&gt;/</c> that
/// the PR test suite runs against the target again, so a fixed bug cannot come back unnoticed.
/// </summary>
/// <remarks>
/// <para>
/// Layout: <c>&lt;root&gt;/&lt;target&gt;/&lt;name&gt;.bin</c> is an input; <c>&lt;name&gt;.json</c> next to it is an optional note (the
/// <c>meta.json</c> of the finding, which <see cref="Add"/> writes); <c>README.md</c> is allowed at the root and in a target folder. Anything
/// else is a problem that <see cref="Scan"/> reports, so a misnamed file cannot silently stop an input from running. The folder name is the
/// target name (<see cref="FindingLayout.ValidateTargetName"/>); an input is at most <see cref="MaxInputBytes"/>.
/// </para>
/// <para>
/// <see cref="Run"/> runs the inputs in this process with <see cref="Engine.RunInput"/>, the run of a campaign: a new
/// <see cref="Primitives.Operations.OperationScope"/> with <see cref="Primitives.Limits.ResourceLimits.Untrusted"/>, judged by the oracle of
/// FR-TST-213. Inputs are fixed findings, so a run that crashes the process or hangs is a regression that the test host reports; campaigns
/// run in worker processes (FR-TST-217) because they look for inputs that do that.
/// </para>
/// </remarks>
public sealed class RegressionCorpus
{
    /// <summary>The extension of an input file.</summary>
    public const string InputExtension = ".bin";

    /// <summary>The extension of the note that goes with an input.</summary>
    public const string NoteExtension = ".json";

    /// <summary>The name of the description file that the root and each target folder may hold.</summary>
    public const string ReadmeFileName = "README.md";

    /// <summary>The largest input in bytes: regression inputs are minimized, and a larger file is a problem, not an input.</summary>
    public const int MaxInputBytes = 1 << 20;

    private const int ContentHashLength = 8;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="root">The folder that holds the target folders, <c>fuzz/regressions</c> of the repository.</param>
    public RegressionCorpus(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        Root = Path.GetFullPath(root);
    }

    /// <summary>Gets the regression folder as a full path.</summary>
    public string Root { get; }

    /// <summary>Finds <c>fuzz/regressions</c> in the folders above the tool or the current directory.</summary>
    /// <returns>The full path, or <see langword="null"/> when there is none.</returns>
    public static string? FindDefaultRoot()
    {
        return FuzzFolders.Find(FuzzFolders.Regressions);
    }

    /// <summary>Gets the file name (without the extension) that <see cref="Add"/> gives an input: the signature hash of the finding and the start of the content hash.</summary>
    /// <param name="signature">The signature of the finding.</param>
    /// <param name="content">The input.</param>
    /// <returns>The name, such as <c>0123456789abcdef-89abcdef</c>.</returns>
    public static string NameOf(StackSignature signature, ReadOnlySpan<byte> content)
    {
        ArgumentNullException.ThrowIfNull(signature);
        string contentHash = Convert.ToHexStringLower(SHA256.HashData(content))[..ContentHashLength];
        return string.Concat(signature.Hash, "-", contentHash);
    }

    /// <summary>Reads the folder: the inputs, and the files that do not follow the layout.</summary>
    /// <param name="target">Only the inputs of this target (the other folders are still checked), or <see langword="null"/> for all.</param>
    /// <returns>The inputs and the problems.</returns>
    public RegressionScan Scan(string? target = null)
    {
        List<RegressionInput> inputs = [];
        List<string> problems = [];
        if (!Directory.Exists(Root))
        {
            problems.Add(string.Concat("The regression folder ", Root, " does not exist."));
            return new RegressionScan(inputs, problems);
        }

        foreach (string file in Directory.GetFiles(Root).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            if (!string.Equals(name, ReadmeFileName, StringComparison.Ordinal))
            {
                problems.Add(string.Concat(name, ": only ", ReadmeFileName, " and the target folders belong in the regression folder."));
            }
        }

        foreach (string directory in Directory.GetDirectories(Root).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(directory);
            if (!IsValidTargetName(name))
            {
                problems.Add(string.Concat(name, ": the folder name is not a valid target name."));
                continue;
            }

            ScanTarget(directory, name, target is null || string.Equals(target, name, StringComparison.Ordinal), inputs, problems);
        }

        return new RegressionScan(inputs, problems);
    }

    /// <summary>
    /// Runs every input against its target with the oracle of FR-TST-213. An input whose target is not registered is a problem, so renaming
    /// a target without moving its folder fails the suite instead of dropping the inputs.
    /// </summary>
    /// <param name="registry">The targets.</param>
    /// <param name="target">Only the inputs of this target, or <see langword="null"/> for all.</param>
    /// <param name="oracle">The oracle, or <see langword="null"/> for the default rules.</param>
    /// <returns>The results and the problems.</returns>
    public RegressionReport Run(TargetRegistry registry, string? target = null, Oracle? oracle = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        RegressionScan scan = Scan(target);
        List<string> problems = [.. scan.Problems];
        List<RegressionResult> results = [];
        oracle ??= new Oracle();
        foreach (RegressionInput input in scan.Inputs)
        {
            if (!registry.TryGet(input.Target, out IFuzzTarget? fuzzTarget))
            {
                problems.Add(string.Concat(input.Id, ": no target named '", input.Target, "' is registered; move the input to the folder of the target's new name."));
                continue;
            }

            results.Add(new RegressionResult(input, Engine.RunInput(fuzzTarget, input.Content.Span, oracle)));
        }

        return new RegressionReport(results, problems);
    }

    /// <summary>
    /// Makes a fixed finding a regression input: checks that its minimized input (or its input when it is not minimized) passes now, and
    /// writes it as <c>&lt;target&gt;/&lt;signature-hash&gt;-&lt;content-hash&gt;.bin</c> with the finding's <c>meta.json</c> as
    /// <c>.json</c>. An input that still fails is not written: the finding is not fixed.
    /// </summary>
    /// <param name="target">The target of the finding, in the state of the fix.</param>
    /// <param name="finding">The stored finding.</param>
    /// <param name="allowFailing"><see langword="true"/> to write an input that still fails (a finding that is to stay open and fail the suite on purpose).</param>
    /// <param name="oracle">The oracle, or <see langword="null"/> for the default rules.</param>
    /// <returns>What happened.</returns>
    /// <exception cref="ArgumentException">The target is not the finding's, or the input is larger than <see cref="MaxInputBytes"/>.</exception>
    public RegressionAddResult Add(IFuzzTarget target, StoredFinding finding, bool allowFailing = false, Oracle? oracle = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(finding);
        string name = FindingLayout.ValidateTargetName(finding.Metadata.Target);
        if (!string.Equals(target.Name, name, StringComparison.Ordinal))
        {
            throw new ArgumentException($"The finding is of target '{name}', not '{target.Name}'.", nameof(target));
        }

        ReadOnlyMemory<byte> content = finding.Minimized ?? finding.Input;
        if (content.Length > MaxInputBytes)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The input has {content.Length} bytes; a regression input has at most {MaxInputBytes}. Minimize the finding first."), nameof(finding));
        }

        string directory = Path.Combine(Root, name);
        string fileName = NameOf(finding.Signature, content.Span);
        string path = Path.Combine(directory, fileName + InputExtension);
        FuzzExecution execution = Engine.RunInput(target, content.Span, oracle ?? new Oracle());
        if (execution.Verdict.IsFailure && !allowFailing)
        {
            return new RegressionAddResult(RegressionAction.StillFailing, path, execution);
        }

        if (File.Exists(path) && new FileInfo(path).Length == content.Length && File.ReadAllBytes(path).AsSpan().SequenceEqual(content.Span))
        {
            return new RegressionAddResult(RegressionAction.AlreadyPresent, path, execution);
        }

        _ = Directory.CreateDirectory(directory);
        WriteFile(path, content.Span);
        WriteFile(Path.Combine(directory, fileName + NoteExtension), Encoding.UTF8.GetBytes(finding.Metadata.ToJson()));
        return new RegressionAddResult(RegressionAction.Added, path, execution);
    }

    private static void ScanTarget(string directory, string target, bool collect, List<RegressionInput> inputs, List<string> problems)
    {
        string[] files = [.. Directory.GetFiles(directory).Order(StringComparer.Ordinal)];
        HashSet<string> stems = new(StringComparer.Ordinal);
        foreach (string file in files)
        {
            if (string.Equals(Path.GetExtension(file), InputExtension, StringComparison.Ordinal))
            {
                _ = stems.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        foreach (string subdirectory in Directory.GetDirectories(directory).Order(StringComparer.Ordinal))
        {
            problems.Add(string.Concat(target, "/", Path.GetFileName(subdirectory), ": a target folder holds files only; inputs in a subfolder would not run."));
        }

        foreach (string file in files)
        {
            string fileName = Path.GetFileName(file);
            string stem = Path.GetFileNameWithoutExtension(file);
            string id = string.Concat(target, "/", fileName);
            if (string.Equals(fileName, ReadmeFileName, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(Path.GetExtension(file), NoteExtension, StringComparison.Ordinal))
            {
                if (!stems.Contains(stem))
                {
                    problems.Add(string.Concat(id, ": a note without an input (", stem, InputExtension, ")."));
                }

                continue;
            }

            if (!string.Equals(Path.GetExtension(file), InputExtension, StringComparison.Ordinal))
            {
                problems.Add(string.Concat(id, ": an input file has the extension ", InputExtension, "; this file would never run."));
                continue;
            }

            long length = new FileInfo(file).Length;
            if (length > MaxInputBytes)
            {
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{id}: {length} bytes; a regression input has at most {MaxInputBytes}. Minimize it."));
                continue;
            }

            if (collect)
            {
                inputs.Add(new RegressionInput(target, stem, file, File.ReadAllBytes(file)));
            }
        }
    }

    private static bool IsValidTargetName(string name)
    {
        try
        {
            _ = FindingLayout.ValidateTargetName(name);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void WriteFile(string path, ReadOnlySpan<byte> content)
    {
        string temporary = string.Create(CultureInfo.InvariantCulture, $"{path}.{Environment.ProcessId}.tmp");
        File.WriteAllBytes(temporary, content.ToArray());
        File.Move(temporary, path, overwrite: true);
    }
}
