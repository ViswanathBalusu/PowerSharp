using System.Globalization;
using System.Text.Json;
using PowerSharp.Binding.Expressions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Binding;

/// <summary>Tests of the formatting filters (T40.06.03, FR-ENH-046).</summary>
[TestClass]
public sealed class BindingFilterTests
{
    private static readonly CultureInfo s_invariant = CultureInfo.InvariantCulture;

    private static readonly string[] s_allFilterNames = ["number", "percent", "currency", "date", "upper", "lower", "truncate"];

    private static readonly string[] s_nullFilterChains = ["number", "percent", "currency(\"USD\")", "date", "upper", "lower", "truncate(2)", "number | upper | truncate(1)"];

    // ---- number ----

    [TestMethod]
    public void Number_WithoutFormat_UsesInvariantDigitsAndCultureSeparators()
    {
        Assert.AreEqual("1234.5", Eval("n | number", """{ "n": 1234.5 }"""));
        Assert.AreEqual("42", Eval("n | number", """{ "n": 42 }"""));
        Assert.AreEqual("-0.5", Eval("n | number", """{ "n": -0.5 }"""));
        Assert.AreEqual("0", Eval("n | number", """{ "n": -0.0 }"""));

        // The scale of the JSON text is not part of the value.
        Assert.AreEqual("1.5", Eval("n | number", """{ "n": 1.50 }"""));
        Assert.AreEqual("1E300", Eval("n | number", """{ "n": 1e300 }"""));

        CultureInfo german = SyntheticGerman();
        Assert.AreEqual("1234,5", Eval("n | number", """{ "n": 1234.5 }""", german));
        Assert.AreEqual("-0,5", Eval("n | number", """{ "n": -0.5 }""", german));
        Assert.AreEqual("1E300", Eval("n | number", """{ "n": 1e300 }""", german));
    }

    [TestMethod]
    public void Number_WithFormat_UsesTheFormatAndTheCulture()
    {
        Assert.AreEqual("1,234.57", Eval("""n | number("N2")""", """{ "n": 1234.567 }"""));
        Assert.AreEqual("1234.57", Eval("""n | number("0.00")""", """{ "n": 1234.567 }"""));
        Assert.AreEqual("1,234,567", Eval("""n | number("#,##0")""", """{ "n": 1234567 }"""));
        Assert.AreEqual("007", Eval("""n | number("000")""", """{ "n": 7 }"""));
        Assert.AreEqual("2.3", Eval("""n | number("0.0")""", """{ "n": 2.26 }"""));
        Assert.AreEqual("1.50E+003", Eval("""n | number("0.00E+000")""", """{ "n": 1500 }"""));
        Assert.AreEqual("1,500.00", Eval("""n | number('N2')""", """{ "n": 1500 }"""));

        CultureInfo german = SyntheticGerman();
        Assert.AreEqual("1.234,57", Eval("""n | number("N2")""", """{ "n": 1234.567 }""", german));
        Assert.AreEqual("1234,57", Eval("""n | number("0.00")""", """{ "n": 1234.567 }""", german));
        Assert.AreEqual("1.234.567", Eval("""n | number("#,##0")""", """{ "n": 1234567 }""", german));
    }

    [TestMethod]
    public void Number_OfDoubleOutsideDecimalRange_FormatsAsDouble()
    {
        Assert.AreEqual("1.00E+300", Eval("""n | number("0.00E+000")""", """{ "n": 1e300 }"""));
        Assert.AreEqual("1,000", Eval("""n | number("N0")""", """{ "n": 1000.4e0 }"""));
    }

    [TestMethod]
    public void Number_OfNumericString_ParsesInvariantJsonForm()
    {
        Assert.AreEqual("12.5", Eval("s | number", """{ "s": "12.50" }"""));
        Assert.AreEqual("-3", Eval("s | number", """{ "s": "-3" }"""));
        Assert.AreEqual("1,200.00", Eval("""s | number("N2")""", """{ "s": "1.2e3" }"""));

        foreach (string text in new[] { "abc", "", " 12", "12 ", "1,5", "1 000", "+", "NaN", "Infinity", "0x10" })
        {
            string expression = "s | number";
            BindingFilterException error = Assert.Throws<BindingFilterException>(() => Eval(expression, "{ \"s\": " + JsonSerializer.Serialize(text) + " }"), text);
            Assert.AreEqual("number", error.FilterName, text);
            Assert.AreEqual(expression.IndexOf("number", StringComparison.Ordinal) + 2, error.Offset, text);
        }
    }

