using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PowerSharp.Reports;

namespace PowerSharp.Flaky;

/// <summary>A test method: the unit of the quarantine. A data-driven test is quarantined with all its rows, because the test platform selects methods.</summary>
/// <param name="Suite">The test assembly.</param>
/// <param name="Test">Full name of the class, a dot, and the method.</param>
internal readonly record struct TestKey(string Suite, string Test) : IComparable<TestKey>
{
    /// <inheritdoc/>
    public int CompareTo(TestKey other)
    {
        int c = string.CompareOrdinal(Suite, other.Suite);
        return c != 0 ? c : string.CompareOrdinal(Test, other.Test);
    }
}

/// <summary>One entry of <c>tests/quarantine.json</c>.</summary>
/// <param name="Key">The test.</param>
/// <param name="Since">The day on which the quarantine was proposed; the 14 days of FR-TST-462 begin here.</param>
/// <param name="Reason">Why the test is there.</param>
internal sealed record QuarantineEntry(TestKey Key, DateOnly Since, string Reason);

/// <summary>A quarantine file, a history or an outcomes file that cannot be read.</summary>
internal sealed class QuarantineFormatException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="QuarantineFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    public QuarantineFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="QuarantineFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public QuarantineFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="QuarantineFormatException"/> class.</summary>
    public QuarantineFormatException()
        : base("The quarantine input is malformed.")
    {
    }
}

/// <summary>Reads and writes <c>tests/quarantine.json</c>, the list that tags a test as quarantined (spec 36 section 6.8, FR-TST-461).</summary>
internal static class QuarantineList
{
    /// <summary>The value of the <c>schema</c> property.</summary>
    public const string Schema = "powersharp-quarantine/1";

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Reads the list.</summary>
    /// <param name="file">The JSON file.</param>
    /// <returns>The entries, ordered by suite and test.</returns>
    /// <exception cref="QuarantineFormatException">The file cannot be read, or an entry is incomplete or listed twice.</exception>
    public static IReadOnlyList<QuarantineEntry> Read(string file)
    {
        return QuarantineJson.Read(file, Schema, root =>
        {
            SortedDictionary<TestKey, QuarantineEntry> entries = [];
            foreach (JsonElement item in root.GetProperty("tests").EnumerateArray())
            {
                TestKey key = new(QuarantineJson.Text(item, "suite"), QuarantineJson.Text(item, "test"));
                if (!entries.TryAdd(key, new QuarantineEntry(key, ParseDate(QuarantineJson.Text(item, "since")), QuarantineJson.Text(item, "reason"))))
                {
                    throw new QuarantineFormatException($"'{file}' lists {key.Suite} {key.Test} twice.");
                }
            }

            return entries.Values.ToList();
        });
    }

