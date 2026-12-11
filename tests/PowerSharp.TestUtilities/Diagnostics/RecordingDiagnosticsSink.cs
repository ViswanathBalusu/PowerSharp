// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Testing.Diagnostics;

/// <summary>
/// An <see cref="IDiagnosticsSink"/> for tests (FR-TST-020, FR-TST-022): it records every diagnostic it receives, in report
/// order, and asserts exact codes, counts, severities, locations and arguments. A failed assertion lists everything that was
/// recorded, so the test report shows what the code under test raised instead of only what the test expected.
/// </summary>
/// <remarks>
/// <para>
/// Codes are written as text (<c>"PS0411"</c>, <c>"PSA3801"</c>); a text that is not a code is an
/// <see cref="ArgumentException"/>, so a typo in a test cannot pass as "no such diagnostic". Counts are numbers of delivered
/// diagnostics; a summary diagnostic that stands for many occurrences counts once, and <see cref="Diagnostic.Occurrences"/>
/// carries the rest.
/// </para>
/// <para>
/// Strict mode (<see cref="Strict"/>, <see cref="StrictDiagnosticsScope"/>) fails the test at the end of the scope when a
/// warning or error was raised that the test did not allow. The sink is thread-safe: diagnostics that several threads report
/// are recorded one at a time.
/// </para>
/// </remarks>
public sealed class RecordingDiagnosticsSink : IDiagnosticsSink
{
    private const int MaxListedDiagnostics = 50;

    private readonly object _gate = new();
    private readonly List<Diagnostic> _recorded = [];
    private readonly DiagnosticAction _response;

    /// <summary>Initializes a sink that records and answers <see cref="DiagnosticAction.Continue"/>.</summary>
    public RecordingDiagnosticsSink()
        : this(DiagnosticAction.Continue)
    {
    }

    /// <summary>Initializes a sink that records and answers every diagnostic with the given action, for tests of the abort path.</summary>
    /// <param name="response">The action that <see cref="Report"/> returns.</param>
    public RecordingDiagnosticsSink(DiagnosticAction response)
    {
        _response = response;
    }

    /// <summary>Gets the lowest severity for which <see cref="IsEnabled"/> answers <see langword="true"/>. A report below it is still recorded.</summary>
    public DiagnosticSeverity MinimumSeverity { get; init; } = DiagnosticSeverity.Info;

