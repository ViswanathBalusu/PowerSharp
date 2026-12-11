// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using PowerSharp.Testing;

namespace PowerSharp.Analyzers.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-300")]
[Requirement("TR-CORE-016")]
public sealed class CultureSensitiveFormattingAnalyzerTests
{
    private const string Prelude = """
        using System;
        using System.Globalization;
        using System.Numerics;
        using System.Text;

        public enum Mode { Fast, Slow }

        public static class InvariantFormat
        {
            public static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);
            public static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        }

        """;

    // ---- Positive cases: ToString, TryFormat, Parse, TryParse on numeric types --------------------------------------------

    [TestMethod]
    [DataRow("n.ToString()")]
    [DataRow("big.ToString()")]
    [DataRow("ulong.MaxValue.ToString()")]
    [DataRow("d.ToString()")]
    [DataRow("f.ToString()")]
    [DataRow("m.ToString()")]
    [DataRow("b.ToString()")]
    [DataRow("half.ToString()")]
    [DataRow("bigInteger.ToString()")]
    [DataRow("maybe.ToString()")]
    [DataRow("d.ToString(\"F2\")")]
    [DataRow("n.ToString(\"N0\")")]
    [DataRow("m.ToString(\"0.00\")")]
    [DataRow("n.ToString(\"D2\")")]
    public async Task ToString_OnNumericType_WithoutProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("n.ToString(provider)")]
    [DataRow("n.ToString((IFormatProvider?)null)")]
    [DataRow("d.ToString(CultureInfo.CurrentCulture)")]
    [DataRow("d.ToString(new CultureInfo(\"de-DE\"))")]
    [DataRow("d.ToString(CultureInfo.GetCultureInfo(\"tr-TR\"))")]
    [DataRow("d.ToString(\"F2\", provider)")]
    [DataRow("d.ToString(\"F2\", null)")]
    [DataRow("d.ToString(\"F2\", CultureInfo.CurrentUICulture)")]
    [DataRow("d.ToString(\"F2\", CultureInfo.CurrentCulture.NumberFormat)")]
    [DataRow("d.ToString(NumberFormatInfo.CurrentInfo)")]
    public async Task ToString_OnNumericType_WithAnotherProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("int.Parse(s)")]
    [DataRow("int.Parse(s, NumberStyles.Integer)")]
    [DataRow("long.Parse(s)")]
    [DataRow("double.Parse(s)")]
    [DataRow("double.Parse(s, NumberStyles.Float)")]
    [DataRow("decimal.Parse(s)")]
    [DataRow("float.Parse(s)")]
    [DataRow("BigInteger.Parse(s)")]
    [DataRow("int.Parse(s, provider)")]
    [DataRow("int.Parse(s, CultureInfo.CurrentCulture)")]
    [DataRow("double.Parse(s, NumberStyles.Float, provider)")]
    [DataRow("int.Parse(chars)")]
    [DataRow("double.Parse(chars, NumberStyles.Float, null)")]
    public async Task Parse_OnNumericType_WithoutInvariantProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("int.TryParse(s, out _)")]
    [DataRow("double.TryParse(s, out _)")]
    [DataRow("decimal.TryParse(s, out _)")]
    [DataRow("double.TryParse(chars, out _)")]
    [DataRow("double.TryParse(s, NumberStyles.Float, null, out _)")]
    [DataRow("double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out _)")]
    [DataRow("int.TryParse(s, provider, out _)")]
    [DataRow("long.TryParse(s, NumberStyles.Integer, provider, out _)")]
    public async Task TryParse_OnNumericType_WithoutInvariantProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("n.TryFormat(chars, out _)")]
    [DataRow("d.TryFormat(chars, out _, \"F2\")")]
    [DataRow("d.TryFormat(chars, out _, \"F2\", provider)")]
    [DataRow("d.TryFormat(chars, out _, default, null)")]
    public async Task TryFormat_OnNumericType_WithoutInvariantProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    public async Task GenericNumericCode_WithoutInvariantProvider_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("true", extra: """
            public static class GenericNumbers
            {
                public static string Show<T>(T value) where T : INumber<T> => value.ToString();
                public static T Read<T>(string text) where T : INumber<T> => T.Parse(text, null);
                public static T ReadStyles<T>(string text) where T : INumber<T> => T.Parse(text, NumberStyles.Float, CultureInfo.CurrentCulture);
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR006", "value.ToString()", "T.Parse(text, null)", "T.Parse(text, NumberStyles.Float, CultureInfo.CurrentCulture)");
    }

    // ---- Positive cases: string.Format, AppendFormat, Convert -----------------------------------------------------------------

    [TestMethod]
    [DataRow("string.Format(\"{0}\", n)")]
    [DataRow("string.Format(\"{0} {1}\", s, d)")]
    [DataRow("string.Format(\"{0} {1} {2}\", s, s, big)")]
    [DataRow("string.Format(\"{0} {1} {2} {3}\", s, s, s, f)")]
    [DataRow("string.Format(\"{0:F2}\", d)")]
    [DataRow("string.Format(\"{0}\", maybe)")]
    [DataRow("string.Format(\"{0}\", new object[] { s, n })")]
    [DataRow("string.Format(null, \"{0}\", n)")]
    [DataRow("string.Format(provider, \"{0}\", n)")]
    [DataRow("string.Format(CultureInfo.CurrentCulture, \"{0}\", d)")]
    public async Task StringFormat_WithNumericArgument_WithoutInvariantProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("sb.AppendFormat(\"{0}\", n)")]
    [DataRow("sb.AppendFormat(provider, \"{0}\", d)")]
    [DataRow("sb.AppendFormat(\"{0} {1}\", s, d)")]
    public async Task AppendFormat_WithNumericArgument_WithoutInvariantProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("Convert.ToString(n)")]
    [DataRow("Convert.ToString(d)")]
    [DataRow("Convert.ToString(m)")]
    [DataRow("Convert.ToString(big)")]
    [DataRow("Convert.ToString((object)n)")]
    [DataRow("Convert.ToString(n, provider)")]
    [DataRow("Convert.ToString(d, CultureInfo.CurrentCulture)")]
    [DataRow("Convert.ToString((object)d, null)")]
    public async Task ConvertToString_OfNumber_WithoutInvariantProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("Convert.ToInt32(s)")]
    [DataRow("Convert.ToInt64(s)")]
    [DataRow("Convert.ToDouble(s)")]
    [DataRow("Convert.ToDecimal(s)")]
    [DataRow("Convert.ToSingle(s)")]
    [DataRow("Convert.ToByte(s)")]
    [DataRow("Convert.ToDouble(s, provider)")]
    [DataRow("Convert.ToInt32(s, CultureInfo.CurrentCulture)")]
    public async Task ConvertToNumber_FromString_WithoutInvariantProvider_IsReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    // ---- Positive cases: interpolated strings ---------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("$\"{n}\"", "{n}")]
    [DataRow("$\"width {d}\"", "{d}")]
    [DataRow("$\"{d:F2}\"", "{d:F2}")]
    [DataRow("$\"{n:N0}\"", "{n:N0}")]
    [DataRow("$\"{d,10:F2}\"", "{d,10:F2}")]
    [DataRow("$\"{maybe}\"", "{maybe}")]
    [DataRow("$\"{big}\"", "{big}")]
    [DataRow("$\"{n + 1}\"", "{n + 1}")]
    [DataRow("$\"{(object)n}\"", "{(object)n}")]
    [DataRow("$\"{f:X2}\"", "{f:X2}")]
    public async Task InterpolatedString_WithNumericHole_IsReportedAtTheHole(string expression, string reported)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", reported);
    }

    [TestMethod]
    public async Task InterpolatedString_WithSeveralNumericHoles_ReportsEachHole()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("$\"{s}: {n} x {d} ({mode})\"");

        AnalyzerAssert.Reports(diagnostics, "PSR006", "{n}", "{d}");
    }

    [TestMethod]
    public async Task InterpolatedString_PassedToACallWithAnotherProvider_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("string.Create(provider, $\"{n}\")");

        AnalyzerAssert.Reports(diagnostics, "PSR006", "{n}");
    }

    // ---- Negative cases ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("n.ToString(CultureInfo.InvariantCulture)")]
    [DataRow("d.ToString(\"F2\", CultureInfo.InvariantCulture)")]
    [DataRow("d.ToString(\"R\", NumberFormatInfo.InvariantInfo)")]
    [DataRow("d.ToString(CultureInfo.InvariantCulture.NumberFormat)")]
    [DataRow("big.ToString(CultureInfo.InvariantCulture)")]
    [DataRow("bigInteger.ToString(\"R\", CultureInfo.InvariantCulture)")]
    [DataRow("maybe.GetValueOrDefault().ToString(CultureInfo.InvariantCulture)")]
    [DataRow("half.ToString(CultureInfo.InvariantCulture)")]
    [DataRow("int.Parse(s, CultureInfo.InvariantCulture)")]
    [DataRow("int.Parse(s, NumberStyles.Integer, CultureInfo.InvariantCulture)")]
    [DataRow("double.Parse(s, NumberFormatInfo.InvariantInfo)")]
    [DataRow("double.Parse(chars, NumberStyles.Float, CultureInfo.InvariantCulture)")]
    [DataRow("int.TryParse(s, CultureInfo.InvariantCulture, out _)")]
    [DataRow("double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _)")]
    [DataRow("decimal.TryParse(chars, NumberStyles.Number, NumberFormatInfo.InvariantInfo, out _)")]
    [DataRow("n.TryFormat(chars, out _, default, CultureInfo.InvariantCulture)")]
    [DataRow("d.TryFormat(chars, out _, \"R\", CultureInfo.InvariantCulture)")]
    public async Task NumericCalls_WithInvariantProvider_AreAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("b.ToString(\"X2\")")]
    [DataRow("n.ToString(\"x\")")]
    [DataRow("n.ToString(\"X8\")")]
    [DataRow("n.TryFormat(chars, out _, \"X4\")")]
    [DataRow("$\"{b:X2}\"")]
    [DataRow("$\"{n:x8}\"")]
    public async Task HexadecimalFormatsOfIntegers_AreAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("d.ToString(\"X\")")]
    [DataRow("n.ToString(\"X2Y\")")]
    [DataRow("n.ToString(format)")]
    public async Task HexadecimalFormat_ThatIsNotAnIntegerLiteralFormat_IsStillReported(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.Reports(diagnostics, "PSR006", expression);
    }

    [TestMethod]
    [DataRow("s.ToString()")]
    [DataRow("c.ToString()")]
    [DataRow("flag.ToString()")]
    [DataRow("mode.ToString()")]
    [DataRow("guid.ToString()")]
    [DataRow("guid.ToString(\"N\")")]
    [DataRow("sb.ToString()")]
    [DataRow("obj.ToString()")]
    [DataRow("obj?.ToString()")]
    [DataRow("bool.Parse(s)")]
    [DataRow("bool.TryParse(s, out _)")]
    [DataRow("Guid.Parse(s)")]
    [DataRow("Guid.TryParse(s, out _)")]
    [DataRow("Enum.Parse<Mode>(s)")]
    [DataRow("Enum.TryParse<Mode>(s, out _)")]
    [DataRow("Version.Parse(s)")]
    [DataRow("char.ToUpperInvariant(c)")]
    public async Task NonNumericTypes_AreAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("InvariantFormat.Format(n)")]
    [DataRow("InvariantFormat.Format(d)")]
    [DataRow("InvariantFormat.Format(n) + InvariantFormat.Format(d)")]
    [DataRow("s + c + flag")]
    [DataRow("string.Concat(s, s)")]
    [DataRow("string.Join(\",\", s, s)")]
    public async Task InvariantFormatAndPlainStringWork_AreAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("string.Format(\"{0}\", s)")]
    [DataRow("string.Format(\"{0} {1}\", s, c)")]
    [DataRow("string.Format(\"{0} {1}\", flag, mode)")]
    [DataRow("string.Format(\"{0}\", new object[] { s, guid })")]
    [DataRow("string.Format(CultureInfo.InvariantCulture, \"{0}\", n)")]
    [DataRow("string.Format(CultureInfo.InvariantCulture, \"{0} {1}\", s, d)")]
    [DataRow("string.Format(NumberFormatInfo.InvariantInfo, \"{0:F2}\", d)")]
    [DataRow("sb.AppendFormat(\"{0}\", s)")]
    [DataRow("sb.AppendFormat(CultureInfo.InvariantCulture, \"{0}\", n)")]
    public async Task FormatCalls_WithoutNumbersOrWithInvariantProvider_AreAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("Convert.ToString(n, CultureInfo.InvariantCulture)")]
    [DataRow("Convert.ToString(d, CultureInfo.InvariantCulture)")]
    [DataRow("Convert.ToString((object)d, CultureInfo.InvariantCulture)")]
    [DataRow("Convert.ToString(n, 16)")]
    [DataRow("Convert.ToString(b, 2)")]
    [DataRow("Convert.ToString(flag)")]
    [DataRow("Convert.ToString(c)")]
    [DataRow("Convert.ToString(s)")]
    [DataRow("Convert.ToString(guid)")]
    [DataRow("Convert.ToString(obj)")]
    [DataRow("Convert.ToInt32(s, 16)")]
    [DataRow("Convert.ToInt32(s, CultureInfo.InvariantCulture)")]
    [DataRow("Convert.ToDouble(s, NumberFormatInfo.InvariantInfo)")]
    [DataRow("Convert.ToBoolean(s)")]
    [DataRow("Convert.ToChar(s)")]
    [DataRow("Convert.ToInt32(d)")]
    [DataRow("Convert.ToHexString(bytes)")]
    [DataRow("Convert.ToBase64String(bytes)")]
    public async Task ConvertCalls_ThatAreCultureIndependent_AreAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("$\"{s}\"")]
    [DataRow("$\"{s}-{c}-{flag}-{mode}\"")]
    [DataRow("$\"{guid}\"")]
    [DataRow("$\"{obj}\"")]
    [DataRow("$\"{InvariantFormat.Format(n)}\"")]
    [DataRow("$\"{n.ToString(CultureInfo.InvariantCulture)}\"")]
    [DataRow("$\"{d.ToString(\"F2\", CultureInfo.InvariantCulture)} pt\"")]
    [DataRow("$\"literal only\"")]
    public async Task InterpolatedString_WithoutNumericHoles_IsAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("string.Create(CultureInfo.InvariantCulture, $\"{n}\")")]
    [DataRow("string.Create(CultureInfo.InvariantCulture, $\"{d:F2} and {n}\")")]
    [DataRow("FormattableString.Invariant($\"{n}\")")]
    [DataRow("FormattableString.Invariant($\"{d:R}\").Length")]
    public async Task InterpolatedString_FormattedWithAnInvariantProvider_IsAccepted(string expression)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync(expression);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task InterpolatedString_ConvertedToFormattableString_IsAcceptedBecauseTheConsumerChoosesTheCulture()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("true", extra: """
            public static class Messages
            {
                public static FormattableString Describe(int n) => $"{n} items";
                public static void Log(FormattableString message) { }
                public static void Run(int n, double d) { Log($"{n} and {d}"); IFormattable f = $"{n}"; }
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task InvariantGenericNumericCode_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("true", extra: """
            public static class GenericNumbers
            {
                public static string Show<T>(T value) where T : INumber<T> => value.ToString(null, CultureInfo.InvariantCulture);
                public static T Read<T>(string text) where T : INumber<T> => T.Parse(text, CultureInfo.InvariantCulture);
                public static string Describe<T>(T value) where T : class => value.ToString() ?? "";
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task InvariantFormatHelper_ThatWrapsTheInvariantCulture_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("true", extra: """
            public static class Writer
            {
                public static string Write(int count, double width) => InvariantFormat.Format(count) + "," + InvariantFormat.Format(width);
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public void Descriptor_HasIdSeverityCategoryRequirementAndHelpLink()
    {
        AnalyzerAssert.LibraryDescriptorIsComplete(LibraryRules.CultureSensitiveFormatting, "PSR006", "FR-CORE-300");
    }

    [TestMethod]
    public void Analyzer_SupportsOnlyPsr006()
    {
        ImmutableArray<DiagnosticDescriptor> supported = new CultureSensitiveFormattingAnalyzer().SupportedDiagnostics;

        Assert.AreEqual(1, supported.Length);
        Assert.AreEqual("PSR006", supported[0].Id);
    }

    /// <summary>Runs the analyzer over a method that evaluates <paramref name="expression"/> and has one local of every shape the cases need.</summary>
    private static Task<ImmutableArray<Diagnostic>> RunAsync(string expression, string extra = "")
    {
        string source = Prelude + """
            public sealed class Sample
            {
                public void Run(
                    int n, long l, double d, float f, decimal m, byte b, int? maybe, Half half, BigInteger bigInteger, long big,
                    string s, char c, bool flag, Mode mode, Guid guid, object? obj, string format, byte[] bytes,
                    IFormatProvider provider, StringBuilder sb, Span<char> chars)
                {
            """ + "        _ = " + expression + ";" + """

                }
            }

            """ + extra;
        return AnalyzerHost.RunAsync<CultureSensitiveFormattingAnalyzer>(source);
    }
}