    /// <summary>Writes the list as JSON.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The JSON text, with a final line end; the same entries give the same text in any order.</returns>
    public static string ToJson(IEnumerable<QuarantineEntry> entries)
    {
        return QuarantineJson.Write(json =>
        {
            json.WriteString("schema", Schema);
            json.WriteStartArray("tests");
            foreach (QuarantineEntry entry in entries.OrderBy(static e => e.Key))
            {
                json.WriteStartObject();
                json.WriteString("suite", entry.Key.Suite);
                json.WriteString("test", entry.Key.Test);
                json.WriteString("since", Date(entry.Since));
                json.WriteString("reason", entry.Reason);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        });
    }

    /// <summary>Writes a day as <c>yyyy-MM-dd</c>.</summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    public static string Date(DateOnly day)
    {
        return day.ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>Reads a day written as <c>yyyy-MM-dd</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The day.</returns>
    /// <exception cref="QuarantineFormatException">The text is no such day.</exception>
    public static DateOnly ParseDate(string text)
    {
        return DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
            ? day
            : throw new QuarantineFormatException($"'{text}' is no date of the form {DateFormat}.");
    }
}

/// <summary>What one outcomes file says about one test method: one of its runs.</summary>
/// <param name="Key">The test.</param>
/// <param name="Outcome">Flaky when any row was flaky, else failed when any failed, else passed when any passed, else skipped or not run.</param>
internal readonly record struct MethodOutcome(TestKey Key, TestOutcome Outcome);

/// <summary>One <c>outcomes.json</c> of powersharp-flaky, by test method. Every leg of a run (a system) writes its own, so each file is one run of each of its tests.</summary>
/// <param name="RunId">The CI run, or an empty text.</param>
/// <param name="Methods">The outcome of each method.</param>
internal sealed record OutcomeFile(string RunId, IReadOnlyList<MethodOutcome> Methods)
{
    /// <summary>Reads the outcomes files of a directory tree in ordinal path order.</summary>
    /// <param name="directory">The directory.</param>
    /// <returns>The files.</returns>
    /// <exception cref="QuarantineFormatException">The directory is missing or a file cannot be read.</exception>
    public static IReadOnlyList<OutcomeFile> ReadAll(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new QuarantineFormatException($"the directory '{directory}' does not exist.");
        }

        string[] files = Directory.GetFiles(directory, OutcomesReader.FileName, SearchOption.AllDirectories);
        Array.Sort(files, StringComparer.Ordinal);
        return [.. files.Select(Read)];
    }

    /// <summary>Reads one outcomes file.</summary>
    /// <param name="file">The JSON file.</param>
    /// <returns>Its outcomes.</returns>
    /// <exception cref="QuarantineFormatException">The file cannot be read.</exception>
    public static OutcomeFile Read(string file)
    {
        return QuarantineJson.Read(file, RecordOutcomes.Schema, root =>
        {
            SortedDictionary<TestKey, TestOutcome> methods = [];
            foreach (JsonElement test in root.GetProperty("tests").EnumerateArray())
            {
                string name = test.TryGetProperty("method", out JsonElement method) ? method.GetString()! : QuarantineJson.Text(test, "test");
                TestKey key = new(QuarantineJson.Text(test, "suite"), name);
                TestOutcome outcome = Parse(QuarantineJson.Text(test, "outcome"));
                if (!methods.TryGetValue(key, out TestOutcome known) || Weight(outcome) > Weight(known))
                {
                    methods[key] = outcome;
                }
            }

            string run = root.GetProperty("run").TryGetProperty("id", out JsonElement id) ? id.GetString()! : string.Empty;
            return new OutcomeFile(run, [.. methods.Select(static pair => new MethodOutcome(pair.Key, pair.Value))]);
        });
    }

    private static TestOutcome Parse(string word)
    {
        foreach (TestOutcome outcome in Enum.GetValues<TestOutcome>())
        {
            if (RecordOutcomes.Word(outcome) == word)
            {
                return outcome;
            }
        }

        throw new QuarantineFormatException($"'{word}' is no outcome.");
    }

    private static int Weight(TestOutcome outcome)
    {
        return outcome switch
        {
            TestOutcome.Flaky => 4,
            TestOutcome.Failed => 3,
            TestOutcome.Passed => 2,
            TestOutcome.Skipped => 1,
            _ => 0,
        };
    }
}

/// <summary>The outcomes of a test that was flaky lately.</summary>
/// <param name="Outcomes">One letter for each run, the newest last: <c>P</c> passed, <c>F</c> failed, <c>K</c> flaky. It begins with a flaky run.</param>
/// <param name="Proposed">The day on which the quarantine of the test was proposed first, or <see langword="null"/>.</param>
internal sealed record RecentOutcomes(string Outcomes, DateOnly? Proposed);

/// <summary>
/// What each night hands to the next: the outcomes of the tests that were flaky in their last 20 runs, and how often in a row each quarantined test passed.
/// A test that was not flaky is not in it, since passed and failed runs alone never lead to a quarantine.
/// </summary>
internal sealed class TestHistory
{
    /// <summary>The value of the <c>schema</c> property.</summary>
    public const string Schema = "powersharp-test-history/1";

    private const int MaxRuns = 200;

    /// <summary>Gets the CI runs that are in the history, the newest last.</summary>
    public List<string> Runs { get; } = [];

    /// <summary>Gets the recent outcomes of each test that was flaky.</summary>
    public SortedDictionary<TestKey, RecentOutcomes> Tests { get; } = [];

