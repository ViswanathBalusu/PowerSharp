using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Reports;

/// <summary>The outcome of one test, in one attempt or after merging the attempts of a run.</summary>
internal enum TestOutcome
{
    /// <summary>The test passed.</summary>
    Passed,

    /// <summary>The test failed (failure, error, timeout, abort).</summary>
    Failed,

    /// <summary>The test was skipped or inconclusive.</summary>
    Skipped,

    /// <summary>Merged outcome: the test failed in the first attempt and passed in a later one (FR-TST-460).</summary>
    Flaky,

    /// <summary>Attempt outcome: the test did not appear in that attempt.</summary>
    NotRun,
}

/// <summary>A TRX file that cannot be read.</summary>
internal sealed class TrxFormatException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="TrxFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    public TrxFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="TrxFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public TrxFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="TrxFormatException"/> class.</summary>
    public TrxFormatException()
        : base("The TRX file is malformed.")
    {
    }
}

/// <summary>One result of a TRX file: one test of one suite in one attempt.</summary>
/// <param name="Suite">The test assembly, taken from the TRX file name (<c>&lt;Assembly&gt;_&lt;tfm&gt;_&lt;arch&gt;.trx</c>).</param>
/// <param name="ClassName">Full name of the test class.</param>
/// <param name="MethodName">Name of the test method, without the arguments of a data row.</param>
/// <param name="Name">Display name of the test, with the arguments of a data row.</param>
/// <param name="Outcome">Passed, failed or skipped.</param>
/// <param name="Duration">Execution time.</param>
/// <param name="Message">The failure message, when there is one.</param>
/// <param name="StackTrace">The stack trace of the failure, when there is one.</param>
internal sealed record TrxResult(
    string Suite,
    string ClassName,
    string MethodName,
    string Name,
    TestOutcome Outcome,
    TimeSpan Duration,
    string? Message,
    string? StackTrace);

/// <summary>Reads TRX files (the Visual Studio test result format that Microsoft.Testing.Extensions.TrxReport writes).</summary>
internal static class TrxReader
{
    private static readonly Regex s_suiteFromFileName = new(
        @"^(?<suite>.+)_(?<tfm>net[^_]+)_(?<arch>[^_]+)$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    /// <summary>Finds the TRX files of a file or of a directory tree, in ordinal path order.</summary>
    /// <param name="path">A TRX file or a directory.</param>
    /// <returns>The TRX files.</returns>
    /// <exception cref="TrxFormatException">The path does not exist.</exception>
    public static IReadOnlyList<string> FindFiles(string path)
    {
        if (File.Exists(path))
        {
            return [path];
        }

        if (!Directory.Exists(path))
        {
            throw new TrxFormatException($"'{path}' is neither a file nor a directory.");
        }

        List<string> files = [.. Directory.EnumerateFiles(path, "*.trx", SearchOption.AllDirectories)];
        files.Sort(StringComparer.Ordinal);

        // `dotnet test` of a solution adds merged/merged-<hash>.trx, a copy of every result of the per-project files;
        // reading both would count each test twice. The copy is only used when nothing else is there.
        List<string> perProject = [.. files.Where(f => !IsMergedCopy(f))];
        return perProject.Count > 0 ? perProject : files;
    }

    private static bool IsMergedCopy(string file)
    {
        return Path.GetFileName(file).StartsWith("merged-", StringComparison.Ordinal)
            && string.Equals(Path.GetFileName(Path.GetDirectoryName(file)), "merged", StringComparison.Ordinal);
    }

    /// <summary>Reads every TRX file below the given paths.</summary>
    /// <param name="paths">TRX files or directories.</param>
    /// <returns>The results of all files, in file order.</returns>
    /// <exception cref="TrxFormatException">A file cannot be read.</exception>
    public static IReadOnlyList<TrxResult> ReadAll(IEnumerable<string> paths)
    {
        List<TrxResult> results = [];
        foreach (string path in paths)
        {
            foreach (string file in FindFiles(path))
            {
                results.AddRange(ReadFile(file));
            }
        }

        return results;
    }

    /// <summary>Reads one TRX file.</summary>
    /// <param name="file">The TRX file.</param>
    /// <returns>The results of the file.</returns>
    /// <exception cref="TrxFormatException">The file is not a TRX file.</exception>
    public static IReadOnlyList<TrxResult> ReadFile(string file)
    {
        string suite = SuiteName(file);
        try
        {
            XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(file, settings);
            var document = XDocument.Load(reader);
            return Read(document, suite);
        }
        catch (XmlException ex)
        {
            throw new TrxFormatException($"'{file}' is not a well-formed TRX file: {ex.Message}", ex);
        }
        catch (IOException ex)
        {
            throw new TrxFormatException($"'{file}' cannot be read: {ex.Message}", ex);
        }
    }

    /// <summary>Reads a TRX document.</summary>
    /// <param name="document">The parsed document.</param>
    /// <param name="suite">The suite name of its results.</param>
    /// <returns>The results.</returns>
    /// <exception cref="TrxFormatException">The document is not a TRX document.</exception>
    public static IReadOnlyList<TrxResult> Read(XDocument document, string suite)
    {
        XElement? root = document.Root;
        if (root is null || root.Name.LocalName != "TestRun")
        {
            throw new TrxFormatException("The document has no TestRun element.");
        }

        Dictionary<string, (string ClassName, string MethodName)> definitions = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement unitTest in root.Descendants().Where(e => e.Name.LocalName == "UnitTest"))
        {
            string? id = (string?)unitTest.Attribute("id");
            XElement? method = unitTest.Elements().FirstOrDefault(e => e.Name.LocalName == "TestMethod");
            if (id is null || method is null)
            {
                continue;
            }

            definitions[id] = (
                (string?)method.Attribute("className") ?? string.Empty,
                (string?)method.Attribute("name") ?? (string?)unitTest.Attribute("name") ?? string.Empty);
        }

        List<TrxResult> results = [];
        foreach (XElement result in root.Descendants().Where(e => e.Name.LocalName == "UnitTestResult"))
        {
            string name = (string?)result.Attribute("testName") ?? string.Empty;
            string className = string.Empty;
            string methodName = name;
            string? testId = (string?)result.Attribute("testId");
            if (testId is not null && definitions.TryGetValue(testId, out (string ClassName, string MethodName) definition))
            {
                className = definition.ClassName;
                methodName = definition.MethodName;
            }

            XElement? error = result.Descendants().FirstOrDefault(e => e.Name.LocalName == "ErrorInfo");
            string? message = error?.Elements().FirstOrDefault(e => e.Name.LocalName == "Message")?.Value;
            string? stackTrace = error?.Elements().FirstOrDefault(e => e.Name.LocalName == "StackTrace")?.Value;
            results.Add(new TrxResult(
                suite,
                className,
                methodName,
                name,
                MapOutcome((string?)result.Attribute("outcome")),
                ParseDuration((string?)result.Attribute("duration")),
                NormalizeText(message),
                NormalizeText(stackTrace)));
        }

        return results;
    }

