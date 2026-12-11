// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Corpus;

namespace PowerSharp.Testing.Tests.Corpus;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-043")]
public sealed class TagQueryTests
{
    private static readonly string[] s_pptxTable = ["format:pptx", "feature:table", "ct:application/xml"];

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static HashSet<string> Prefixes(params string[] values)
    {
        return new HashSet<string>(values, StringComparer.Ordinal);
    }

    // ---- Matching ----

    [TestMethod]
    [DataRow("format:pptx", true, DisplayName = "prefixed tag present")]
    [DataRow("format:ppt", false, DisplayName = "tag is compared whole, not as a prefix")]
    [DataRow("ct:APPLICATION/XML", false, DisplayName = "tag values are case sensitive")]
    [DataRow("malformed", false, DisplayName = "bare tag absent")]
    [DataRow("not malformed", true, DisplayName = "not of an absent tag")]
    [DataRow("format:pptx and feature:table", true, DisplayName = "and: both present")]
    [DataRow("format:pptx and feature:chart", false, DisplayName = "and: one absent")]
    [DataRow("feature:chart or feature:table", true, DisplayName = "or: second present")]
    [DataRow("feature:chart or feature:smartart", false, DisplayName = "or: none present")]
    [DataRow("format:pptx and feature:table and not malformed", true, DisplayName = "the query of FR-TST-043")]
    [DataRow("format:pptx and feature:table and not format:pptx", false, DisplayName = "not of a present tag")]
    [DataRow("not not format:pptx", true, DisplayName = "double negation")]
    public void Matches_SimpleQuery_FollowsTheTags(string query, bool expected)
    {
        var parsed = TagQuery.Parse(query);

        Assert.AreEqual(expected, parsed.Matches(s_pptxTable));
    }

    [TestMethod]
    public void Matches_TagWithColonsAndSlashes_IsOneTag()
    {
        var query = TagQuery.Parse("ns:http://schemas.openxmlformats.org/presentationml/2006/main and el:p:sp");

        Assert.IsTrue(query.Matches(["ns:http://schemas.openxmlformats.org/presentationml/2006/main", "el:p:sp"]));
        Assert.IsFalse(query.Matches(["el:p:sp"]));
    }

    [TestMethod]
    public void Matches_SetOverload_GivesTheSameAnswerAsTheEnumerableOverload()
    {
        var query = TagQuery.Parse("a or b");
        HashSet<string> set = ["b"];

        Assert.IsTrue(query.Matches(set));
        Assert.IsTrue(query.Matches((IEnumerable<string>)["b"]));
        Assert.IsFalse(query.Matches((IEnumerable<string>)["c"]));
    }

    // ---- Precedence ----

    [TestMethod]
    [DataRow("a or b and c", "a or b and c", DisplayName = "and binds tighter than or")]
    [DataRow("a and b or c", "a and b or c", DisplayName = "and before or, either order")]
    [DataRow("(a or b) and c", "(a or b) and c", DisplayName = "parentheses override the precedence")]
    [DataRow("a or (b and c)", "a or b and c", DisplayName = "redundant parentheses are dropped")]
    [DataRow("not a and b", "not a and b", DisplayName = "not binds tighter than and")]
    [DataRow("not (a and b)", "not (a and b)", DisplayName = "parentheses after not are kept")]
    [DataRow("not (a)", "not a", DisplayName = "parentheses around a tag are dropped")]
    [DataRow("a and (b and c)", "a and (b and c)", DisplayName = "an explicit group is kept")]
    [DataRow("a AND NOT b OR c", "a and not b or c", DisplayName = "operators in any case")]
    [DataRow("  a   and\tb\n or  c ", "a and b or c", DisplayName = "white space is free")]
    [DataRow("(a)and(b)or(c)", "a and b or c", DisplayName = "parentheses delimit words")]
    public void ToString_CanonicalForm_ShowsTheGrouping(string query, string expected)
    {
        // The canonical form puts parentheses only where precedence needs them, so equal strings mean equal groupings.
        Assert.AreEqual(expected, TagQuery.Parse(query).ToString());
    }