    [TestMethod]
    public void Number_OfLoopIndex_Formats()
    {
        using var document = JsonDocument.Parse("""{ "items": [ "a", "b", "c", "d" ] }""");
        BindingScope item = BindingScope.CreateRoot(document.RootElement).CreateItemScope(document.RootElement.GetProperty("items")[3], 3, 4);

        Assert.AreEqual("03", Evaluate("""@index | number("00")""", item));
        Assert.AreEqual("3", Evaluate("@index | number", item));
        Assert.AreEqual("true", Evaluate("@last", item));
        Assert.AreEqual("FALSE", Evaluate("@first | upper", item));
    }

    [TestMethod]
    public void Number_Arguments_AreChecked()
    {
        AssertError("""n | number(3)""", "number", 11, """{ "n": 1 }""");
        AssertError("""n | number("")""", "number", 11, """{ "n": 1 }""");
        AssertError("""n | number("N100")""", "number", 11, """{ "n": 1 }""");
        AssertError("""n | number("N1", "N2")""", "number", 4, """{ "n": 1 }""");
        AssertError("""n | number(1, 2)""", "number", 4, """{ "n": 1 }""");

        // A format that .NET rejects for numbers is reported at the argument.
        AssertError("""n | number("x")""", "number", 11, """{ "n": 1 }""");
        AssertError("""n | number("x")""", "number", 11, """{ "n": 1e300 }""");

        string longFormat = new('0', BindingFilters.MaxFormatLength + 1);
        AssertError("n | number(\"" + longFormat + "\")", "number", 11, """{ "n": 1 }""");
        Assert.AreEqual(new string('0', BindingFilters.MaxFormatLength), Eval("n | number(\"" + new string('0', BindingFilters.MaxFormatLength) + "\")", """{ "n": 0 }"""));
        Assert.AreEqual("1.00", Eval("""n | number("F99")""", """{ "n": 1 }""")![..4]);
    }

    [TestMethod]
    public void Number_OfOtherTypes_IsAnError()
    {
        AssertError("""n | number""", "number", 4, """{ "n": true }""");
        AssertError("""n | percent""", "percent", 4, """{ "n": false }""");
        AssertError("""n | currency("USD")""", "currency", 4, """{ "n": true }""");
    }

    // ---- percent ----

    [TestMethod]
    public void Percent_FormatsARatio()
    {
        Assert.AreEqual("26 %", Eval("n | percent", """{ "n": 0.256 }"""));
        Assert.AreEqual("25.6 %", Eval("n | percent(1)", """{ "n": 0.256 }"""));
        Assert.AreEqual("100.00 %", Eval("n | percent(2)", """{ "n": 1 }"""));
        Assert.AreEqual("-5 %", Eval("n | percent(0)", """{ "n": -0.05 }"""));
        Assert.AreEqual("0 %", Eval("n | percent", """{ "n": 0 }"""));
        Assert.AreEqual("12.5 %", Eval("n | percent(1)", """{ "n": "0.125" }"""));
        Assert.AreEqual("0.0000000000000000000 %", Eval("n | percent(19)", """{ "n": 0 }"""));

        CultureInfo german = SyntheticGerman();
        Assert.AreEqual("25,6 %", Eval("n | percent(1)", """{ "n": 0.256 }""", german));
    }

    [TestMethod]
    public void Percent_Arguments_AreChecked()
    {
        AssertError("""n | percent("1")""", "percent", 12, """{ "n": 1 }""");
        AssertError("""n | percent(1.5)""", "percent", 12, """{ "n": 1 }""");
        AssertError("""n | percent(-1)""", "percent", 12, """{ "n": 1 }""");
        AssertError("""n | percent(21)""", "percent", 12, """{ "n": 1 }""");
        AssertError("""n | percent(1, 2)""", "percent", 4, """{ "n": 1 }""");
        Assert.AreEqual("100." + new string('0', BindingFilters.MaxPercentDecimals) + " %", Eval("n | percent(20)", """{ "n": 1 }"""));
    }

