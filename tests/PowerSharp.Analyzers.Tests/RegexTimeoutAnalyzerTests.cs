// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using PowerSharp.Testing;

namespace PowerSharp.Analyzers.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-173")]
public sealed class RegexTimeoutAnalyzerTests
{
    private const string Prelude = """
        using System;
        using System.Text.RegularExpressions;
        using System.Threading;

        """;

    // ---- Positive cases -------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("new Regex(pattern)")]
    [DataRow("new Regex(pattern, RegexOptions.IgnoreCase)")]
    [DataRow("new Regex(pattern, RegexOptions.NonBacktracking)")]
    [DataRow("new Regex(\"^[a-z]+$\")")]
    public async Task Constructor_WithoutTimeout_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("_ = " + expression + ";");

        AnalyzerAssert.Reports(diagnostics, "PSR007", expression);
    }

    [TestMethod]
    [DataRow("new Regex(pattern, RegexOptions.None, Regex.InfiniteMatchTimeout)")]
    [DataRow("new Regex(pattern, RegexOptions.None, Timeout.InfiniteTimeSpan)")]
    [DataRow("new Regex(pattern, RegexOptions.NonBacktracking, default)")]
    [DataRow("new Regex(pattern, RegexOptions.None, matchTimeout: Regex.InfiniteMatchTimeout)")]
    public async Task Constructor_WithInfiniteTimeout_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("_ = " + expression + ";");

        AnalyzerAssert.Reports(diagnostics, "PSR007", expression);
    }

    [TestMethod]
    public async Task TargetTypedConstructor_WithoutTimeout_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("Regex created = new(pattern);");

        AnalyzerAssert.Reports(diagnostics, "PSR007", "new(pattern)");
    }

    [TestMethod]
    [DataRow("Regex.IsMatch(input, pattern)")]
    [DataRow("Regex.IsMatch(input, pattern, RegexOptions.IgnoreCase)")]
    [DataRow("Regex.IsMatch(input.AsSpan(), pattern)")]
    [DataRow("Regex.Match(input, pattern)")]
    [DataRow("Regex.Match(input, pattern, RegexOptions.NonBacktracking)")]
    [DataRow("Regex.Matches(input, pattern)")]
    [DataRow("Regex.Replace(input, pattern, \"x\")")]
    [DataRow("Regex.Replace(input, pattern, \"x\", RegexOptions.None)")]
    [DataRow("Regex.Split(input, pattern)")]
    [DataRow("Regex.Count(input, pattern)")]
    [DataRow("Regex.EnumerateMatches(input.AsSpan(), pattern)")]
    public async Task StaticMethod_WithoutTimeout_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("_ = " + expression + ";");

        AnalyzerAssert.Reports(diagnostics, "PSR007", expression);
    }

    [TestMethod]
    [DataRow("Regex.IsMatch(input, pattern, RegexOptions.None, Regex.InfiniteMatchTimeout)")]
    [DataRow("Regex.Replace(input, pattern, \"x\", RegexOptions.None, Timeout.InfiniteTimeSpan)")]
    [DataRow("Regex.Match(input, pattern, RegexOptions.None, matchTimeout: Regex.InfiniteMatchTimeout)")]
    public async Task StaticMethod_WithInfiniteTimeout_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("_ = " + expression + ";");

        AnalyzerAssert.Reports(diagnostics, "PSR007", expression);
    }

    [TestMethod]
    public async Task EachUnsafeUse_IsReportedOnce()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            var first = new Regex(pattern);
            var second = new Regex(pattern, RegexOptions.None, timeout);
            bool matched = Regex.IsMatch(input, pattern) || second.IsMatch(input);
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR007", "new Regex(pattern)", "Regex.IsMatch(input, pattern)");
        Assert.IsNotNull(diagnostics[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow("[GeneratedRegex(\"a+\")]", "GeneratedRegex(\"a+\")")]
    [DataRow("[GeneratedRegex(\"a+\", RegexOptions.IgnoreCase)]", "GeneratedRegex(\"a+\", RegexOptions.IgnoreCase)")]
    [DataRow("[GeneratedRegex(\"a+\", RegexOptions.None, \"en-US\")]", "GeneratedRegex(\"a+\", RegexOptions.None, \"en-US\")")]
    [DataRow("[GeneratedRegex(\"a+\", RegexOptions.None, -1)]", "GeneratedRegex(\"a+\", RegexOptions.None, -1)")]
    [DataRow("[GeneratedRegex(\"a+\", RegexOptions.None, 0)]", "GeneratedRegex(\"a+\", RegexOptions.None, 0)")]
    [DataRow("[System.Text.RegularExpressions.GeneratedRegex(\"a+\")]", "System.Text.RegularExpressions.GeneratedRegex(\"a+\")")]
    public async Task GeneratedRegex_WithoutFiniteTimeout_IsReportedAtTheAttribute(string attribute, string reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await AnalyzerHost.RunAsync<RegexTimeoutAnalyzer>(Prelude + $$"""
            public static partial class Patterns
            {
                {{attribute}}
                public static partial Regex Letters();
            }

            public static partial class Patterns
            {
                public static partial Regex Letters() => new Regex("a+", RegexOptions.None, TimeSpan.FromMilliseconds(200));
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR007", reported);
    }

    [TestMethod]
    public async Task GeneratedRegex_OnAPartialProperty_WithoutTimeout_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await AnalyzerHost.RunAsync<RegexTimeoutAnalyzer>(Prelude + """
            public static partial class Patterns
            {
                [GeneratedRegex("a+")]
                public static partial Regex Letters { get; }
            }

            public static partial class Patterns
            {
                public static partial Regex Letters { get => new Regex("a+", RegexOptions.None, TimeSpan.FromMilliseconds(200)); }
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR007", "GeneratedRegex(\"a+\")");
    }

    // ---- Negative cases -------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("new Regex(pattern, RegexOptions.None, timeout)")]
    [DataRow("new Regex(pattern, RegexOptions.None, TimeSpan.FromMilliseconds(200))")]
    [DataRow("new Regex(pattern, RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(200))")]
    [DataRow("new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1))")]
    [DataRow("new Regex(pattern, RegexOptions.None, matchTimeout: timeout)")]
    [DataRow("new Regex(pattern, RegexOptions.None, new TimeSpan(0, 0, 0, 0, 200))")]
    public async Task Constructor_WithFiniteTimeout_IsAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("_ = " + expression + ";");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("Regex.IsMatch(input, pattern, RegexOptions.None, timeout)")]
    [DataRow("Regex.IsMatch(input, pattern, RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(200))")]
    [DataRow("Regex.Match(input, pattern, RegexOptions.None, timeout)")]
    [DataRow("Regex.Matches(input, pattern, RegexOptions.None, timeout)")]
    [DataRow("Regex.Replace(input, pattern, \"x\", RegexOptions.None, timeout)")]
    [DataRow("Regex.Split(input, pattern, RegexOptions.None, timeout)")]
    [DataRow("Regex.Count(input, pattern, RegexOptions.None, timeout)")]
    public async Task StaticMethod_WithFiniteTimeout_IsAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("_ = " + expression + ";");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("Regex.Escape(input)")]
    [DataRow("Regex.Unescape(input)")]
    [DataRow("regex.IsMatch(input)")]
    [DataRow("regex.Match(input)")]
    [DataRow("regex.Matches(input)")]
    [DataRow("regex.Replace(input, \"x\")")]
    [DataRow("regex.Split(input)")]
    [DataRow("regex.Count(input)")]
    [DataRow("regex.MatchTimeout")]
    [DataRow("Regex.InfiniteMatchTimeout")]
    public async Task InstanceAndHelperMembers_AreAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("_ = " + expression + ";");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("[GeneratedRegex(\"a+\", RegexOptions.None, 200)]")]
    [DataRow("[GeneratedRegex(\"a+\", RegexOptions.NonBacktracking, 200)]")]
    [DataRow("[GeneratedRegex(\"a+\", RegexOptions.None, 200, \"en-US\")]")]
    [DataRow("[GeneratedRegex(\"a+\", matchTimeoutMilliseconds: 50, options: RegexOptions.None)]")]
    public async Task GeneratedRegex_WithFiniteTimeout_IsAccepted(string attribute)
    {
        ImmutableArray<Diagnostic> diagnostics = await AnalyzerHost.RunAsync<RegexTimeoutAnalyzer>(Prelude + $$"""
            public static partial class Patterns
            {
                {{attribute}}
                public static partial Regex Letters();
            }

            public static partial class Patterns
            {
                public static partial Regex Letters() => new Regex("a+", RegexOptions.None, TimeSpan.FromMilliseconds(200));
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task OtherAttributesAndOtherRegexTypes_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await AnalyzerHost.RunAsync<RegexTimeoutAnalyzer>("""
            namespace Other
            {
                public sealed class Regex
                {
                    public Regex(string pattern) { }
                    public static bool IsMatch(string input, string pattern) => false;
                }

                [System.Obsolete("x")]
                public sealed class Sample
                {
                    public void Run(string input, string pattern)
                    {
                        _ = new Regex(pattern);
                        _ = Regex.IsMatch(input, pattern);
                    }
                }
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public void Descriptor_HasIdSeverityCategoryRequirementAndHelpLink()
    {
        AnalyzerAssert.LibraryDescriptorIsComplete(LibraryRules.RegexWithoutTimeout, "PSR007", "NFR-NFR-173");
    }

    [TestMethod]
    public void Analyzer_SupportsOnlyPsr007()
    {
        ImmutableArray<DiagnosticDescriptor> supported = new RegexTimeoutAnalyzer().SupportedDiagnostics;

        Assert.AreEqual(1, supported.Length);
        Assert.AreEqual("PSR007", supported[0].Id);
    }

    /// <summary>Runs the analyzer over a method body that has a pattern, an input, a timeout and a compiled instance at hand.</summary>
    private static Task<ImmutableArray<Diagnostic>> RunAsync(string statements)
    {
        string source = Prelude + """
            public sealed class Sample
            {
                public void Run(string input, string pattern, TimeSpan timeout, Regex regex)
                {
            """ + "        " + statements + """

                }
            }
            """;
        return AnalyzerHost.RunAsync<RegexTimeoutAnalyzer>(source);
    }
}