    [TestMethod]
    [DataRow("a or b and c", "a", true, DisplayName = "a alone satisfies a or (b and c)")]
    [DataRow("a or b and c", "b", false, DisplayName = "b alone does not satisfy a or (b and c)")]
    [DataRow("a or b and c", "b,c", true, DisplayName = "b and c satisfy a or (b and c)")]
    [DataRow("(a or b) and c", "a", false, DisplayName = "a alone does not satisfy (a or b) and c")]
    [DataRow("(a or b) and c", "a,c", true, DisplayName = "a and c satisfy (a or b) and c")]
    [DataRow("not a and b", "b", true, DisplayName = "not a and b: only b")]
    [DataRow("not a and b", "a,b", false, DisplayName = "not a and b: a and b")]
    [DataRow("not (a and b)", "a", true, DisplayName = "not (a and b): only a")]
    [DataRow("not (a and b)", "a,b", false, DisplayName = "not (a and b): a and b")]
    [DataRow("not a or b", "a", false, DisplayName = "not a or b: only a (not applies to a alone)")]
    [DataRow("not a or b", "", true, DisplayName = "not a or b: nothing")]
    public void Matches_Precedence_GroupsAsDocumented(string query, string tagList, bool expected)
    {
        string[] tags = tagList.Length == 0 ? [] : tagList.Split(',');

        Assert.AreEqual(expected, TagQuery.Parse(query).Matches(tags));
    }

    [TestMethod]
    public void Parse_OperatorWordInsideATag_IsNotAnOperator()
    {
        var query = TagQuery.Parse("android and orange and notes and not nothing");

        AssertSequence(query.Terms, "android", "orange", "notes", "nothing");
    }

    [TestMethod]
    public void Terms_RepeatedTag_IsListedOnceInOrderOfAppearance()
    {
        var query = TagQuery.Parse("b or a and not b or c:x", Prefixes("c"));

        AssertSequence(query.Terms, "b", "a", "c:x");
    }

    [TestMethod]
    public void Text_IsTheQueryAsWritten()
    {
        Assert.AreEqual("A  and b", TagQuery.Parse("A  and b").Text);
    }

    // ---- Unknown tags ----