    /// <summary>Gets how often in a row each quarantined test passed in the job of the quarantined tests.</summary>
    public SortedDictionary<TestKey, int> Passes { get; } = [];

    /// <summary>Reads a history.</summary>
    /// <param name="file">The JSON file.</param>
    /// <returns>The history; an empty one when there is no such file, as in the first night.</returns>
    /// <exception cref="QuarantineFormatException">The file cannot be read.</exception>
    public static TestHistory Read(string file)
    {
        return !File.Exists(file) ? new TestHistory() : QuarantineJson.Read(file, Schema, static root =>
        {
            TestHistory history = new();
            history.Runs.AddRange(root.GetProperty("runs").EnumerateArray().Select(static run => run.GetString()!));
            foreach (JsonElement test in root.GetProperty("tests").EnumerateArray())
            {
                DateOnly? proposed = test.TryGetProperty("proposed", out JsonElement day) ? QuarantineList.ParseDate(day.GetString()!) : null;
                history.Tests.Add(new TestKey(QuarantineJson.Text(test, "suite"), QuarantineJson.Text(test, "test")), new RecentOutcomes(QuarantineJson.Text(test, "outcomes"), proposed));
            }

            foreach (JsonElement test in root.GetProperty("quarantined").EnumerateArray())
            {
                history.Passes.Add(new TestKey(QuarantineJson.Text(test, "suite"), QuarantineJson.Text(test, "test")), test.GetProperty("passes").GetInt32());
            }

            return history;
        });
    }

    /// <summary>Adds the runs that are not in the history yet.</summary>
    /// <param name="files">The outcomes files, the oldest first.</param>
    /// <param name="quarantined">The tests that are quarantined; a run from before the quarantine says nothing about them.</param>
    public void Add(IEnumerable<OutcomeFile> files, IReadOnlySet<TestKey> quarantined)
    {
        HashSet<string> known = [.. Runs];
        foreach (OutcomeFile file in files.Where(file => !known.Contains(file.RunId)))
        {
            foreach (MethodOutcome method in file.Methods)
            {
                char letter = method.Outcome switch { TestOutcome.Passed => 'P', TestOutcome.Failed => 'F', TestOutcome.Flaky => 'K', _ => '\0' };
                bool listed = Tests.TryGetValue(method.Key, out RecentOutcomes? recent);
                if (letter == '\0' || quarantined.Contains(method.Key) || (!listed && letter != 'K'))
                {
                    continue;
                }

                string outcomes = (recent?.Outcomes ?? string.Empty) + letter;
                if (outcomes.Length > QuarantineRules.Window)
                {
                    outcomes = outcomes[^QuarantineRules.Window..];
                }

                int first = outcomes.IndexOf('K', StringComparison.Ordinal);
                if (first < 0)
                {
                    _ = Tests.Remove(method.Key);
                }
                else
                {
                    Tests[method.Key] = new RecentOutcomes(outcomes, recent?.Proposed);
                }
            }

            if (file.RunId.Length > 0 && !Runs.Contains(file.RunId))
            {
                Runs.Add(file.RunId);
            }
        }

        if (Runs.Count > MaxRuns)
        {
            Runs.RemoveRange(0, Runs.Count - MaxRuns);
        }
    }