    /// <summary>Gets the suite name of a TRX file: the file name without the target framework and architecture.</summary>
    /// <param name="file">Path of the TRX file.</param>
    /// <returns>For <c>PowerSharp.Eng.Tests_net10.0_x64.trx</c> the text <c>PowerSharp.Eng.Tests</c>.</returns>
    public static string SuiteName(string file)
    {
        string stem = Path.GetFileNameWithoutExtension(file);
        Match match = s_suiteFromFileName.Match(stem);
        return match.Success ? match.Groups["suite"].Value : stem;
    }

    /// <summary>Maps a TRX outcome word to passed, failed or skipped. Unknown words count as failed: a result that is not understood must not look green.</summary>
    /// <param name="outcome">The <c>outcome</c> attribute of a result.</param>
    /// <returns>The outcome.</returns>
    public static TestOutcome MapOutcome(string? outcome)
    {
        return outcome switch
        {
            "Passed" or "PassedButRunAborted" or "Completed" => TestOutcome.Passed,
            "NotExecuted" or "Inconclusive" or "NotRunnable" or "Pending" => TestOutcome.Skipped,
            _ => TestOutcome.Failed,
        };
    }

    private static TimeSpan ParseDuration(string? text)
    {
        return text is not null && TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out TimeSpan value) ? value : TimeSpan.Zero;
    }

    private static string? NormalizeText(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }
}

/// <summary>One test after the attempts of a run were merged.</summary>
/// <param name="Suite">The test assembly.</param>
/// <param name="ClassName">Full name of the test class.</param>
/// <param name="MethodName">Name of the test method.</param>
/// <param name="Name">Display name of the test.</param>
/// <param name="Outcome">The final outcome: passed, failed, flaky or skipped.</param>
/// <param name="Attempts">The outcome in each attempt, in attempt order; a test that did not fail in the first attempt was not retried and has one entry.</param>
/// <param name="Duration">Execution time of the first attempt.</param>
/// <param name="Message">The first failure message of any attempt.</param>
/// <param name="StackTrace">The stack trace that belongs to <paramref name="Message"/>.</param>
internal sealed record TestRecord(
    string Suite,
    string ClassName,
    string MethodName,
    string Name,
    TestOutcome Outcome,
    IReadOnlyList<TestOutcome> Attempts,
    TimeSpan Duration,
    string? Message,
    string? StackTrace)
{
    /// <summary>Gets the name that identifies the test inside its suite: class and display name.</summary>
    public string FullName => ClassName.Length == 0 ? Name : ClassName + "." + Name;
}