    // ---- currency ----

    [TestMethod]
    public void Currency_InvariantCulture_WritesTheCodeAndTheMinorUnits()
    {
        Assert.AreEqual("USD 1,234.50", Eval("""n | currency("USD")""", """{ "n": 1234.5 }"""));
        Assert.AreEqual("-USD 5.00", Eval("""n | currency("USD")""", """{ "n": -5 }"""));
        Assert.AreEqual("EUR 0.01", Eval("""n | currency("eur")""", """{ "n": 0.005 }"""));
        Assert.AreEqual("JPY 1,235", Eval("""n | currency("JPY")""", """{ "n": 1234.5 }"""));
        Assert.AreEqual("KWD 1.500", Eval("""n | currency("KWD")""", """{ "n": 1.5 }"""));
        Assert.AreEqual("CLF 1.0000", Eval("""n | currency("CLF")""", """{ "n": 1 }"""));
        Assert.AreEqual("USD 1,200.00", Eval("""n | currency("USD")""", """{ "n": "1200" }"""));
    }

    [TestMethod]
    public void Currency_UsesPatternsOfTheGivenCulture()
    {
        CultureInfo german = SyntheticGerman();

        Assert.AreEqual("1.234,50 USD", Eval("""n | currency("USD")""", """{ "n": 1234.5 }""", german));
        Assert.AreEqual("-5,00 USD", Eval("""n | currency("USD")""", """{ "n": -5 }""", german));
        Assert.AreEqual("1.235 JPY", Eval("""n | currency("JPY")""", """{ "n": 1234.5 }""", german));
    }

    [TestMethod]
    public void Currency_Arguments_AreChecked()
    {
        AssertError("n | currency", "currency", 4, """{ "n": 1 }""");
        AssertError("""n | currency(3)""", "currency", 13, """{ "n": 1 }""");
        AssertError("""n | currency("US")""", "currency", 13, """{ "n": 1 }""");
        AssertError("""n | currency("USDX")""", "currency", 13, """{ "n": 1 }""");
        AssertError("""n | currency("U$D")""", "currency", 13, """{ "n": 1 }""");
        AssertError("""n | currency("US1")""", "currency", 13, """{ "n": 1 }""");
        AssertError("""n | currency("USD", "EUR")""", "currency", 4, """{ "n": 1 }""");
    }

    // ---- date ----

    [TestMethod]
    public void Date_ParsesIso8601AndFormats()
    {
        Assert.AreEqual("2026-12-11", Eval("d | date", """{ "d": "2026-12-11" }"""));
        Assert.AreEqual("2026-12-11", Eval("d | date", """{ "d": "2026-12-11T23:59:59Z" }"""));
        Assert.AreEqual("Friday, 11 December 2026", Eval("""d | date("dddd, d MMMM yyyy")""", """{ "d": "2026-12-11" }"""));
        Assert.AreEqual("2026-12-11 14:30:05", Eval("""d | date("yyyy-MM-dd HH:mm:ss")""", """{ "d": "2026-12-11T14:30:05Z" }"""));
        Assert.AreEqual("14:30 +02:00", Eval("""d | date("HH:mm zzz")""", """{ "d": "2026-12-11T14:30:05+02:00" }"""));
        Assert.AreEqual("14:30", Eval("""d | date("HH:mm")""", """{ "d": "2026-12-11T14:30" }"""));
        Assert.AreEqual("05.1234567", Eval("""d | date("ss.fffffff")""", """{ "d": "2026-12-11T14:30:05.1234567Z" }"""));
        Assert.AreEqual("05.5", Eval("""d | date("ss.f")""", """{ "d": "2026-12-11T14:30:05.5-05:00" }"""));
        Assert.AreEqual("2024-02-29", Eval("d | date", """{ "d": "2024-02-29" }"""));
    }