    /// <summary>Writes the history as JSON.</summary>
    /// <returns>The JSON text, with a final line end.</returns>
    public string ToJson()
    {
        return QuarantineJson.Write(json =>
        {
            json.WriteString("schema", Schema);
            json.WriteStartArray("runs");
            foreach (string run in Runs)
            {
                json.WriteStringValue(run);
            }

            json.WriteEndArray();
            json.WriteStartArray("tests");
            foreach ((TestKey key, RecentOutcomes recent) in Tests)
            {
                json.WriteStartObject();
                json.WriteString("suite", key.Suite);
                json.WriteString("test", key.Test);
                json.WriteString("outcomes", recent.Outcomes);
                if (recent.Proposed is DateOnly day)
                {
                    json.WriteString("proposed", QuarantineList.Date(day));
                }

                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteStartArray("quarantined");
            foreach ((TestKey key, int passes) in Passes)
            {
                json.WriteStartObject();
                json.WriteString("suite", key.Suite);
                json.WriteString("test", key.Test);
                json.WriteNumber("passes", passes);
                json.WriteEndObject();
            }

            json.WriteEndArray();
        });
    }
}

/// <summary>The state of a quarantined test after a night.</summary>
/// <param name="Entry">The entry of the list.</param>
/// <param name="Tonight">What the job of the quarantined tests said over all its systems; <see langword="null"/> when it said nothing about the test.</param>
/// <param name="Passes">How many nights in a row the test passed.</param>
/// <param name="AgeInDays">Days since the quarantine was proposed.</param>
internal sealed record QuarantinedTest(QuarantineEntry Entry, TestOutcome? Tonight, int Passes, int AgeInDays)
{
    /// <summary>Gets a value indicating whether the test is quarantined for longer than FR-TST-462 allows.</summary>
    public bool IsOverdue => AgeInDays > QuarantineRules.MaxAgeInDays;

    /// <summary>Gets a value indicating whether the test passed often enough to leave the quarantine.</summary>
    public bool IsStable => Passes >= QuarantineRules.PassesForRelease;

    /// <summary>Gets a value indicating whether the test does not exist any more on any system.</summary>
    public bool IsGone => Tonight == TestOutcome.NotRun;

    /// <summary>Gets a value indicating whether nobody ran the test tonight, which would hide it.</summary>
    public bool IsUnobserved => Tonight is null;
}

/// <summary>What a night decides.</summary>
/// <param name="Added">The tests to quarantine.</param>
/// <param name="Quarantined">The tests that are quarantined, with their state.</param>
internal sealed record QuarantineDecision(IReadOnlyList<QuarantineEntry> Added, IReadOnlyList<QuarantinedTest> Quarantined)
{
    /// <summary>Gets the quarantined tests that are proposed for release: they passed ten nights in a row, or do not exist any more.</summary>
    public IReadOnlyList<QuarantinedTest> Released { get; } = [.. Quarantined.Where(static test => test.IsStable || test.IsGone)];

    /// <summary>Gets the list as it would be after the proposal.</summary>
    public IReadOnlyList<QuarantineEntry> Proposal => [.. Quarantined.Except(Released).Select(static test => test.Entry), .. Added];

    /// <summary>Gets a value indicating whether the report passes: no quarantine is too old, and every quarantined test ran.</summary>
    public bool Passes => !Quarantined.Any(static test => test.IsOverdue || test.IsUnobserved);
}

/// <summary>The rules of spec 36 section 6.8.</summary>
internal static class QuarantineRules
{
    /// <summary>How many runs of a test count.</summary>
    public const int Window = 20;

    /// <summary>So many flaky runs within the window quarantine a test (FR-TST-461).</summary>
    public const int FlakyRuns = 2;

    /// <summary>So many nights in a row a quarantined test has to pass before its release is proposed.</summary>
    public const int PassesForRelease = 10;

    /// <summary>A quarantine that is older fails the report (FR-TST-462).</summary>
    public const int MaxAgeInDays = 14;

