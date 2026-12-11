using System.Text;
using PowerSharp.Binding.Expressions;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Tests.Binding;

/// <summary>Tests of the binding expression lexer, parser and AST (T40.06.01, FR-ENH-040, FR-ENH-042, FR-ENH-043, FR-ENH-047).</summary>
[TestClass]
public sealed class BindingParserTests
{
    // ---- Text and escapes ----

    [TestMethod]
    public void Parse_EmptyString_ReturnsNoNodes()
    {
        Assert.IsEmpty(BindingParser.Parse(string.Empty));
    }

    [TestMethod]
    public void Parse_PlainText_ReturnsOneTextNode()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("Hello, world! } { }} single { brace");

        BindingTextNode text = Single<BindingTextNode>(nodes);
        Assert.AreEqual("Hello, world! } { }} single { brace", text.Text);
        Assert.AreEqual(0, text.Offset);
        Assert.AreEqual(35, text.Length);
    }

    [TestMethod]
    public void Parse_EscapedOpenBraces_AreLiteralText()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("a \\{{name}} b");

        BindingTextNode text = Single<BindingTextNode>(nodes);
        Assert.AreEqual("a {{name}} b", text.Text);
        Assert.AreEqual(13, text.Length);
    }

    [TestMethod]
    public void Parse_EscapeBetweenTags_SplitsOnlyAtTags()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{a}}\\{{b}}{{c}}");

        Assert.HasCount(3, nodes);
        Assert.AreEqual("a", ((BindingValueNode)nodes[0]).Path.ToString());
        Assert.AreEqual("{{b}}", ((BindingTextNode)nodes[1]).Text);
        Assert.AreEqual("c", ((BindingValueNode)nodes[2]).Path.ToString());
    }

    [TestMethod]
    public void Parse_BackslashElsewhere_IsLiteral()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("C:\\dir\\{x} \\ \\\\ end\\");

        Assert.AreEqual("C:\\dir\\{x} \\ \\\\ end\\", Single<BindingTextNode>(nodes).Text);
    }

    [TestMethod]
    public void Parse_DoubleBackslashBeforeBraces_EscapesOnlyTheLastOne()
    {
        // The first backslash is literal; the second escapes "{{".
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("a\\\\{{x}}");

        Assert.AreEqual("a\\{{x}}", Single<BindingTextNode>(nodes).Text);
    }

    [TestMethod]
    public void Parse_EscapeBeforeTripleBrace_LeavesTheThirdBrace()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("\\{{{x}}}");

        Assert.AreEqual("{{{x}}}", Single<BindingTextNode>(nodes).Text);
    }

    [TestMethod]
    public void Parse_EscapeThenTag_YieldsTextAndValue()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("\\{{{{x}}");

        Assert.HasCount(2, nodes);
        Assert.AreEqual("{{", ((BindingTextNode)nodes[0]).Text);
        Assert.AreEqual(3, nodes[0].Length);
        Assert.AreEqual(3, nodes[1].Offset);
    }

    // ---- Value tags and paths ----

    [TestMethod]
    public void Parse_SimpleValue_ReturnsValueNodeWithOffsets()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("Dear {{ customer.name }}!");

        Assert.HasCount(3, nodes);
        var value = (BindingValueNode)nodes[1];
        Assert.AreEqual(BindingNodeKind.Value, value.Kind);
        Assert.AreEqual(5, value.Offset);
        Assert.AreEqual(19, value.Length);
        Assert.AreEqual(0, value.Path.Parents);
        Assert.AreEqual(BindingLoopVariable.None, value.Path.Variable);
        Assert.HasCount(2, value.Path.Segments);
        Assert.AreEqual("customer", value.Path.Segments[0].Key);
        Assert.AreEqual("name", value.Path.Segments[1].Key);
        Assert.AreEqual(8, value.Path.Offset);
        Assert.AreEqual(13, value.Path.Length);
        Assert.IsEmpty(value.Filters);
        Assert.AreEqual("!", ((BindingTextNode)nodes[2]).Text);
        Assert.AreEqual(24, nodes[2].Offset);
    }

    [TestMethod]
    public void Parse_PathWithIndexesAndQuotedKeys_ReturnsSegments()
    {
        BindingPath path = ParseValue("{{a.b[0].c[\"x y\"]['it\\'s'][12]}}").Path;

        Assert.HasCount(7, path.Segments);
        Assert.AreEqual("a", path.Segments[0].Key);
        Assert.AreEqual("b", path.Segments[1].Key);
        Assert.IsTrue(path.Segments[2].IsIndex);
        Assert.AreEqual(0, path.Segments[2].Index);
        Assert.AreEqual("c", path.Segments[3].Key);
        Assert.AreEqual("x y", path.Segments[4].Key);
        Assert.AreEqual("it's", path.Segments[5].Key);
        Assert.AreEqual(12, path.Segments[6].Index);
        Assert.AreEqual("a.b[0].c[\"x y\"][\"it's\"][12]", path.ToString());
    }

    [TestMethod]
    public void Parse_PathMayStartWithBracket()
    {
        Assert.AreEqual("[\"first name\"].x", ParseValue("{{[\"first name\"].x}}").Path.ToString());
        Assert.AreEqual("[3]", ParseValue("{{[3]}}").Path.ToString());
    }

    [TestMethod]
    public void Parse_StringKeyMayContainBracesAndEscapes()
    {
        BindingPath path = ParseValue("{{a[\"}}{{ \\\" \\\\\"]}}").Path;

        Assert.AreEqual("}}{{ \" \\", path.Segments[1].Key);
        Assert.AreEqual("a[\"}}{{ \\\" \\\\\"]", path.ToString());
    }

    [TestMethod]
    public void Parse_ParentSteps_AreCounted()
    {
        BindingPath path = ParseValue("{{../../title}}").Path;

        Assert.AreEqual(2, path.Parents);
        Assert.AreEqual("title", path.Segments[0].Key);
        Assert.AreEqual("../../title", path.ToString());
    }

    [TestMethod]
    [DataRow("@index", "Index")]
    [DataRow("@first", "First")]
    [DataRow("@last", "Last")]
    [DataRow("../@index", "Index")]
    public void Parse_LoopVariables_AreRecognised(string path, string expected)
    {
        BindingPath parsed = ParseValue("{{" + path + "}}").Path;

        Assert.AreEqual(expected, parsed.Variable.ToString());
        Assert.IsEmpty(parsed.Segments);
        Assert.AreEqual(path, parsed.ToString());
    }

    [TestMethod]
    public void Parse_NonAsciiIdentifiers_AreAccepted()
    {
        Assert.AreEqual("größe._x1", ParseValue("{{größe._x1}}").Path.ToString());
        Assert.AreEqual("名前", ParseValue("{{名前}}").Path.ToString());
    }

    [TestMethod]
    public void Parse_WhitespaceInsideBraces_IsInsignificant()
    {
        BindingValueNode value = ParseValue("{{\t a \n . b [ 0 ] | upper |\r\n truncate ( 5 ) }}");

        Assert.AreEqual("a.b[0]", value.Path.ToString());
        Assert.HasCount(2, value.Filters);
        Assert.AreEqual("upper", value.Filters[0].Name);
        Assert.AreEqual("truncate", value.Filters[1].Name);
    }

    // ---- Filters ----

    [TestMethod]
    public void Parse_FilterChain_ReturnsFiltersWithArguments()
    {
        BindingValueNode value = ParseValue("{{price | number(\"#,##0.00\") | currency('EUR') | truncate(10) | upper}}");

        Assert.HasCount(4, value.Filters);
        Assert.AreEqual("number", value.Filters[0].Name);
        Assert.AreEqual(BindingArgumentKind.String, value.Filters[0].Arguments[0].Kind);
        Assert.AreEqual("#,##0.00", value.Filters[0].Arguments[0].Text);
        Assert.AreEqual("EUR", value.Filters[1].Arguments[0].Text);
        Assert.AreEqual(BindingArgumentKind.Number, value.Filters[2].Arguments[0].Kind);
        Assert.AreEqual(10m, value.Filters[2].Arguments[0].Number);
        Assert.IsEmpty(value.Filters[3].Arguments);
        Assert.AreEqual("{{price | number(\"#,##0.00\") | currency(\"EUR\") | truncate(10) | upper}}", value.ToString());
    }

    [TestMethod]
    public void Parse_FilterWithSeveralArguments_ReturnsAllInOrder()
    {
        BindingValueNode value = ParseValue("{{x | f(\"a\", -3, 2.50, 'b\\'c')}}");

        BindingFilterCall filter = value.Filters[0];
        Assert.HasCount(4, filter.Arguments);
        Assert.AreEqual("a", filter.Arguments[0].Text);
        Assert.AreEqual(-3m, filter.Arguments[1].Number);
        Assert.AreEqual(2.50m, filter.Arguments[2].Number);
        Assert.AreEqual("b'c", filter.Arguments[3].Text);
        Assert.AreEqual("f(\"a\", -3, 2.50, \"b'c\")", filter.ToString());
    }

    [TestMethod]
    public void Parse_FilterAndArgumentOffsets_PointIntoTheSource()
    {
        // "{{a | f(1, \"x\")}}": filter name at 6, "1" at 8, "x" at 11.
        BindingFilterCall filter = ParseValue("{{a | f(1, \"x\")}}").Filters[0];

        Assert.AreEqual(6, filter.Offset);
        Assert.AreEqual(9, filter.Length);
        Assert.AreEqual(8, filter.Arguments[0].Offset);
        Assert.AreEqual(1, filter.Arguments[0].Length);
        Assert.AreEqual(11, filter.Arguments[1].Offset);
        Assert.AreEqual(3, filter.Arguments[1].Length);
    }

    [TestMethod]
    public void Parse_FilterNamesAreNotValidated()
    {
        // Unknown filters are reported when filters run (T40.06.03), not by the parser.
        Assert.AreEqual("nosuch", ParseValue("{{a | nosuch}}").Filters[0].Name);
    }

    // ---- Blocks ----

    [TestMethod]
    public void Parse_EachBlock_ReturnsOpenBodyAndCloseNodes()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#each items}}- {{name}}\n{{/each}}");

        Assert.HasCount(5, nodes);
        var open = (BindingBlockOpenNode)nodes[0];
        Assert.AreEqual(BindingNodeKind.Each, open.Kind);
        Assert.AreEqual(BindingBlockKind.Each, open.Block);
        Assert.AreEqual("items", open.Path.ToString());
        Assert.AreEqual(0, open.Offset);
        Assert.AreEqual(15, open.Length);
        Assert.AreEqual("- ", ((BindingTextNode)nodes[1]).Text);
        Assert.AreEqual(BindingNodeKind.Value, nodes[2].Kind);
        Assert.AreEqual("\n", ((BindingTextNode)nodes[3]).Text);
        var close = (BindingCloseNode)nodes[4];
        Assert.AreEqual(BindingNodeKind.Close, close.Kind);
        Assert.AreEqual(BindingBlockKind.Each, close.Block);
    }

    [TestMethod]
    public void Parse_IfElseBlock_ReturnsElseNode()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if ../paid}}Paid{{ else }}Due{{/if}}");

        Assert.HasCount(5, nodes);
        var open = (BindingBlockOpenNode)nodes[0];
        Assert.AreEqual(BindingNodeKind.If, open.Kind);
        Assert.AreEqual(1, open.Path.Parents);
        Assert.AreEqual(BindingNodeKind.Else, nodes[2].Kind);
        Assert.AreEqual(BindingBlockKind.If, ((BindingCloseNode)nodes[4]).Block);
    }

    [TestMethod]
    public void Parse_NestedBlocks_KeepSourceOrder()
    {
        const string Source = "{{#each rows}}{{#if @first}}H{{else}}{{#each cells}}{{@index}}{{/each}}{{/if}}{{/each}}";

        IReadOnlyList<BindingNode> nodes = BindingParser.Parse(Source);

        BindingNodeKind[] kinds = [.. nodes.Select(n => n.Kind)];
        BindingNodeKind[] expected =
        [
            BindingNodeKind.Each,
            BindingNodeKind.If,
            BindingNodeKind.Text,
            BindingNodeKind.Else,
            BindingNodeKind.Each,
            BindingNodeKind.Value,
            BindingNodeKind.Close,
            BindingNodeKind.Close,
            BindingNodeKind.Close,
        ];
        CollectionAssert.AreEqual(expected, kinds);
        Assert.AreEqual(Source, BindingParser.Format(nodes));
    }

    [TestMethod]
    public void Parse_KeywordsAreOrdinaryNamesOutsideTheirPosition()
    {
        // "each", "if" and "else" are only keywords right after '#', '/' or at the start of a tag.
        Assert.AreEqual("each.if", ParseValue("{{each.if}}").Path.ToString());
        Assert.AreEqual("a.else", ParseValue("{{a.else}}").Path.ToString());
        Assert.AreEqual("[\"else\"]", ParseValue("{{[\"else\"]}}").Path.ToString());
        Assert.AreEqual("else", ParseOpen("{{#if else}}x{{/if}}").Path.Segments[0].Key);
        Assert.AreEqual("{{#if [\"else\"]}}", ParseOpen("{{#if else}}x{{/if}}").ToString());
    }

    [TestMethod]
    public void ParseFragment_AcceptsUnbalancedBlockTags()
    {
        // A paragraph can hold only the open tag, the else tag or the close tag of a block that spans paragraphs.
        Assert.AreEqual(BindingNodeKind.Each, Single<BindingBlockOpenNode>(BindingParser.ParseFragment("{{#each a}}")).Kind);
        Assert.AreEqual(BindingNodeKind.Else, BindingParser.ParseFragment("{{else}}")[0].Kind);
        Assert.AreEqual(BindingNodeKind.Close, BindingParser.ParseFragment("{{/if}}")[0].Kind);
        Assert.HasCount(3, BindingParser.ParseFragment("x{{/each}}{{else}}"));
    }

    [TestMethod]
    public void ParseFragment_StillRejectsMalformedTags()
    {
        BindingSyntaxException exception = Assert.Throws<BindingSyntaxException>(() => BindingParser.ParseFragment("{{#while x}}"));

        Assert.AreEqual(3, exception.Offset);
    }

    // ---- Node geometry and printing ----

    [TestMethod]
    public void Parse_Nodes_TileTheInputWithoutGaps()
    {
        const string Source = "Hi \\{{x}} {{ a | upper }}\n{{#each b}}{{/each}}{{#if c}}{{else}}{{/if}}tail\\";

        IReadOnlyList<BindingNode> nodes = BindingParser.Parse(Source);

        AssertTiles(Source, nodes);
    }

    [TestMethod]
    public void Format_NormalisesWhitespaceAndQuotes()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{  a . b [ 'k k' ]|upper| f( 1 ,'s' )  }}{{ # each  x }}{{ / each }}");

        Assert.AreEqual("{{a.b[\"k k\"] | upper | f(1, \"s\")}}{{#each x}}{{/each}}", BindingParser.Format(nodes));
    }

    [TestMethod]
    public void Format_EscapesBracesInText()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("\\{{ and \\\\{{ and {{x}}");

        string formatted = BindingParser.Format(nodes);

        Assert.AreEqual("\\{{ and \\\\{{ and {{x}}", formatted);
        Assert.AreEqual(formatted, BindingParser.Format(BindingParser.Parse(formatted)));
    }

    [TestMethod]
    public void Nodes_ToString_ReturnsCanonicalSource()
    {
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{ a | f(1) }}{{#if b}}{{else}}{{/if}}");

        Assert.AreEqual("{{a | f(1)}}", nodes[0].ToString());
        Assert.AreEqual("{{#if b}}", nodes[1].ToString());
        Assert.AreEqual("{{else}}", nodes[2].ToString());
        Assert.AreEqual("{{/if}}", nodes[3].ToString());
    }

    // ---- Syntax errors: offset and expected token ----

    [TestMethod]
    [DataRow("{{", 2, "a path, '#', '/' or 'else'", "end of input")]
    [DataRow("{{}}", 2, "a path, '#', '/' or 'else'", "'}}'")]
    [DataRow("{{.}}", 2, "a path, '#', '/' or 'else'", "'.'")]
    [DataRow("{{@}}", 2, "a path, '#', '/' or 'else'", "character '@'")]
    [DataRow("{{$a}}", 2, "a path, '#', '/' or 'else'", "character '$'")]
    [DataRow("{{{x}}}", 2, "a path, '#', '/' or 'else'", "character '{'")]
    [DataRow("{{ 12 }}", 3, "a path, '#', '/' or 'else'", "number '12'")]
    [DataRow("{{ \"s\" }}", 3, "a path, '#', '/' or 'else'", "a string")]
    [DataRow("{{..}}", 2, "a path, '#', '/' or 'else'", "character '..'")]
    [DataRow("{{|}}", 2, "a path, '#', '/' or 'else'", "'|'")]
    [DataRow("Hello {{name", 12, "'.', '[', '|' or '}}'", "end of input")]
    [DataRow("{{a b}}", 4, "'.', '[', '|' or '}}'", "identifier 'b'")]
    [DataRow("{{ a + b }}", 5, "'.', '[', '|' or '}}'", "character '+'")]
    [DataRow("{{a == b}}", 4, "'.', '[', '|' or '}}'", "character '='")]
    [DataRow("{{a ? b : c}}", 4, "'.', '[', '|' or '}}'", "character '?'")]
    [DataRow("{{x = 1}}", 4, "'.', '[', '|' or '}}'", "character '='")]
    [DataRow("{{a;}}", 3, "'.', '[', '|' or '}}'", "character ';'")]
    [DataRow("{{a - 1}}", 4, "'.', '[', '|' or '}}'", "character '-'")]
    [DataRow("{{a/b}}", 3, "'.', '[', '|' or '}}'", "'/'")]
    [DataRow("{{a(b)}}", 3, "'.', '[', '|' or '}}'", "'('")]
    [DataRow("{{ System.IO.File.Delete(\"x\") }}", 24, "'.', '[', '|' or '}}'", "'('")]
    [DataRow("{{a}b}}", 3, "'.', '[', '|' or '}}'", "character '}'")]
    [DataRow("{{a.}}", 4, "an identifier after '.'", "'}}'")]
    [DataRow("{{a.1}}", 4, "an identifier after '.'", "number '1'")]
    [DataRow("{{a..b}}", 3, "'.', '[', '|' or '}}'", "character '..'")]
    [DataRow("{{a[}}", 4, "a non-negative integer index or a quoted key", "'}}'")]
    [DataRow("{{a[b]}}", 4, "a non-negative integer index or a quoted key", "identifier 'b'")]
    [DataRow("{{a[-1]}}", 4, "a non-negative integer index or a quoted key", "number '-1'")]
    [DataRow("{{a[1.5]}}", 4, "a non-negative integer index or a quoted key", "number '1.5'")]
    [DataRow("{{a[99999999999]}}", 4, "an index of at most 2147483647", "number '99999999999'")]
    [DataRow("{{a[\"x\"}}", 7, "']'", "'}}'")]
    [DataRow("{{a[0 1]}}", 6, "']'", "number '1'")]
    [DataRow("{{../}}", 5, "a path segment (an identifier, '[' or '@index', '@first', '@last')", "'}}'")]
    [DataRow("{{../.}}", 5, "a path segment (an identifier, '[' or '@index', '@first', '@last')", "'.'")]
    [DataRow("{{@foo}}", 2, "'@index', '@first' or '@last'", "'@foo'")]
    [DataRow("{{@Index}}", 2, "'@index', '@first' or '@last'", "'@Index'")]
    [DataRow("{{@index.x}}", 8, "'|' or '}}'", "'.'")]
    [DataRow("{{@first[0]}}", 8, "'|' or '}}'", "'['")]
    [DataRow("{{a | }}", 6, "a filter name", "'}}'")]
    [DataRow("{{a | 5}}", 6, "a filter name", "number '5'")]
    [DataRow("{{a | f g}}", 8, "'(', '|' or '}}'", "identifier 'g'")]
    [DataRow("{{a | f()}}", 8, "a string or number argument", "')'")]
    [DataRow("{{a | f(1,}}", 10, "a string or number argument", "'}}'")]
    [DataRow("{{a | f(b)}}", 8, "a string or number argument", "identifier 'b'")]
    [DataRow("{{a | f(1 2)}}", 10, "',' or ')'", "number '2'")]
    [DataRow("{{a | f(1}}", 9, "',' or ')'", "'}}'")]
    [DataRow("{{a | f(1) g}}", 11, "'|' or '}}'", "identifier 'g'")]
    [DataRow("{{a | f(1.}}", 9, "',' or ')'", "'.'")]
    [DataRow("{{a | f(1e5)}}", 9, "',' or ')'", "identifier 'e5'")]
    [DataRow("{{a | f(79228162514264337593543950336)}}", 8, "a number within the range of a decimal", "number '79228162514264337593543950336'")]
    [DataRow("{{#}}", 3, "'each' or 'if'", "'}}'")]
    [DataRow("{{#foo a}}", 3, "'each' or 'if'", "identifier 'foo'")]
    [DataRow("{{#else}}", 3, "'each' or 'if'", "identifier 'else'")]
    [DataRow("{{#Each a}}", 3, "'each' or 'if'", "identifier 'Each'")]
    [DataRow("{{# 1}}", 4, "'each' or 'if'", "number '1'")]
    [DataRow("{{#each}}", 7, "a path (an identifier, '[', '../' or '@index', '@first', '@last')", "'}}'")]
    [DataRow("{{#each a b}}", 10, "'.', '[' or '}}'", "identifier 'b'")]
    [DataRow("{{#each a | upper}}", 10, "'.', '[' or '}}'", "'|'")]
    [DataRow("{{#if @first x}}", 13, "'}}'", "identifier 'x'")]
    [DataRow("{{#if a", 7, "'.', '[' or '}}'", "end of input")]
    [DataRow("{{/}}", 3, "'each' or 'if'", "'}}'")]
    [DataRow("{{/foo}}", 3, "'each' or 'if'", "identifier 'foo'")]
    [DataRow("{{/each x}}", 8, "'}}'", "identifier 'x'")]
    [DataRow("{{/if", 5, "'}}'", "end of input")]
    [DataRow("{{else x}}", 7, "'}}'", "identifier 'x'")]
    [DataRow("{{else if a}}", 7, "'}}'", "identifier 'if'")]
    [DataRow("{{else | upper}}", 7, "'}}'", "'|'")]
    [DataRow("{{a}}{{", 7, "a path, '#', '/' or 'else'", "end of input")]
    public void Parse_Malformed_ReportsOffsetAndExpectedToken(string source, int offset, string expected, string found)
    {
        BindingSyntaxException exception = Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse(source));

        Assert.AreEqual(offset, exception.Offset, exception.Message);
        Assert.AreEqual(expected, exception.Expected, exception.Message);
        Assert.AreEqual(found, exception.Found, exception.Message);
        StringAssert.Contains(exception.Message, "offset " + offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
        StringAssert.Contains(exception.Message, "expected " + expected);
        StringAssert.Contains(exception.Message, "found " + found);

        // Fragment parsing reports the same tag-level error.
        BindingSyntaxException fragment = Assert.Throws<BindingSyntaxException>(() => BindingParser.ParseFragment(source));
        Assert.AreEqual(offset, fragment.Offset);
    }

    [TestMethod]
    [DataRow("{{a | f(\"x}}", 12, "the closing quote '\"'", "end of input", 8)]
    [DataRow("{{a | f('x}}", 12, "the closing quote \"'\"", "end of input", 8)]
    [DataRow("{{a | f(\"x\\", 11, "the closing quote '\"'", "end of input", 8)]
    [DataRow("{{a | f(\"\\n\")}}", 9, "an escape sequence (\\\\, \\\" or \\')", "the escape '\\n'", 8)]
    [DataRow("{{a[\"x\\q\"]}}", 6, "an escape sequence (\\\\, \\\" or \\')", "the escape '\\q'", 4)]
    public void Parse_BadString_ReportsOffsetAndWhereItStarted(string source, int offset, string expected, string found, int start)
    {
        BindingSyntaxException exception = Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse(source));

        Assert.AreEqual(offset, exception.Offset, exception.Message);
        Assert.AreEqual(expected, exception.Expected, exception.Message);
        Assert.AreEqual(found, exception.Found, exception.Message);
        Assert.AreEqual(start, exception.RelatedOffset, exception.Message);
    }

    [TestMethod]
    public void Parse_ControlCharacterInTag_IsDescribedByCodePoint()
    {
        BindingSyntaxException exception = Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse("{{a\u0001}}"));

        Assert.AreEqual(3, exception.Offset);
        Assert.AreEqual("character U+0001", exception.Found);
    }

    [TestMethod]
    public void Parse_LoneSurrogateAndSurrogatePairInTag_AreReported()
    {
        BindingSyntaxException lone = Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse("{{\ud800}}"));
        BindingSyntaxException pair = Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse("{{\U0001F600}}"));

        Assert.AreEqual("character U+D800", lone.Found);
        Assert.AreEqual("character '\U0001F600'", pair.Found);
    }

    [TestMethod]
    public void Parse_LongIdentifierInMessage_IsTruncated()
    {
        string name = new('x', 500);

        BindingSyntaxException exception = Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse("{{a " + name + "}}"));

        Assert.IsLessThan(200, exception.Message.Length);
    }

    // ---- Syntax errors: blocks ----

    [TestMethod]
    [DataRow("{{#each a}}x", 12, "'{{/each}}'", "end of input", 0)]
    [DataRow("{{#if a}}{{#each b}}{{/each}}", 29, "'{{/if}}'", "end of input", 0)]
    [DataRow("{{#if a}}{{else}}x", 18, "'{{/if}}'", "end of input", 0)]
    [DataRow("{{#each a}}{{/if}}", 11, "'{{/each}}'", "'{{/if}}'", 0)]
    [DataRow("{{#if a}}{{#each b}}{{/if}}{{/each}}", 20, "'{{/each}}'", "'{{/if}}'", 9)]
    [DataRow("{{/each}}", 0, "an open '{{#each}}' block", "'{{/each}}'", null)]
    [DataRow("x{{/if}}", 1, "an open '{{#if}}' block", "'{{/if}}'", null)]
    [DataRow("{{#each a}}{{/each}}{{/each}}", 20, "an open '{{#each}}' block", "'{{/each}}'", null)]
    [DataRow("{{else}}", 0, "an enclosing '{{#if}}' block", "'{{else}}'", null)]
    [DataRow("{{#each a}}{{else}}{{/each}}", 11, "an enclosing '{{#if}}' block", "'{{else}}' inside '{{#each}}'", 0)]
    [DataRow("{{#if a}}{{else}}{{else}}{{/if}}", 17, "'{{/if}}'", "a second '{{else}}'", 0)]
    [DataRow("{{#if a}}{{#each b}}{{else}}{{/each}}{{/if}}", 20, "an enclosing '{{#if}}' block", "'{{else}}' inside '{{#each}}'", 9)]
    public void Parse_UnbalancedBlocks_ReportOffsetAndExpectedTag(string source, int offset, string expected, string found, int? related)
    {
        BindingSyntaxException exception = Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse(source));

        Assert.AreEqual(offset, exception.Offset, exception.Message);
        Assert.AreEqual(expected, exception.Expected, exception.Message);
        Assert.AreEqual(found, exception.Found, exception.Message);
        Assert.AreEqual(related, exception.RelatedOffset, exception.Message);
        if (related is { } value)
        {
            StringAssert.Contains(exception.Message, "related to offset " + value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void Parse_SecondElseAfterNestedIf_IsAccepted()
    {
        // The else of an outer if is still available after an inner if closed.
        IReadOnlyList<BindingNode> nodes = BindingParser.Parse("{{#if a}}{{#if b}}{{else}}{{/if}}{{else}}{{/if}}");

        Assert.HasCount(6, nodes);
    }

    // ---- Nesting limit ----

    [TestMethod]
    public void Parse_DefaultNestingLimit_AllowsSixteenLevels()
    {
        string source = Nested(16);

        Assert.HasCount(32, BindingParser.Parse(source));
    }

    [TestMethod]
    public void Parse_NestingBeyondDefaultLimit_ThrowsResourceLimitExceeded()
    {
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => BindingParser.Parse(Nested(17)));

        Assert.AreEqual(BindingParser.NestingLimitName, exception.LimitId.Name);
        Assert.AreEqual(16, exception.ConfiguredValue);
        Assert.AreEqual(17, exception.ObservedValue);
    }

    [TestMethod]
    public void Parse_CustomNestingLimit_IsHonoured()
    {
        Assert.HasCount(4, BindingParser.Parse(Nested(2), 2));
        Assert.Throws<ResourceLimitExceededException>(() => BindingParser.Parse(Nested(3), 2));
        Assert.Throws<ResourceLimitExceededException>(() => BindingParser.Parse("{{#if a}}{{/if}}", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BindingParser.Parse("x", -1));
    }

    [TestMethod]
    public void Parse_SiblingBlocks_DoNotCountAsNesting()
    {
        string source = string.Concat(Enumerable.Repeat("{{#if a}}{{/if}}", 1000));

        Assert.HasCount(2000, BindingParser.Parse(source, 1));
    }

    [TestMethod]
    public void Parse_VeryDeepNesting_DoesNotOverflowTheStack()
    {
        string source = Nested(50_000);

        IReadOnlyList<BindingNode> nodes = BindingParser.Parse(source, 100_000);

        Assert.HasCount(100_000, nodes);
        Assert.AreEqual(source, BindingParser.Format(nodes));
    }

    [TestMethod]
    public void ParseFragment_DoesNotApplyTheNestingLimit()
    {
        Assert.HasCount(40, BindingParser.ParseFragment(Nested(20)));
    }

    [TestMethod]
    public void Parse_NullInput_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => BindingParser.Parse(null!));
        Assert.Throws<ArgumentNullException>(() => BindingParser.ParseFragment(null!));
    }

    // ---- Language limits: nothing but the listed constructs ----

    [TestMethod]
    [DataRow("{{#unless a}}x{{/unless}}")]
    [DataRow("{{#with a}}x{{/with}}")]
    [DataRow("{{> partial}}")]
    [DataRow("{{! comment }}")]
    [DataRow("{{{raw}}}")]
    [DataRow("{{&raw}}")]
    [DataRow("{{this}}.x{{.}}")]
    [DataRow("{{a || b}}")]
    [DataRow("{{a ?? b}}")]
    [DataRow("{{a + 1}}")]
    [DataRow("{{a = 1}}")]
    [DataRow("{{a(1)}}")]
    [DataRow("{{(a)}}")]
    [DataRow("{{a, b}}")]
    [DataRow("{{a | f(g(1))}}")]
    [DataRow("{{a | f(true)}}")]
    [DataRow("{{a | f(null)}}")]
    [DataRow("{{a | f(1e3)}}")]
    [DataRow("{{a | f(@index)}}")]
    [DataRow("{{a | f(b.c)}}")]
    [DataRow("{{ new System.Object() }}")]
    [DataRow("{{ System.IO.File.Delete(\"x\") }}")]
    [DataRow("{{ ${env:PATH} }}")]
    [DataRow("{{ `rm -rf` }}")]
    [DataRow("{{#each a as |x|}}{{/each}}")]
    [DataRow("{{#if a == b}}{{/if}}")]
    [DataRow("{{#if a | upper}}{{/if}}")]
    [DataRow("{{#if (a)}}{{/if}}")]
    [DataRow("{{@index | upper}} {{@index.x}}")]
    public void Parse_ConstructsOutsideTheLanguage_AreSyntaxErrors(string source)
    {
        Assert.Throws<BindingSyntaxException>(() => BindingParser.Parse(source));
    }

    // ---- Fuzz ----

    [TestMethod]
    public void Parse_RandomInput_ThrowsOnlyBindingSyntaxException()
    {
        string[] pieces =
        [
            "{{", "}}", "{", "}", "\\", "\\{{", "#", "/", "|", ".", "..", "../", "[", "]", "(", ")", ",", "@", "@index",
            "@first", "@last", "each", "if", "else", "#each ", "#if ", "/each", "/if", "\"", "'", "\"x\"", "'y'", "0", "12",
            "-3", "1.5", "a", "b2", "_c", " ", "\n", "\t", "x.y", "[0]", "[\"k\"]", "f(1)", "| upper", "\u00e9", "\ud800",
            "\U0001F600", "\0", "$", "=", "+", "?", "!",
        ];
        var random = new Random(20261211);
        var builder = new StringBuilder();
        int parsed = 0;
        for (int iteration = 0; iteration < 20_000; iteration++)
        {
            builder.Clear();
            int count = random.Next(0, 24);
            for (int i = 0; i < count; i++)
            {
                builder.Append(pieces[random.Next(pieces.Length)]);
            }

            string source = builder.ToString();
            AssertParseBehaviour(source, ref parsed);
        }

        // Make sure the generator produces a healthy share of valid templates, not only errors.
        Assert.IsGreaterThan(500, parsed);
    }

    [TestMethod]
    public void Parse_RandomCharacters_ThrowsOnlyBindingSyntaxException()
    {
        var random = new Random(7);
        char[] alphabet = "{{}}{{}}\\#/|.[]()\",' @abcif0123-_\n\u00e9\ud800\udc00".ToCharArray();
        int parsed = 0;
        for (int iteration = 0; iteration < 20_000; iteration++)
        {
            int length = random.Next(0, 40);
            char[] chars = new char[length];
            for (int i = 0; i < length; i++)
            {
                chars[i] = alphabet[random.Next(alphabet.Length)];
            }

            AssertParseBehaviour(new string(chars), ref parsed);
        }

        Assert.IsGreaterThan(100, parsed);
    }

    [TestMethod]
    public void Parse_EveryPrefixOfAComplexTemplate_ThrowsOnlyBindingSyntaxException()
    {
        const string Source = "A\\{{ {{#each a.b[0][\"x y\"]}}{{ ../c | f(\"s}}\", -1.5) | upper }}{{#if @first}}1{{else}}2{{/if}}{{/each}} z";
        int parsed = 0;
        for (int length = 0; length <= Source.Length; length++)
        {
            AssertParseBehaviour(Source.Substring(0, length), ref parsed);
        }

        Assert.IsGreaterThan(0, parsed);
        Assert.HasCount(10, BindingParser.Parse(Source));
    }

    private static void AssertParseBehaviour(string source, ref int parsed)
    {
        try
        {
            IReadOnlyList<BindingNode> nodes = BindingParser.Parse(source);
            parsed++;
            AssertTiles(source, nodes);

            // Printing is canonical: it parses back to the same nodes, and printing again changes nothing.
            string formatted = BindingParser.Format(nodes);
            IReadOnlyList<BindingNode> reparsed = BindingParser.Parse(formatted);
            Assert.AreEqual(formatted, BindingParser.Format(reparsed));
            Assert.HasCount(nodes.Count, reparsed);
            for (int i = 0; i < nodes.Count; i++)
            {
                Assert.AreEqual(nodes[i].Kind, reparsed[i].Kind);
                Assert.AreEqual(nodes[i].ToString(), reparsed[i].ToString());
            }
        }
        catch (BindingSyntaxException exception)
        {
            Assert.IsGreaterThanOrEqualTo(0, exception.Offset);
            Assert.IsLessThanOrEqualTo(source.Length, exception.Offset, source);
            Assert.IsNotNull(exception.Expected);
            if (exception.RelatedOffset is { } related)
            {
                Assert.IsGreaterThanOrEqualTo(0, related);
                Assert.IsLessThanOrEqualTo(source.Length, related);
            }
        }
        catch (ResourceLimitExceededException)
        {
            // Allowed: only for blocks nested deeper than the limit.
            Assert.Fail("Unexpected nesting limit for: " + source);
        }
    }

    private static void AssertTiles(string source, IReadOnlyList<BindingNode> nodes)
    {
        int position = 0;
        foreach (BindingNode node in nodes)
        {
            Assert.AreEqual(position, node.Offset, source);
            Assert.IsGreaterThan(0, node.Length, source);
            position = node.End;
        }

        Assert.AreEqual(source.Length, position, source);
    }

    private static string Nested(int depth)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            builder.Append("{{#if a}}");
        }

        for (int i = 0; i < depth; i++)
        {
            builder.Append("{{/if}}");
        }

        return builder.ToString();
    }

    private static T Single<T>(IReadOnlyList<BindingNode> nodes)
        where T : BindingNode
    {
        Assert.HasCount(1, nodes);
        return (T)nodes[0];
    }

    private static BindingValueNode ParseValue(string source)
    {
        return Single<BindingValueNode>(BindingParser.Parse(source));
    }

    private static BindingBlockOpenNode ParseOpen(string source)
    {
        return (BindingBlockOpenNode)BindingParser.Parse(source)[0];
    }
}