    [TestMethod]
    public void Parse_UnknownPrefix_ThrowsAtThePrefixAndSuggestsTheClosestKnownOne()
    {
        TagQueryException ex = Assert.Throws<TagQueryException>(() => TagQuery.Parse("format:pptx and fature:table"));

        Assert.AreEqual(16, ex.Position);
        Assert.AreEqual("fature".Length, ex.Length);
        Assert.Contains("unknown tag prefix 'fature'", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Did you mean 'feature'?", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Known prefixes:", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Parse_UnknownPrefixWithNothingClose_ListsTheKnownPrefixesOnly()
    {
        TagQueryException ex = Assert.Throws<TagQueryException>(() => TagQuery.Parse("zzzzzzzz:x"));

        Assert.DoesNotContain("Did you mean", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Known prefixes: cfb, conformance, container", ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Parse_PrefixOfAnotherSet_IsAcceptedOnlyWithThatSet()
    {
        var accepted = TagQuery.Parse("owner:alice", Prefixes("owner"));

        Assert.IsTrue(accepted.Matches(["owner:alice"]));
        Assert.Throws<TagQueryException>(() => TagQuery.Parse("owner:alice"));
        Assert.Throws<TagQueryException>(() => TagQuery.Parse("format:pptx", Prefixes("owner")));
    }

    [TestMethod]
    public void Parse_BareTags_AreNotCheckedAgainstThePrefixes()
    {
        Assert.IsTrue(TagQuery.Parse("malformed or hostile or encrypted").Matches(["hostile"]));
    }

    [TestMethod]
    public void DefaultPrefixes_CoverTheScannerAndTheManualFeatureTags()
    {
        string[] expected =
        [
            "cfb", "conformance", "container", "ct", "el", "embedded", "encrypted", "encryption", "feature", "format", "macro",
            "mimetype", "ns", "part", "rel", "rel-external", "scan",
        ];

        CollectionAssert.AreEquivalent(expected, TagQuery.DefaultPrefixes.ToArray());
    }

    // ---- Syntax errors ----

    [TestMethod]
    [DataRow("", 0, "empty", DisplayName = "empty query")]
    [DataRow("   ", 0, "empty", DisplayName = "white space only")]
    [DataRow("format:pptx and", 15, "ends where a tag", DisplayName = "and without a right operand")]
    [DataRow("format:pptx or", 14, "ends where a tag", DisplayName = "or without a right operand")]
    [DataRow("not", 3, "ends where a tag", DisplayName = "not without an operand")]
    [DataRow("and format:pptx", 0, "operator 'and'", DisplayName = "leading and")]
    [DataRow("format:pptx and and malformed", 16, "operator 'and'", DisplayName = "two operators in a row")]
    [DataRow("format:pptx or and malformed", 15, "operator 'and'", DisplayName = "or followed by and")]
    [DataRow("not and malformed", 4, "operator 'and'", DisplayName = "not followed by and")]
    [DataRow("format:pptx malformed", 12, "missing operator", DisplayName = "two tags without an operator")]
    [DataRow("(format:pptx", 0, "no matching ')'", DisplayName = "missing closing parenthesis")]
    [DataRow("((format:pptx)", 0, "no matching ')'", DisplayName = "outer parenthesis missing its partner")]
    [DataRow("format:pptx)", 11, "no matching '('", DisplayName = "unmatched closing parenthesis")]
    [DataRow("()", 0, "empty parentheses", DisplayName = "empty parentheses")]
    [DataRow("format:pptx and ()", 16, "empty parentheses", DisplayName = "empty parentheses inside")]
    [DataRow(")", 0, "found ')'", DisplayName = "closing parenthesis first")]
    [DataRow("format:pptx and )", 16, "found ')'", DisplayName = "closing parenthesis for an operand")]
    [DataRow("format:", 0, "no value after the colon", DisplayName = "prefix without a value")]
    [DataRow(":pptx", 0, "empty prefix", DisplayName = "value without a prefix")]
    public void Parse_Malformed_ThrowsWithPositionAndReason(string query, int position, string reason)
    {
        TagQueryException ex = Assert.Throws<TagQueryException>(() => TagQuery.Parse(query, Prefixes("format")));

        Assert.AreEqual(position, ex.Position, ex.Message);
        Assert.AreEqual(query, ex.Query);
        Assert.Contains(reason, ex.Message, StringComparison.Ordinal);
        Assert.Contains("at position " + position, ex.Message, StringComparison.Ordinal);
        Assert.Contains(query, ex.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Parse_Malformed_MessageShowsACaretUnderTheFault()
    {
        TagQueryException ex = Assert.Throws<TagQueryException>(() => TagQuery.Parse("a and and b"));

        string[] lines = ex.Message.Split('\n');
        Assert.AreEqual("  a and and b", lines[1]);
        Assert.AreEqual("        ^^^", lines[2]);
    }

    [TestMethod]
    public void Parse_NestingBeyondTheLimit_IsRejectedInsteadOfOverflowingTheStack()
    {
        string deepParentheses = new string('(', TagQuery.MaxDepth + 1) + "a" + new string(')', TagQuery.MaxDepth + 1);
        string deepNots = string.Concat(Enumerable.Repeat("not ", TagQuery.MaxDepth + 1)) + "a";

        Assert.Contains("nested deeper", Assert.Throws<TagQueryException>(() => TagQuery.Parse(deepParentheses)).Message, StringComparison.Ordinal);
        Assert.Contains("nested deeper", Assert.Throws<TagQueryException>(() => TagQuery.Parse(deepNots)).Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Parse_NestingAtTheLimit_IsAccepted()
    {
        string query = new string('(', TagQuery.MaxDepth) + "a" + new string(')', TagQuery.MaxDepth);

        Assert.IsTrue(TagQuery.Parse(query).Matches(["a"]));
    }

    [TestMethod]
    public void Parse_NullText_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => TagQuery.Parse(null!));
    }

    [TestMethod]
    public void Matches_NullTags_Throws()
    {
        var query = TagQuery.Parse("a");

        Assert.Throws<ArgumentNullException>(() => query.Matches((IEnumerable<string>)null!));
        Assert.Throws<ArgumentNullException>(() => query.Matches((IReadOnlySet<string>)null!));
    }

    [TestMethod]
    public void Parse_SameTextTwice_GivesEqualResults()
    {
        const string Text = "format:pptx and (feature:table or feature:chart) and not malformed";

        var first = TagQuery.Parse(Text);
        var second = TagQuery.Parse(Text);

        Assert.AreEqual(first.ToString(), second.ToString());
        CollectionAssert.AreEqual(first.Terms.ToArray(), second.Terms.ToArray());
    }
}
