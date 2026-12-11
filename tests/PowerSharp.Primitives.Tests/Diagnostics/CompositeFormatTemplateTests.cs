// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests of <see cref="CompositeFormatTemplate"/> (T05.01.01, SR-DIA-003, FR-DIA-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DIA-003")]
public sealed class CompositeFormatTemplateTests
{
    private static string Run(CompositeFormatTemplate template, KeyValuePair<string, string>[] arguments)
    {
        return template.Format(ImmutableArray.Create(arguments));
    }

    private static KeyValuePair<string, string> Arg(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    [TestMethod]
    public void Parse_TextWithoutPlaceholders_FormatsToItself()
    {
        var template = CompositeFormatTemplate.Parse("Nothing to replace.");

        Assert.AreEqual("Nothing to replace.", template.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty));
        Assert.IsTrue(template.PlaceholderNames.IsEmpty);
        Assert.AreEqual("Nothing to replace.", template.Template);
        Assert.AreEqual("Nothing to replace.", template.ToString());
    }

    [TestMethod]
    public void Parse_EmptyText_IsAnEmptyTemplate()
    {
        var template = CompositeFormatTemplate.Parse(string.Empty);

        Assert.AreEqual(string.Empty, template.Format(ImmutableArray<KeyValuePair<string, string>>.Empty));
    }

    [TestMethod]
    public void Format_NamedPlaceholders_ReplacedByName()
    {
        var template = CompositeFormatTemplate.Parse("The value {value} of {attribute} is outside the range of {type} and was clamped to {clamped}.");
        KeyValuePair<string, string>[] arguments = [Arg("clamped", "100"), Arg("type", "ST_Percentage"), Arg("attribute", "val"), Arg("value", "99999")];

        string text = template.Format(arguments);

        Assert.AreEqual("The value 99999 of val is outside the range of ST_Percentage and was clamped to 100.", text);
        NameAssert.InOrder(template.PlaceholderNames, "value", "attribute", "type", "clamped");
    }

    [TestMethod]
    public void Format_RepeatedPlaceholder_IsReplacedEverywhereAndListedOnce()
    {
        var template = CompositeFormatTemplate.Parse("{name} and {name} again, then {other}.");

        string text = template.Format(ImmutableArray.Create(Arg("name", "x"), Arg("other", "y")));

        Assert.AreEqual("x and x again, then y.", text);
        NameAssert.InOrder(template.PlaceholderNames, "name", "other");
    }

    [TestMethod]
    public void Format_DoubledBraces_AreLiteralBraces()
    {
        var template = CompositeFormatTemplate.Parse("Use {{braces}} around {name}, and }} or {{ alone.");

        string text = Run(template, [Arg("name", "x")]);

        Assert.AreEqual("Use {braces} around x, and } or { alone.", text);
        NameAssert.InOrder(template.PlaceholderNames, "name");
    }

    [TestMethod]
    public void Format_ArgumentValueWithBraces_IsInsertedVerbatim()
    {
        var template = CompositeFormatTemplate.Parse("Value {v}.");

        Assert.AreEqual("Value {x} {{y}}.", Run(template, [Arg("v", "{x} {{y}}")]));
    }

    [TestMethod]
    public void Format_MissingArgument_WritesThePlaceholderBackAndNeverThrows()
    {
        var template = CompositeFormatTemplate.Parse("A {one} and {two}.");

        Assert.AreEqual("A 1 and {two}.", Run(template, [Arg("one", "1")]));
        Assert.AreEqual("A {one} and {two}.", template.Format(default(ImmutableArray<KeyValuePair<string, string>>)));
    }

    [TestMethod]
    public void Format_ExtraArgumentsAndDuplicateNames_FirstWinsExtrasIgnored()
    {
        var template = CompositeFormatTemplate.Parse("{a}");

        Assert.AreEqual("1", Run(template, [Arg("a", "1"), Arg("a", "2"), Arg("zzz", "3")]));
    }

    [TestMethod]
    public void Format_NamesAreCaseSensitive()
    {
        var template = CompositeFormatTemplate.Parse("{value}");

        Assert.AreEqual("{value}", Run(template, [Arg("Value", "x")]));
    }

    [TestMethod]
    public void Format_PlaceholderAtStartAndEnd_WorksWithoutLiteralText()
    {
        var template = CompositeFormatTemplate.Parse("{a}{b}");

        Assert.AreEqual("12", Run(template, [Arg("a", "1"), Arg("b", "2")]));
    }

    [TestMethod]
    [DataRow("{")]
    [DataRow("}")]
    [DataRow("abc {")]
    [DataRow("abc }")]
    [DataRow("{}")]
    [DataRow("{ name }")]
    [DataRow("{0}")]
    [DataRow("{Name}")]
    [DataRow("{na-me}")]
    [DataRow("{na me}")]
    [DataRow("{name")]
    [DataRow("{name}}")]
    [DataRow("{name:F2}")]
    [DataRow("{1abc}")]
    public void Parse_MalformedTemplate_ThrowsFormatExceptionAndTryParseReturnsFalse(string text)
    {
        Assert.Throws<FormatException>(() => CompositeFormatTemplate.Parse(text));
        Assert.IsFalse(CompositeFormatTemplate.TryParse(text, out CompositeFormatTemplate? result));
        Assert.IsNull(result);
    }

    [TestMethod]
    public void Parse_Null_ThrowsAndTryParseReturnsFalse()
    {
        Assert.Throws<ArgumentNullException>(() => CompositeFormatTemplate.Parse(null!));
        Assert.IsFalse(CompositeFormatTemplate.TryParse(null, out _));
    }

    [TestMethod]
    [DataRow("{a}", "a")]
    [DataRow("{value1}", "value1")]
    [DataRow("{maxPerCode}", "maxPerCode")]
    [DataRow("{xY9}", "xY9")]
    public void Parse_CamelCaseNames_AreAccepted(string text, string name)
    {
        Assert.IsTrue(CompositeFormatTemplate.TryParse(text, out CompositeFormatTemplate? template));
        Assert.IsNotNull(template);
        NameAssert.InOrder(template.PlaceholderNames, name);
    }

    [TestMethod]
    public void Parse_DoubledBraceBeforeAPlaceholder_IsALiteralBraceThenThePlaceholder()
    {
        var template = CompositeFormatTemplate.Parse("{{{name}}}");

        Assert.AreEqual("{x}", Run(template, [Arg("name", "x")]));
    }

    [TestMethod]
    [Requirement("FR-DIA-006")]
    public void Format_NumbersAlreadyFormattedInvariantly_AreInsertedAsGiven()
    {
        var template = CompositeFormatTemplate.Parse("{count} of {total}.");

        string text = Run(template, [Arg("count", MessageText.Invariant(1234.5)), Arg("total", MessageText.Invariant(10_000))]);

        Assert.AreEqual("1234.5 of 10000.", text);
    }
}