    [TestMethod]
    public void Date_WithoutOffset_IsIndependentOfTheTimeZone()
    {
        // A date or date and time without an offset is read as UTC, so the output never depends on the machine.
        Assert.AreEqual("2026-12-11T00:00:00.0000000+00:00", Eval("""d | date("o")""", """{ "d": "2026-12-11" }"""));
        Assert.AreEqual("2026-12-11T14:30:00.0000000+00:00", Eval("""d | date("o")""", """{ "d": "2026-12-11T14:30" }"""));
        Assert.AreEqual("2026-12-11T14:30:00.0000000+05:30", Eval("""d | date("o")""", """{ "d": "2026-12-11T14:30:00+05:30" }"""));
    }

    [TestMethod]
    public void Date_NotIso8601_IsAnError()
    {
        foreach (string text in new[] { "", "11/12/2026", "2026-13-01", "2026-02-29", "20261211", "2026-12-11 14:30", "2026-12-11T25:00", "Dec 11, 2026", "2026-12", " 2026-12-11" })
        {
            string expression = "d | date";
            BindingFilterException error = Assert.Throws<BindingFilterException>(() => Eval(expression, "{ \"d\": " + JsonSerializer.Serialize(text) + " }"), text);
            Assert.AreEqual("date", error.FilterName, text);
            Assert.AreEqual(6, error.Offset, text);
        }

        AssertError("d | date", "date", 4, """{ "d": 20261211 }""");
        AssertError("d | date", "date", 4, """{ "d": true }""");
    }

    [TestMethod]
    public void Date_Arguments_AreChecked()
    {
        AssertError("""d | date(1)""", "date", 9, """{ "d": "2026-12-11" }""");
        AssertError("""d | date("")""", "date", 9, """{ "d": "2026-12-11" }""");
        AssertError("""d | date("%")""", "date", 9, """{ "d": "2026-12-11" }""");
        AssertError("""d | date("yyyy", "MM")""", "date", 4, """{ "d": "2026-12-11" }""");
    }

    // ---- upper, lower ----

    [TestMethod]
    public void UpperAndLower_ChangeCase()
    {
        Assert.AreEqual("HELLO WORLD", Eval("s | upper", """{ "s": "Hello World" }"""));
        Assert.AreEqual("hello world", Eval("s | lower", """{ "s": "Hello World" }"""));
        Assert.AreEqual("ÄÖÜ", Eval("s | upper", """{ "s": "äöü" }"""));
        Assert.AreEqual("12.5", Eval("n | upper", """{ "n": 12.5 }"""));
        Assert.AreEqual("TRUE", Eval("b | upper", """{ "b": true }"""));
        Assert.AreEqual("false", Eval("b | lower", """{ "b": false }"""));
        Assert.AreEqual("1E300", Eval("n | upper", """{ "n": 1e300 }"""));
        Assert.AreEqual(string.Empty, Eval("s | upper", """{ "s": "" }"""));
    }

    [TestMethod]
    public void UpperAndLower_TakeNoArguments()
    {
        AssertError("s | upper(1)", "upper", 4, """{ "s": "a" }""");
        AssertError("""s | lower("x")""", "lower", 4, """{ "s": "a" }""");
    }

    // ---- truncate ----

    [TestMethod]
    public void Truncate_CutsToTheLength()
    {
        Assert.AreEqual("abc", Eval("s | truncate(3)", """{ "s": "abcdef" }"""));
        Assert.AreEqual("abcdef", Eval("s | truncate(6)", """{ "s": "abcdef" }"""));
        Assert.AreEqual("abcdef", Eval("s | truncate(100)", """{ "s": "abcdef" }"""));
        Assert.AreEqual(string.Empty, Eval("s | truncate(0)", """{ "s": "abcdef" }"""));
        Assert.AreEqual(string.Empty, Eval("s | truncate(5)", """{ "s": "" }"""));
        Assert.AreEqual("123", Eval("n | truncate(3)", """{ "n": 12345 }"""));
        Assert.AreEqual("tr", Eval("b | truncate(2)", """{ "b": true }"""));
    }