    /// <summary>Gets the number of recorded diagnostics.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _recorded.Count;
            }
        }
    }

    /// <summary>Gets a snapshot of the recorded diagnostics in report order.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics
    {
        get
        {
            lock (_gate)
            {
                return _recorded.ToArray();
            }
        }
    }

    /// <summary>Gets the codes of the recorded diagnostics in report order, for example <c>["PS0411", "PS0411", "PS0501"]</c>.</summary>
    public IReadOnlyList<string> Codes
    {
        get
        {
            lock (_gate)
            {
                return [.. _recorded.Select(d => d.Code.Value)];
            }
        }
    }

    /// <inheritdoc/>
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        lock (_gate)
        {
            _recorded.Add(diagnostic);
        }

        return _response;
    }

    /// <inheritdoc/>
    public bool IsEnabled(DiagnosticSeverity severity)
    {
        return severity >= MinimumSeverity;
    }

    /// <summary>Forgets everything recorded so far.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _recorded.Clear();
        }
    }

    /// <summary>Starts strict mode on this sink: the returned scope fails the test when it ends if warnings or errors were recorded after this call that the test did not allow.</summary>
    /// <param name="failAtOrAbove">The lowest severity that counts as unexpected; the default is <see cref="DiagnosticSeverity.Warning"/>.</param>
    /// <param name="allowedCodes">Codes that the test expects and that never count as unexpected.</param>
    /// <returns>The scope; dispose it (<see langword="using"/>) at the end of the test body.</returns>
    public StrictDiagnosticsScope Strict(DiagnosticSeverity failAtOrAbove = DiagnosticSeverity.Warning, params string[] allowedCodes)
    {
        return new StrictDiagnosticsScope(this, failAtOrAbove, allowedCodes);
    }

    /// <summary>Gets the recorded diagnostics with a code, in report order.</summary>
    /// <param name="code">The code, for example <c>"PS0411"</c>.</param>
    /// <returns>The diagnostics; empty when there is none.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not a diagnostic code.</exception>
    public IReadOnlyList<Diagnostic> With(string code)
    {
        DiagnosticCode parsed = RequireCode(code);
        return [.. Diagnostics.Where(d => d.Code == parsed)];
    }

    /// <summary>Gets the recorded diagnostics of at least a severity, in report order.</summary>
    /// <param name="severity">The lowest severity to include.</param>
    /// <returns>The diagnostics; empty when there is none.</returns>
    public IReadOnlyList<Diagnostic> AtOrAbove(DiagnosticSeverity severity)
    {
        return [.. Diagnostics.Where(d => d.Severity >= severity)];
    }

    /// <summary>Gets the one recorded diagnostic with a code and fails the test when there are none or several.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The diagnostic.</returns>
    public Diagnostic Only(string code)
    {
        IReadOnlyList<Diagnostic> found = With(code);
        if (found.Count != 1)
        {
            Fail("Expected exactly one " + code + " but found " + Number(found.Count) + ".");
        }

        return found[0];
    }

    /// <summary>Fails the test unless the recorded codes are exactly these, in this order. Without arguments it asserts that nothing was recorded.</summary>
    /// <param name="expected">The codes in report order.</param>
    public void AssertCodes(params string[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        string[] want = [.. expected.Select(c => RequireCode(c).Value)];
        IReadOnlyList<Diagnostic> actual = Diagnostics;
        if (!actual.Select(d => d.Code.Value).SequenceEqual(want, StringComparer.Ordinal))
        {
            Fail("Expected the codes [" + string.Join(", ", want) + "] in this order.", actual);
        }
    }

    /// <summary>Fails the test unless the recorded codes are exactly these, each as often as listed, in any order.</summary>
    /// <param name="expected">The codes; a code that was reported twice is listed twice.</param>
    public void AssertCodesInAnyOrder(params string[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        string[] want = [.. expected.Select(c => RequireCode(c).Value).Order(StringComparer.Ordinal)];
        IReadOnlyList<Diagnostic> actual = Diagnostics;
        if (!actual.Select(d => d.Code.Value).Order(StringComparer.Ordinal).SequenceEqual(want, StringComparer.Ordinal))
        {
            Fail("Expected the codes [" + string.Join(", ", want) + "] in any order.", actual);
        }
    }

    /// <summary>Fails the test unless exactly this many diagnostics were recorded.</summary>
    /// <param name="expected">The number of diagnostics.</param>
    public void AssertCount(int expected)
    {
        IReadOnlyList<Diagnostic> actual = Diagnostics;
        if (actual.Count != expected)
        {
            Fail("Expected " + Number(expected) + " diagnostics.", actual);
        }
    }

    /// <summary>Fails the test unless exactly this many diagnostics with the code were recorded.</summary>
    /// <param name="code">The code.</param>
    /// <param name="expected">The number of diagnostics with that code.</param>
    public void AssertCount(string code, int expected)
    {
        int actual = With(code).Count;
        if (actual != expected)
        {
            Fail("Expected " + Number(expected) + " of " + code + " but found " + Number(actual) + ".", Diagnostics);
        }
    }

    /// <summary>Fails the test unless exactly this many diagnostics of the severity were recorded.</summary>
    /// <param name="severity">The exact severity.</param>
    /// <param name="expected">The number of diagnostics with that severity.</param>
    public void AssertCount(DiagnosticSeverity severity, int expected)
    {
        IReadOnlyList<Diagnostic> all = Diagnostics;
        int actual = all.Count(d => d.Severity == severity);
        if (actual != expected)
        {
            Fail("Expected " + Number(expected) + " diagnostics of severity " + Name(severity) + " but found " + Number(actual) + ".", all);
        }
    }

    /// <summary>Fails the test when anything was recorded.</summary>
    public void AssertNone()
    {
        IReadOnlyList<Diagnostic> actual = Diagnostics;
        if (actual.Count > 0)
        {
            Fail("Expected no diagnostics.", actual);
        }
    }

    /// <summary>Fails the test when a diagnostic of this severity or a higher one was recorded. <c>AssertNone(DiagnosticSeverity.Warning)</c> allows information only.</summary>
    /// <param name="severity">The lowest severity that must not occur.</param>
    public void AssertNone(DiagnosticSeverity severity)
    {
        IReadOnlyList<Diagnostic> all = Diagnostics;
        if (all.Any(d => d.Severity >= severity))
        {
            Fail("Expected no diagnostics of severity " + Name(severity) + " or higher.", all);
        }
    }

    /// <summary>Fails the test when a diagnostic with the code was recorded.</summary>
    /// <param name="code">The code that must not occur.</param>
    public void AssertNone(string code)
    {
        if (With(code).Count > 0)
        {
            Fail("Expected no " + code + ".", Diagnostics);
        }
    }

    /// <summary>Fails the test unless at least one diagnostic with the code was recorded and every one of them has the severity.</summary>
    /// <param name="code">The code.</param>
    /// <param name="expected">The exact severity.</param>
    public void AssertSeverity(string code, DiagnosticSeverity expected)
    {
        IReadOnlyList<Diagnostic> found = With(code);
        if (found.Count == 0 || found.Any(d => d.Severity != expected))
        {
            Fail("Expected every " + code + " to have the severity " + Name(expected) + " and at least one to exist.", Diagnostics);
        }
    }

    /// <summary>Fails the test unless exactly one diagnostic with the code was recorded and its location is exactly the expected one.</summary>
    /// <param name="code">The code.</param>
    /// <param name="expected">The location, or <see langword="null"/> for a diagnostic without a location.</param>
    public void AssertLocation(string code, DiagnosticLocation? expected)
    {
        Diagnostic diagnostic = Only(code);
        if (!Equals(diagnostic.Location, expected))
        {
            Fail("Expected " + code + " at " + DescribeLocation(expected) + " but it is at " + DescribeLocation(diagnostic.Location) + ".", Diagnostics);
        }
    }

    /// <summary>Fails the test unless the diagnostics with the code have exactly these locations, in report order.</summary>
    /// <param name="code">The code.</param>
    /// <param name="expected">One location per expected diagnostic; <see langword="null"/> stands for no location.</param>
    public void AssertLocations(string code, params DiagnosticLocation?[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        DiagnosticLocation?[] actual = [.. With(code).Select(d => d.Location)];
        if (!actual.SequenceEqual(expected))
        {
            Fail("Expected " + code + " at [" + string.Join("; ", expected.Select(DescribeLocation)) + "] but found [" + string.Join("; ", actual.Select(DescribeLocation)) + "].", Diagnostics);
        }
    }

    /// <summary>Fails the test unless at least one diagnostic with the code was recorded and each of them is located in the package part.</summary>
    /// <param name="code">The code.</param>
    /// <param name="partName">The part name, for example <c>"/ppt/slides/slide1.xml"</c>.</param>
    public void AssertPart(string code, string partName)
    {
        IReadOnlyList<Diagnostic> found = With(code);
        if (found.Count == 0 || found.Any(d => !string.Equals(d.Location?.PartName, partName, StringComparison.Ordinal)))
        {
            Fail("Expected every " + code + " to be in the part " + partName + " and at least one to exist.", Diagnostics);
        }
    }

    /// <summary>Fails the test unless exactly one diagnostic with the code was recorded and it carries the template argument with this value.</summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The placeholder name, for example <c>"count"</c>.</param>
    /// <param name="expected">The invariant text of the value.</param>
    public void AssertArgument(string code, string name, string expected)
    {
        Diagnostic diagnostic = Only(code);
        string? actual = diagnostic.Arguments.Where(a => string.Equals(a.Key, name, StringComparison.Ordinal)).Select(a => a.Value).FirstOrDefault();
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            Fail("Expected the argument " + name + " of " + code + " to be \"" + expected + "\" but it is " + (actual is null ? "missing" : "\"" + actual + "\"") + ".", Diagnostics);
        }
    }

    /// <summary>Parses a code of a test and rejects text that is not one.</summary>
    /// <param name="code">The text.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not a diagnostic code.</exception>
    internal static DiagnosticCode RequireCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return DiagnosticCode.TryParse(code, out DiagnosticCode parsed)
            ? parsed
            : throw new ArgumentException("'" + code + "' is not a diagnostic code (PS, PSA or PSL and four digits).", nameof(code));
    }

    /// <summary>Describes diagnostics one per line, for failure messages.</summary>
    /// <param name="diagnostics">The diagnostics.</param>
    /// <returns>The lines, limited to the first fifty.</returns>
    internal static string Describe(IReadOnlyList<Diagnostic> diagnostics)
    {
        if (diagnostics.Count == 0)
        {
            return "  (none)";
        }

        var builder = new StringBuilder();
        for (int i = 0; i < diagnostics.Count && i < MaxListedDiagnostics; i++)
        {
            Diagnostic d = diagnostics[i];
            builder.Append("  ").Append(d.Code.Value).Append(' ').Append(Name(d.Severity));
            if (d.Location is not null)
            {
                builder.Append(" at ").Append(DescribeLocation(d.Location));
            }

            if (d.Occurrences > 1)
            {
                builder.Append(" (x").Append(Number(d.Occurrences)).Append(')');
            }

            builder.Append(": ").Append(d.Message).Append('\n');
        }

        if (diagnostics.Count > MaxListedDiagnostics)
        {
            builder.Append("  ... and ").Append(Number(diagnostics.Count - MaxListedDiagnostics)).Append(" more\n");
        }

        return builder.ToString().TrimEnd('\n');
    }

    internal static string Name(DiagnosticSeverity severity)
    {
        return severity switch
        {
            DiagnosticSeverity.Info => "info",
            DiagnosticSeverity.Warning => "warning",
            DiagnosticSeverity.Error => "error",
            _ => "severity-" + Number((int)severity),
        };
    }

    internal static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    internal static void Fail(string message, IReadOnlyList<Diagnostic> recorded)
    {
        Assert.Fail(message + "\nRecorded diagnostics (" + Number(recorded.Count) + "):\n" + Describe(recorded));
    }

    private static void Fail(string message)
    {
        Assert.Fail(message);
    }

    private static string DescribeLocation(DiagnosticLocation? location)
    {
        if (location is null)
        {
            return "(no location)";
        }

        var parts = new List<string>();
        AddIfNotNull(parts, "part", location.PartName);
        AddIfNotNull(parts, "line", location.Line);
        AddIfNotNull(parts, "column", location.Column);
        AddIfNotNull(parts, "offset", location.ByteOffset);
        AddIfNotNull(parts, "xpath", location.XmlPath);
        AddIfNotNull(parts, "record", location.RecordPath);
        AddIfNotNull(parts, "slide", location.SlideIndex);
        AddIfNotNull(parts, "page", location.PageIndex);
        return parts.Count == 0 ? "(empty location)" : string.Join(' ', parts);
    }

    private static void AddIfNotNull(List<string> parts, string name, object? value)
    {
        if (value is not null)
        {
            parts.Add(name + "=" + Convert.ToString(value, CultureInfo.InvariantCulture));
        }
    }
}