/// <summary>Merges the attempts of one test run (FR-TST-460, FR-TST-463).</summary>
internal static class AttemptMerger
{
    /// <summary>
    /// Merges the results of the attempts of a run. The first attempt is the full run and defines the tests; a later
    /// attempt is a retry of the tests that failed. A test that passed or was skipped in the first attempt keeps that
    /// outcome. A test that failed in the first attempt is flaky when it passed in a later attempt, and failed when it
    /// failed in all attempts or was missing from them: a retry that did not run a test never hides its failure.
    /// </summary>
    /// <param name="attempts">The results of each attempt, in order.</param>
    /// <returns>One record per test of the first attempt, ordered by suite, class and name (ordinal).</returns>
    public static IReadOnlyList<TestRecord> Merge(IReadOnlyList<IReadOnlyList<TrxResult>> attempts)
    {
        if (attempts.Count == 0)
        {
            return [];
        }

        List<Dictionary<(string Suite, string Key), Aggregate>> perAttempt = [.. attempts.Select(Aggregate.Group)];
        List<TestRecord> records = [];
        foreach (KeyValuePair<(string Suite, string Key), Aggregate> first in perAttempt[0])
        {
            Aggregate head = first.Value;
            List<TestOutcome> outcomes = [head.Outcome];
            string? message = head.Message;
            string? stackTrace = head.StackTrace;
            bool laterPassed = false;
            for (int i = 1; head.Outcome == TestOutcome.Failed && i < perAttempt.Count; i++)
            {
                if (perAttempt[i].TryGetValue(first.Key, out Aggregate? later))
                {
                    outcomes.Add(later.Outcome);
                    laterPassed |= later.Outcome == TestOutcome.Passed;
                    if (message is null && later.Message is not null)
                    {
                        message = later.Message;
                        stackTrace = later.StackTrace;
                    }
                }
                else
                {
                    outcomes.Add(TestOutcome.NotRun);
                }
            }

            TestOutcome final = head.Outcome != TestOutcome.Failed ? head.Outcome : laterPassed ? TestOutcome.Flaky : TestOutcome.Failed;
            TrxResult sample = head.Sample;
            records.Add(new TestRecord(sample.Suite, sample.ClassName, sample.MethodName, sample.Name, final, outcomes, head.Duration, message, stackTrace));
        }

        records.Sort(static (a, b) =>
        {
            int c = string.CompareOrdinal(a.Suite, b.Suite);
            if (c != 0)
            {
                return c;
            }

            c = string.CompareOrdinal(a.ClassName, b.ClassName);
            return c != 0 ? c : string.CompareOrdinal(a.Name, b.Name);
        });
        return records;
    }

    private sealed class Aggregate
    {
        public Aggregate(TrxResult sample)
        {
            Sample = sample;
            Outcome = sample.Outcome;
            Duration = sample.Duration;
            Message = sample.Outcome == TestOutcome.Failed ? sample.Message : null;
            StackTrace = sample.Outcome == TestOutcome.Failed ? sample.StackTrace : null;
        }

        public TrxResult Sample { get; }

        public TestOutcome Outcome { get; private set; }

        public TimeSpan Duration { get; private set; }

        public string? Message { get; private set; }

        public string? StackTrace { get; private set; }

        /// <summary>Groups the results of one attempt by suite and test; a test that appears twice counts as failed when either result failed.</summary>
        public static Dictionary<(string Suite, string Key), Aggregate> Group(IReadOnlyList<TrxResult> results)
        {
            Dictionary<(string Suite, string Key), Aggregate> groups = [];
            foreach (TrxResult result in results)
            {
                string key = result.ClassName + "\n" + result.Name;
                if (!groups.TryGetValue((result.Suite, key), out Aggregate? existing))
                {
                    groups[(result.Suite, key)] = new Aggregate(result);
                    continue;
                }

                existing.Add(result);
            }

            return groups;
        }

        private void Add(TrxResult result)
        {
            Duration += result.Duration;
            if (result.Outcome == TestOutcome.Failed)
            {
                if (Outcome != TestOutcome.Failed)
                {
                    Message = result.Message;
                    StackTrace = result.StackTrace;
                }

                Outcome = TestOutcome.Failed;
            }
            else if (result.Outcome == TestOutcome.Passed && Outcome == TestOutcome.Skipped)
            {
                Outcome = TestOutcome.Passed;
            }
        }
    }
}