    [TestMethod]
    public void Truncate_CountsUnicodeScalarValuesAndNeverSplitsASurrogatePair()
    {
        // U+1F600 is the surrogate pair 😀; "a" and "b" are single units.
        const string Data = """{ "s": "a😀b😀😀" }""";

        Assert.AreEqual("a", Eval("s | truncate(1)", Data));
        Assert.AreEqual("a\U0001F600", Eval("s | truncate(2)", Data));
        Assert.AreEqual("a\U0001F600b", Eval("s | truncate(3)", Data));
        Assert.AreEqual("a\U0001F600b\U0001F600", Eval("s | truncate(4)", Data));
        Assert.AreEqual("a\U0001F600b\U0001F600\U0001F600", Eval("s | truncate(5)", Data));

        for (int length = 0; length <= 7; length++)
        {
            string result = Eval("s | truncate(" + length.ToString(s_invariant) + ")", Data)!;

            Assert.IsTrue(IsWellFormed(result), "truncate(" + length.ToString(s_invariant) + ") split a surrogate pair.");
        }

        Assert.AreEqual("\U0001F600", Eval("s | truncate(1)", """{ "s": "😀😀" }"""));
        Assert.AreEqual(string.Empty, Eval("s | truncate(0)", """{ "s": "😀" }"""));
    }

    [TestMethod]
    public void Truncate_Arguments_AreChecked()
    {
        AssertError("""s | truncate("3")""", "truncate", 13, """{ "s": "abc" }""");
        AssertError("s | truncate(-1)", "truncate", 13, """{ "s": "abc" }""");
        AssertError("s | truncate(1.5)", "truncate", 13, """{ "s": "abc" }""");
        AssertError("s | truncate(3000000000)", "truncate", 13, """{ "s": "abc" }""");
        AssertError("s | truncate", "truncate", 4, """{ "s": "abc" }""");
        AssertError("s | truncate(1, 2)", "truncate", 4, """{ "s": "abc" }""");
    }

    // ---- Chains, null, unresolved, non-scalars ----

    [TestMethod]
    public void Filters_Chain_LeftToRight()
    {
        Assert.AreEqual("1234.50", Eval("""p | number("0.00") | upper""", """{ "p": 1234.5 }"""));
        Assert.AreEqual("12", Eval("""p | number("0.00") | truncate(2)""", """{ "p": 1234.5 }"""));
        Assert.AreEqual("HELLO", Eval("s | truncate(5) | upper", """{ "s": "hello world" }"""));
        Assert.AreEqual("hello", Eval("s | upper | lower | truncate(5)", """{ "s": "HELLO WORLD" }"""));
        Assert.AreEqual("12.5", Eval("""s | number("0.0") | number""", """{ "s": "12.5" }"""));
    }

    [TestMethod]
    public void Filters_WithoutAny_RenderPlainText()
    {
        Assert.AreEqual("text", Eval("s", """{ "s": "text" }"""));
        Assert.AreEqual("12.5", Eval("n", """{ "n": 12.50 }"""));
        Assert.AreEqual("true", Eval("b", """{ "b": true }"""));
        Assert.AreEqual("false", Eval("b", """{ "b": false }"""));
        Assert.AreEqual(string.Empty, Eval("z", """{ "z": null }"""));
    }

    [TestMethod]
    public void Filters_OfNull_StayBlank()
    {
        foreach (string filters in s_nullFilterChains)
        {
            Assert.AreEqual(string.Empty, Eval("z | " + filters, """{ "z": null }"""), filters);
        }
    }

    [TestMethod]
    public void Filters_OfUnresolvedPath_ReturnNull()
    {
        Assert.IsNull(Eval("missing", "{}"));
        Assert.IsNull(Eval("missing | upper | truncate(2)", "{}"));
        Assert.IsNull(Eval("a.b[3] | number", """{ "a": { "b": [] } }"""));
        Assert.IsNull(Eval("@index | number", "{}"));
    }

    [TestMethod]
    public void Filters_OfUnresolvedPath_StillCheckTheirArguments()
    {
        AssertError("missing | frobnicate", "frobnicate", 10, "{}");
        AssertError("missing | truncate(-1)", "truncate", 19, "{}");
    }