    /// <summary>Applies the rules to a night and brings the history up to date.</summary>
    /// <param name="list">The quarantined tests, from <c>tests/quarantine.json</c>.</param>
    /// <param name="history">The history; the night is added to it.</param>
    /// <param name="outcomes">The outcomes of the gating runs since the last night, the oldest first.</param>
    /// <param name="quarantineOutcomes">The outcomes of the job of the quarantined tests, one file for each system.</param>
    /// <param name="today">The day.</param>
    /// <returns>The decision.</returns>
    public static QuarantineDecision Apply(
        IReadOnlyList<QuarantineEntry> list,
        TestHistory history,
        IEnumerable<OutcomeFile> outcomes,
        IReadOnlyList<OutcomeFile> quarantineOutcomes,
        DateOnly today)
    {
        HashSet<TestKey> listed = [.. list.Select(static entry => entry.Key)];
        foreach (TestKey key in listed)
        {
            // From here on the job of the quarantined tests counts. A test that leaves the quarantine starts anew.
            _ = history.Tests.Remove(key);
        }

        foreach (TestKey key in history.Passes.Keys.Where(key => !listed.Contains(key)).ToList())
        {
            _ = history.Passes.Remove(key);
        }

        history.Add(outcomes, listed);

        List<QuarantineEntry> added = [];
        foreach ((TestKey key, RecentOutcomes recent) in history.Tests.ToList())
        {
            int flaky = recent.Outcomes.Count(static letter => letter == 'K');
            if (flaky < FlakyRuns)
            {
                history.Tests[key] = recent with { Proposed = null };
                continue;
            }

            // Until somebody merges the proposal it is made again each night, with the day of the first one.
            DateOnly since = recent.Proposed ?? today;
            history.Tests[key] = recent with { Proposed = since };
            added.Add(new QuarantineEntry(key, since, string.Create(CultureInfo.InvariantCulture, $"flaky in {flaky} of the last {Window} runs")));
        }

        List<QuarantinedTest> quarantined = [];
        foreach (QuarantineEntry entry in list.OrderBy(static entry => entry.Key))
        {
            TestOutcome? tonight = Combine(quarantineOutcomes, entry.Key);
            int passes = tonight switch
            {
                TestOutcome.Passed => history.Passes.GetValueOrDefault(entry.Key) + 1,
                TestOutcome.Failed or TestOutcome.Flaky => 0,
                _ => history.Passes.GetValueOrDefault(entry.Key),
            };
            history.Passes[entry.Key] = passes;
            quarantined.Add(new QuarantinedTest(entry, tonight, passes, today.DayNumber - entry.Since.DayNumber));
        }

        return new QuarantineDecision(added, quarantined);
    }

    // A night counts as passed only when no system failed. "Not run" is the result only when no system has the test.
    private static TestOutcome? Combine(IReadOnlyList<OutcomeFile> files, TestKey key)
    {
        List<TestOutcome> all = [.. files.SelectMany(static file => file.Methods).Where(method => method.Key == key).Select(static method => method.Outcome)];
        return all.Count == 0 ? null
            : all.Any(static outcome => outcome is TestOutcome.Failed or TestOutcome.Flaky) ? TestOutcome.Failed
            : all.Contains(TestOutcome.Passed) ? TestOutcome.Passed
            : all.Contains(TestOutcome.Skipped) ? TestOutcome.Skipped
            : TestOutcome.NotRun;
    }
}

/// <summary>Reads and writes the JSON files of the quarantine.</summary>
internal static class QuarantineJson
{
    /// <summary>Reads a file with a <c>schema</c> property.</summary>
    /// <typeparam name="T">What is read.</typeparam>
    /// <param name="file">The JSON file.</param>
    /// <param name="schema">The schema it has to name.</param>
    /// <param name="read">Reads the root object.</param>
    /// <returns>The value.</returns>
    /// <exception cref="QuarantineFormatException">The file cannot be read or has another form.</exception>
    public static T Read<T>(string file, string schema, Func<JsonElement, T> read)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            return Text(document.RootElement, "schema") == schema ? read(document.RootElement) : throw new QuarantineFormatException($"'{file}' is not of the schema {schema}.");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException or FormatException)
        {
            throw new QuarantineFormatException($"'{file}' cannot be read: {ex.Message}", ex);
        }
    }

    /// <summary>Reads a text property that must be there and not empty.</summary>
    /// <param name="item">The object.</param>
    /// <param name="name">The property.</param>
    /// <returns>The text.</returns>
    public static string Text(JsonElement item, string name)
    {
        string? text = item.GetProperty(name).GetString();
        return string.IsNullOrEmpty(text) ? throw new QuarantineFormatException($"the property '{name}' is empty.") : text;
    }

    /// <summary>Writes one object, indented, with <c>\n</c> line ends.</summary>
    /// <param name="write">Writes the properties.</param>
    /// <returns>The JSON text, with a final line end.</returns>
    public static string Write(Action<Utf8JsonWriter> write)
    {
        using MemoryStream stream = new();
        JsonWriterOptions options = new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (Utf8JsonWriter json = new(stream, options))
        {
            json.WriteStartObject();
            write(json);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}