    [TestMethod]
    public void Filters_OfArraysAndObjects_ReportThePathPosition()
    {
        AssertError("list | upper", string.Empty, 0, """{ "list": [1] }""");
        AssertError("list", string.Empty, 0, """{ "list": [1] }""");
        AssertError("o | number", string.Empty, 0, """{ "o": {} }""");

        BindingFilterException error = Assert.Throws<BindingFilterException>(() => Eval("  a.o", """{ "a": { "o": [] } }"""));
        Assert.AreEqual(4, error.Offset);
    }

    // ---- Unknown filters and errors ----

    [TestMethod]
    public void UnknownFilter_IsABindingErrorWithThePosition()
    {
        string template = "Name: {{ customer.name | upper | frobnicate(1) }}!";
        var node = (BindingValueNode)BindingParser.Parse(template)[1];
        using var document = JsonDocument.Parse("""{ "customer": { "name": "Ada" } }""");

        BindingFilterException error = Assert.Throws<BindingFilterException>(() =>
            BindingFilters.Evaluate(node, BindingScope.CreateRoot(document.RootElement), s_invariant));

        Assert.AreEqual(template.IndexOf("frobnicate", StringComparison.Ordinal), error.Offset);
        Assert.AreEqual("frobnicate", error.FilterName);
        StringAssert.Contains(error.Message, "offset " + error.Offset.ToString(s_invariant));
        StringAssert.Contains(error.Message, "frobnicate");
        StringAssert.Contains(error.Message, "unknown filter");
        StringAssert.Contains(error.Reason, "number, percent, currency, date, upper, lower, truncate");
    }

    [TestMethod]
    public void FilterNames_AreCaseSensitive()
    {
        AssertError("s | Upper", "Upper", 4, """{ "s": "a" }""");
        AssertError("s | NUMBER", "NUMBER", 4, """{ "s": "a" }""");
        Assert.IsTrue(BindingFilters.IsKnown("upper"));
        Assert.IsFalse(BindingFilters.IsKnown("Upper"));
        Assert.IsFalse(BindingFilters.IsKnown("eval"));
        CollectionAssert.AreEqual(s_allFilterNames, BindingFilters.Names.ToArray());
    }

    [TestMethod]
    public void Validate_ChecksWithoutRunning()
    {
        var node = (BindingValueNode)BindingParser.Parse("{{a | upper | truncate(2)}}")[0];
        BindingFilters.Validate(node.Filters);

        var bad = (BindingValueNode)BindingParser.Parse("{{a | upper | nope}}")[0];
        Assert.Throws<BindingFilterException>(() => BindingFilters.Validate(bad.Filters));
        Assert.Throws<ArgumentNullException>(() => BindingFilters.Validate((IReadOnlyList<BindingFilterCall>)null!));
        Assert.Throws<ArgumentNullException>(() => BindingFilters.Validate((BindingFilterCall)null!));
        Assert.Throws<ArgumentNullException>(() => BindingFilters.IsKnown(null!));
    }

    [TestMethod]
    public void Apply_NullArguments_Throw()
    {
        using var document = JsonDocument.Parse("{}");
        var node = (BindingValueNode)BindingParser.Parse("{{a}}")[0];
        var root = BindingScope.CreateRoot(document.RootElement);

        Assert.Throws<ArgumentNullException>(() => BindingFilters.Evaluate(null!, root, s_invariant));
        Assert.Throws<ArgumentNullException>(() => BindingFilters.Evaluate(node, null!, s_invariant));
        Assert.Throws<ArgumentNullException>(() => BindingFilters.Evaluate(node, root, null!));
        Assert.Throws<ArgumentNullException>(() => BindingFilters.Apply(BindingValue.Unresolved, null!, s_invariant));
    }

    [TestMethod]
    public void FilterException_RejectsInvalidConstruction()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BindingFilterException(-1, "x", "reason"));
        Assert.Throws<ArgumentNullException>(() => new BindingFilterException(0, null!, "reason"));
        Assert.Throws<ArgumentException>(() => new BindingFilterException(0, "x", string.Empty));

        var general = new BindingFilterException(3, string.Empty, "the value is bad");
        Assert.AreEqual("Binding error at offset 3: the value is bad.", general.Message);
    }

    // ---- Culture and determinism ----

    [TestMethod]
    public void Filters_IgnoreTheHostCulture()
    {
        CultureInfo german = SyntheticGerman();
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = german;

            Assert.AreEqual("1,234.57", Eval("""n | number("N2")""", """{ "n": 1234.567 }"""));
            Assert.AreEqual("1234.5", Eval("n | number", """{ "n": 1234.5 }"""));
            Assert.AreEqual("25.6 %", Eval("n | percent(1)", """{ "n": 0.256 }"""));
            Assert.AreEqual("USD 5.00", Eval("""n | currency("USD")""", """{ "n": 5 }"""));
            Assert.AreEqual("Friday", Eval("""d | date("dddd")""", """{ "d": "2026-12-11" }"""));
            Assert.AreEqual("2026-12-11", Eval("d | date", """{ "d": "2026-12-11" }"""));
            Assert.AreEqual("12.5", Eval("n", """{ "n": 12.5 }"""));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void Filters_UseOnlyTheGivenCultureData()
    {
        CultureInfo german = SyntheticGerman();

        Assert.AreEqual("Freitag, 11. Dezember 2026", Eval("""d | date("dddd, d. MMMM yyyy")""", """{ "d": "2026-12-11" }""", german));
        Assert.AreEqual("Friday, 11. December 2026", Eval("""d | date("dddd, d. MMMM yyyy")""", """{ "d": "2026-12-11" }""", s_invariant));
    }

    [TestMethod]
    public void Filters_Repeated_ProduceTheSameText()
    {
        const string Expression = """n | number("N2") | upper""";
        string? first = Eval(Expression, """{ "n": 9876.543 }""");

        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(first, Eval(Expression, """{ "n": 9876.543 }"""));
        }
    }

    // ---- Real cultures (culture matrix; inconclusive with InvariantGlobalization) ----

    [TestMethod]
    public void Filters_DeDe_UseGermanCultureData()
    {
        TestGlobalization.RequireCultureData();
        var german = CultureInfo.GetCultureInfo("de-DE");

        Assert.AreEqual("1.234,57", Eval("""n | number("N2")""", """{ "n": 1234.567 }""", german));
        Assert.AreEqual("1234,5", Eval("n | number", """{ "n": 1234.5 }""", german));

        string percent = Eval("n | percent(1)", """{ "n": 0.256 }""", german)!;
        StringAssert.StartsWith(percent, "25,6");
        StringAssert.EndsWith(percent, "%");

        // The region of de-DE has the euro: its symbol and pattern apply. Another currency is written as its code.
        string euro = Normalize(Eval("""n | currency("EUR")""", """{ "n": 1234.5 }""", german)!);
        Assert.AreEqual("1.234,50 €", euro);
        Assert.AreEqual("1.234,50 USD", Normalize(Eval("""n | currency("USD")""", """{ "n": 1234.5 }""", german)!));
        Assert.AreEqual("Freitag, 11. Dezember 2026", Eval("""d | date("dddd, d. MMMM yyyy")""", """{ "d": "2026-12-11" }""", german));
        Assert.AreEqual("11.12.2026", Eval("""d | date("dd.MM.yyyy")""", """{ "d": "2026-12-11" }""", german));
        Assert.AreEqual("2026-12-11", Eval("d | date", """{ "d": "2026-12-11" }""", german));
    }

    [TestMethod]
    public void Filters_JaJp_UseJapaneseCultureData()
    {
        TestGlobalization.RequireCultureData();
        var japanese = CultureInfo.GetCultureInfo("ja-JP");

        Assert.AreEqual("1,234.57", Eval("""n | number("N2")""", """{ "n": 1234.567 }""", japanese));
        Assert.AreEqual("1234.5", Eval("n | number", """{ "n": 1234.5 }""", japanese));
        Assert.AreEqual("12月", Eval("""d | date("MMMM")""", """{ "d": "2026-12-11" }""", japanese));
        Assert.AreEqual("2026年12月11日", Eval("""d | date("yyyy年M月d日")""", """{ "d": "2026-12-11" }""", japanese));
        Assert.AreEqual("金曜日", Eval("""d | date("dddd")""", """{ "d": "2026-12-11" }""", japanese));

        // The yen is the currency of the region of ja-JP and has no minor unit.
        Assert.AreEqual(japanese.NumberFormat.CurrencySymbol + "1,235", Eval("""n | currency("JPY")""", """{ "n": 1234.5 }""", japanese));
        Assert.AreEqual("USD 1,234.50", Normalize(Eval("""n | currency("USD")""", """{ "n": 1234.5 }""", japanese)!));
        Assert.AreEqual("26%", Eval("n | percent", """{ "n": 0.256 }""", japanese));
    }

    [TestMethod]
    public void Filters_EnUs_UseTheDollarSymbol()
    {
        TestGlobalization.RequireCultureData();
        var american = CultureInfo.GetCultureInfo("en-US");

        Assert.AreEqual("$1,234.50", Eval("""n | currency("USD")""", """{ "n": 1234.5 }""", american));
        Assert.AreEqual("-$5.00", Eval("""n | currency("USD")""", """{ "n": -5 }""", american));
        Assert.AreEqual("EUR 5.00", Normalize(Eval("""n | currency("EUR")""", """{ "n": 5 }""", american)!));
        Assert.AreEqual("Friday, December 11, 2026", Eval("""d | date("D")""", """{ "d": "2026-12-11" }""", american));
    }

    [TestMethod]
    public void UpperAndLower_UseTheCasingOfTheGivenCulture()
    {
        TestGlobalization.RequireCultureData();
        var turkish = CultureInfo.GetCultureInfo("tr-TR");

        Assert.AreEqual("İ", Eval("s | upper", """{ "s": "i" }""", turkish));
        Assert.AreEqual("I", Eval("s | upper", """{ "s": "i" }""", s_invariant));
        Assert.AreEqual("ı", Eval("s | lower", """{ "s": "I" }""", turkish));
        Assert.AreEqual("i", Eval("s | lower", """{ "s": "I" }""", s_invariant));
    }

    // ---- Helpers ----

    private static string? Eval(string expression, string data, CultureInfo? culture = null)
    {
        using var document = JsonDocument.Parse(data);
        return Evaluate(expression, BindingScope.CreateRoot(document.RootElement), culture);
    }

    private static string? Evaluate(string expression, BindingScope scope, CultureInfo? culture = null)
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{" + expression + "}}");
        Assert.HasCount(1, nodes);
        return BindingFilters.Evaluate((BindingValueNode)nodes[0], scope, culture ?? s_invariant);
    }

    /// <summary>Asserts a binding error in a template made of the expression alone: the template is <c>{{expression}}</c>, so offsets include two braces.</summary>
    private static void AssertError(string expression, string filterName, int offsetInExpression, string data)
    {
        BindingFilterException error = Assert.Throws<BindingFilterException>(() => Eval(expression, data), expression);

        Assert.AreEqual(filterName, error.FilterName, expression);
        Assert.AreEqual(offsetInExpression + 2, error.Offset, expression);
    }

    private static string Normalize(string text)
    {
        return text.Replace(' ', ' ').Replace(' ', ' ');
    }

    private static bool IsWellFormed(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A culture with German data, built from the invariant culture so it exists with and without ICU.</summary>
    private static CultureInfo SyntheticGerman()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        NumberFormatInfo number = culture.NumberFormat;
        number.NumberDecimalSeparator = ",";
        number.NumberGroupSeparator = ".";
        number.PercentDecimalSeparator = ",";
        number.PercentGroupSeparator = ".";
        number.PercentPositivePattern = 0;
        number.CurrencyDecimalSeparator = ",";
        number.CurrencyGroupSeparator = ".";
        number.CurrencyPositivePattern = 3;
        number.CurrencyNegativePattern = 8;

        DateTimeFormatInfo date = culture.DateTimeFormat;
        date.MonthNames = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember", string.Empty];
        date.MonthGenitiveNames = date.MonthNames;
        date.DayNames = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];
        return culture;
    }
}
