// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Templating;

/// <summary>
/// Tests of the lexer and the parser of the template language (T30.12.01, FR-WEB-201, FR-WEB-203, spec 30 section 6.9): every construct of the
/// grammar, the malformed tags with the line and column of each problem, the limits (<c>PS3016</c>) and the guarantee that no text overflows the
/// stack or makes the parser throw. Expected trees, positions and messages are written out by hand from the grammar; <see cref="Dump"/> is a
/// separate rendering of the tree in the test, not the canonical writer of the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-201")]
[Requirement("FR-WEB-203")]
public sealed class TemplateParserTests
{
    private static readonly DiagnosticCode s_ps3015 = DiagnosticCode.Parse("PS3015");
    private static readonly DiagnosticCode s_ps3016 = DiagnosticCode.Parse("PS3016");

    // ------------------------------------------------------------------ helpers

    private static ParsedTemplate Parse(string text)
    {
        bool ok = TemplateParser.TryParse("test.html", text, out ParsedTemplate? template, out TemplateSyntaxError? error);
        Assert.IsTrue(ok, error?.ToString());
        Assert.IsNull(error);
        Assert.IsNotNull(template);
        return template;
    }

    private static TemplateSyntaxError Fail(string text, TemplateParseLimits? limits = null)
    {
        bool ok = TemplateParser.TryParse("test.html", text, limits ?? TemplateParseLimits.Default, out ParsedTemplate? template, out TemplateSyntaxError? error);
        Assert.IsFalse(ok, "The template should not parse: " + text);
        Assert.IsNull(template);
        Assert.IsNotNull(error);
        return error;
    }

    // The tree as a compact line, rendered independently of ParsedTemplate.ToCanonicalString.
    private static string Dump(ImmutableArray<TemplateNode> nodes)
    {
        var parts = new List<string>();
        foreach (TemplateNode node in nodes)
        {
            switch (node)
            {
                case TextNode text:
                    parts.Add("\"" + text.Text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal) + "\"");
                    break;
                case CommentNode comment:
                    parts.Add("!\"" + comment.Text.Replace("\n", "\\n", StringComparison.Ordinal) + "\"");
                    break;
                case ValueNode value:
                    parts.Add((value.IsRaw ? "R[" : "V[") + (value.Helper == TemplateHelper.None ? string.Empty : value.Helper + " ") + DumpPath(value.Path) + "]");
                    break;
                case PartialNode partial:
                    parts.Add("P[" + partial.Name + "]");
                    break;
                case SectionNode section:
                    string body = "S[" + section.SectionKind + " " + DumpPath(section.Path) + "]{" + Dump(section.Body) + "}";
                    parts.Add(section.HasElse ? body + "else{" + Dump(section.ElseBody) + "}" : body);
                    break;
                default:
                    Assert.Fail("Unknown node type " + node.GetType().Name);
                    break;
            }
        }

        return string.Join(",", parts);
    }

    private static string DumpPath(TemplatePath path)
    {
        return path.Root + ":" + string.Join('.', path.Segments);
    }

    private static string Nest(int depth, string open, string close)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            sb.Append(open);
        }

        for (int i = 0; i < depth; i++)
        {
            sb.Append(close);
        }

        return sb.ToString();
    }

    // ------------------------------------------------------------------ text and values

    [TestMethod]
    public void Parse_EmptyTemplate_HasNoNodes()
    {
        ParsedTemplate template = Parse(string.Empty);

        Assert.AreEqual("test.html", template.Key);
        Assert.IsEmpty(template.Nodes);
    }

    [TestMethod]
    public void Parse_PlainText_IsOneTextNodeWithItsPosition()
    {
        ParsedTemplate template = Parse("<p>Hello</p>");

        Assert.AreEqual("\"<p>Hello</p>\"", Dump(template.Nodes));
        Assert.AreEqual(new TemplatePosition(0, 1, 1), template.Nodes[0].Position);
    }

    [TestMethod]
    [DataRow("{ a } {b} } {", "\"{ a } {b} } {\"")]
    [DataRow("}}", "\"}}\"")]
    [DataRow("a}}b", "\"a}}b\"")]
    [DataRow("{x}", "\"{x}\"")]
    public void Parse_SingleBracesAndClosers_AreText(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    [TestMethod]
    public void Parse_TextAroundATag_KeepsTheWhiteSpaceAndTheOffsets()
    {
        ParsedTemplate template = Parse("a {{x}} b");

        Assert.AreEqual("\"a \",V[Current:x],\" b\"", Dump(template.Nodes));
        Assert.AreEqual(0, template.Nodes[0].Position.Offset);
        Assert.AreEqual(new TemplatePosition(2, 1, 3), template.Nodes[1].Position);
        Assert.AreEqual(new TemplatePosition(7, 1, 8), template.Nodes[2].Position);
    }

    [TestMethod]
    [DataRow("{{title}}", "V[Current:title]")]
    [DataRow("{{ title }}", "V[Current:title]")]
    [DataRow("{{\ttitle\t}}", "V[Current:title]")]
    [DataRow("{{\r\n  deck.title\n}}", "V[Current:deck.title]")]
    [DataRow("{{this}}", "V[Current:]")]
    [DataRow("{{ this }}", "V[Current:]")]
    [DataRow("{{this.title}}", "V[Current:title]")]
    [DataRow("{{this.this}}", "V[Current:this]")]
    [DataRow("{{a.this}}", "V[Current:a.this]")]
    [DataRow("{{this.else}}", "V[Current:else]")]
    [DataRow("{{a-b_c1.D-2}}", "V[Current:a-b_c1.D-2]")]
    [DataRow("{{Z}}", "V[Current:Z]")]
    [DataRow("{{../title}}", "V[Parent:title]")]
    [DataRow("{{../a.b.c}}", "V[Parent:a.b.c]")]
    [DataRow("{{../this}}", "V[Parent:]")]
    [DataRow("{{@index}}", "V[Index:]")]
    [DataRow("{{@first}}", "V[First:]")]
    [DataRow("{{ @last }}", "V[Last:]")]
    [DataRow("{{@global.options}}", "V[Global:options]")]
    [DataRow("{{@local.slide-title}}", "V[Local:slide-title]")]
    public void Parse_ValueTag_ReadsThePathOfTheGrammar(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    [TestMethod]
    [DataRow("{{{slide.svg}}}", "R[Current:slide.svg]")]
    [DataRow("{{{ slide.svg }}}", "R[Current:slide.svg]")]
    [DataRow("{{{\n this \n}}}", "R[Current:]")]
    [DataRow("{{{../notes}}}", "R[Parent:notes]")]
    [DataRow("{{{@global.footer}}}", "R[Global:footer]")]
    public void Parse_TripleBraces_IsARawValue(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    [TestMethod]
    public void Parse_TripleBracesAfterText_ReadsTheTextThenTheRawTag()
    {
        ParsedTemplate template = Parse("a{{{x}}}b{{y}}}");

        Assert.AreEqual("\"a\",R[Current:x],\"b\",V[Current:y],\"}\"", Dump(template.Nodes));
        Assert.AreEqual(new TemplatePosition(1, 1, 2), template.Nodes[1].Position);
    }

    // ------------------------------------------------------------------ helpers

    [TestMethod]
    [DataRow("{{json a}}", "V[Json Current:a]")]
    [DataRow("{{url a.b}}", "V[Url Current:a.b]")]
    [DataRow("{{css ../a}}", "V[Css Parent:a]")]
    [DataRow("{{resource slide}}", "V[Resource Current:slide]")]
    [DataRow("{{ json   this }}", "V[Json Current:]")]
    [DataRow("{{json @index}}", "V[Json Index:]")]
    [DataRow("{{json@index}}", "V[Json Index:]")]
    [DataRow("{{json @global.x}}", "V[Json Global:x]")]
    [DataRow("{{json\nx}}", "V[Json Current:x]")]
    [DataRow("{{json json}}", "V[Json Current:json]")]
    [DataRow("{{url url.url}}", "V[Url Current:url.url]")]
    public void Parse_Helper_AppliesToThePath(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    [TestMethod]
    [DataRow("{{json}}", "V[Current:json]")]
    [DataRow("{{ url }}", "V[Current:url]")]
    [DataRow("{{css.x}}", "V[Current:css.x]")]
    [DataRow("{{resource.a.b}}", "V[Current:resource.a.b]")]
    [DataRow("{{jsonx}}", "V[Current:jsonx]")]
    [DataRow("{{json-a}}", "V[Current:json-a]")]
    [DataRow("{{else-x}}", "V[Current:else-x]")]
    [DataRow("{{else.x}}", "V[Current:else.x]")]
    public void Parse_HelperNameWithoutAnArgument_IsAnOrdinaryPath(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    // ------------------------------------------------------------------ sections

    [TestMethod]
    [DataRow("{{#each items}}x{{/each}}", "S[Each Current:items]{\"x\"}")]
    [DataRow("{{ #each items }}x{{ /each }}", "S[Each Current:items]{\"x\"}")]
    [DataRow("{{#each@global.list}}x{{/each}}", "S[Each Global:list]{\"x\"}")]
    [DataRow("{{#if ../ok}}x{{/if}}", "S[If Parent:ok]{\"x\"}")]
    [DataRow("{{#if @first}}x{{/if}}", "S[If First:]{\"x\"}")]
    [DataRow("{{#with deck.options}}x{{/with}}", "S[With Current:deck.options]{\"x\"}")]
    [DataRow("{{#with this}}{{/with}}", "S[With Current:]{}")]
    [DataRow("{{^items}}none{{/if}}", "S[Inverted Current:items]{\"none\"}")]
    [DataRow("{{ ^../items }}none{{ /if }}", "S[Inverted Parent:items]{\"none\"}")]
    public void Parse_Section_HasItsKindPathAndBody(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    [TestMethod]
    public void Parse_IfWithElse_SplitsTheBody()
    {
        Assert.AreEqual("S[If Current:a]{\"A\"}else{\"B\"}", Dump(Parse("{{#if a}}A{{else}}B{{/if}}").Nodes));
        Assert.AreEqual("S[If Current:a]{}else{}", Dump(Parse("{{#if a}}{{ else }}{{/if}}").Nodes));
        Assert.AreEqual("S[If Current:a]{\"A\"}", Dump(Parse("{{#if a}}A{{/if}}").Nodes));
    }

    [TestMethod]
    public void Parse_IfWithoutElse_HasNoElsePart()
    {
        var section = (SectionNode)Parse("{{#if a}}A{{/if}}").Nodes[0];

        Assert.IsFalse(section.HasElse);
        Assert.IsTrue(section.ElseBody.IsDefault);
    }

    [TestMethod]
    public void Parse_NestedSections_BuildATree()
    {
        const string Source = "{{#each slides}}[{{@index}}{{#if @first}}F{{else}}{{#with ../deck}}{{title}}{{/with}}{{/if}}]{{^notes}}-{{/if}}{{/each}}!";

        Assert.AreEqual(
            "S[Each Current:slides]{\"[\",V[Index:],S[If First:]{\"F\"}else{S[With Parent:deck]{V[Current:title]}},\"]\",S[Inverted Current:notes]{\"-\"}},\"!\"",
            Dump(Parse(Source).Nodes));
    }

    [TestMethod]
    public void Parse_Section_RecordsTheOpenAndCloseTagPositions()
    {
        var section = (SectionNode)Parse("{{#if a}}\n{{/if}}").Nodes[0];

        Assert.AreEqual(new TemplatePosition(0, 1, 1), section.Position);
        Assert.AreEqual(new TemplatePosition(10, 2, 1), section.ClosePosition);
        Assert.AreEqual(new TemplatePosition(6, 1, 7), section.Path.Position);
    }

    // ------------------------------------------------------------------ partials and comments

    [TestMethod]
    [DataRow("{{> header}}", "P[header]")]
    [DataRow("{{>header}}", "P[header]")]
    [DataRow("{{>   slide-notes_2  }}", "P[slide-notes_2]")]
    [DataRow("{{>\nfooter\n}}", "P[footer]")]
    public void Parse_Partial_HasItsName(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    [TestMethod]
    [DataRow("{{! hello }}", "!\" hello \"")]
    [DataRow("{{!}}", "!\"\"")]
    [DataRow("{{!-- x --}}", "!\"-- x --\"")]
    [DataRow("{{! a } b }}", "!\" a } b \"")]
    [DataRow("{{! {{x}} }}", "!\" {{x\",\" }}\"")]
    [DataRow("{{!a}}}x", "!\"a\",\"}x\"")]
    [DataRow("{{! line\nbreak }}", "!\" line\\nbreak \"")]
    [DataRow("{{ ! spaced }}", "!\" spaced \"")]
    public void Parse_Comment_EndsAtTheFirstClosingBraces(string text, string expected)
    {
        Assert.AreEqual(expected, Dump(Parse(text).Nodes));
    }

    // ------------------------------------------------------------------ positions

    [TestMethod]
    [DataRow("line1\nline2 {{x}}", 12, 2, 7)]
    [DataRow("a\r\n{{x}}", 3, 2, 1)]
    [DataRow("a\r{{x}}", 2, 2, 1)]
    [DataRow("\n\n{{x}}", 2, 3, 1)]
    [DataRow("\r\n\r\n  {{x}}", 6, 3, 3)]
    [DataRow("\n\r{{x}}", 2, 3, 1)]
    [DataRow("é€{{x}}", 2, 1, 3)]
    public void Parse_Tag_RecordsOffsetLineAndColumn(string text, int offset, int line, int column)
    {
        ParsedTemplate template = Parse(text);

        TemplateNode tag = template.Nodes[^1];
        Assert.AreEqual(new TemplatePosition(offset, line, column), tag.Position);
    }

    [TestMethod]
    public void Parse_PathAndPartial_RecordTheirOwnPositions()
    {
        ParsedTemplate template = Parse("x\n{{  json  a.b }}{{>  p}}");

        var value = (ValueNode)template.Nodes[1];
        Assert.AreEqual(new TemplatePosition(2, 2, 1), value.Position);
        Assert.AreEqual(new TemplatePosition(12, 2, 11), value.Path.Position);
        Assert.AreEqual(new TemplatePosition(18, 2, 17), template.Nodes[2].Position);
    }

    // ------------------------------------------------------------------ canonical text

    [TestMethod]
    public void ToCanonicalString_EveryConstruct_IsWrittenInItsShortestForm()
    {
        const string Source = "A{{  deck.title }}{{{slide.svg}}}{{ url  ../link }}{{!c}}{{#each  slides }}{{@index}}{{#if @first}}F{{else}}N{{/if}}{{/each}}"
            + "{{^none}}empty{{ /if }}{{>footer}}{{#with @global.opts}}{{this}}{{/with}}{{ this.else }}{{this.this}}{{json  json}}";
        const string Expected = "A{{deck.title}}{{{slide.svg}}}{{url ../link}}{{!c}}{{#each slides}}{{@index}}{{#if @first}}F{{else}}N{{/if}}{{/each}}"
            + "{{^none}}empty{{/if}}{{> footer}}{{#with @global.opts}}{{this}}{{/with}}{{this.else}}{{this.this}}{{json json}}";

        ParsedTemplate template = Parse(Source);

        Assert.AreEqual(Expected, template.ToCanonicalString());
        Assert.AreEqual(Dump(template.Nodes), Dump(Parse(Expected).Nodes));
    }

    [TestMethod]
    public void Parse_RandomMixesOfTokens_NeverThrowAndRoundTripWhenValid()
    {
        string[] pieces =
        [
            "{{", "}}", "{{{", "}}}", "#each ", "#if ", "#with ", "/each", "/if", "/with", "else", "^", ">", "!", "x", "a.b", "../", "@index",
            "@global.", "@first", "json ", "url ", " ", "\n", "\r\n", "<p>", "this", "-", "_", ".", "é", "{", "}", "{{#if a}}", "{{/if}}", "{{else}}",
            "{{#each x}}", "{{/each}}", "{{x}}", "{{{x}}}", "{{! c }}",
        ];
        var random = new Random(30_12_01);
        int accepted = 0;
        int rejected = 0;

        for (int i = 0; i < 20_000; i++)
        {
            var sb = new StringBuilder();
            int count = random.Next(0, 24);
            for (int j = 0; j < count; j++)
            {
                sb.Append(pieces[random.Next(pieces.Length)]);
            }

            string text = sb.ToString();
            if (TemplateParser.TryParse("fuzz", text, out ParsedTemplate? template, out TemplateSyntaxError? error))
            {
                accepted++;
                string canonical = template!.ToCanonicalString();
                Assert.IsTrue(TemplateParser.TryParse("fuzz", canonical, out ParsedTemplate? again, out _), "The canonical text does not parse: " + canonical);
                Assert.AreEqual(Dump(template.Nodes), Dump(again!.Nodes), text);
                Assert.AreEqual(canonical, again.ToCanonicalString());
            }
            else
            {
                rejected++;
                Assert.IsNotNull(error);
                Assert.IsGreaterThanOrEqualTo(1, error.Line);
                Assert.IsGreaterThanOrEqualTo(1, error.Column);
                Assert.IsGreaterThanOrEqualTo(0, error.Position.Offset);
                Assert.IsLessThanOrEqualTo(text.Length, error.Position.Offset, text);
                Assert.IsFalse(string.IsNullOrWhiteSpace(error.Message));
            }
        }

        Assert.IsGreaterThan(500, accepted, "The generator should produce many valid templates.");
        Assert.IsGreaterThan(500, rejected, "The generator should produce many invalid templates.");
    }

    // ------------------------------------------------------------------ malformed tags

    [TestMethod]
    [DataRow("{{", 1, 3, "Expected a path but found the end of the template.")]
    [DataRow("{{}}", 1, 3, "Expected a path but found '}}'.")]
    [DataRow("{{x", 1, 4, "Expected '}}' to end the tag but found the end of the template.")]
    [DataRow("{{x y}}", 1, 5, "Expected '}}' to end the tag but found 'y'.")]
    [DataRow("{{a b}}", 1, 5, "Expected '}}' to end the tag but found 'b'.")]
    [DataRow("ab\n  {{ 1 }}", 2, 6, "Expected a path but found '1'.")]
    [DataRow("{{x\n\n y}}", 3, 2, "Expected '}}' to end the tag but found 'y'.")]
    [DataRow("{{#foo x}}", 1, 4, "Expected 'each', 'if' or 'with' after '#' but found 'foo'.")]
    [DataRow("{{# each x}}", 1, 4, "Expected 'each', 'if' or 'with' after '#' but found a space.")]
    [DataRow("{{#}}", 1, 4, "Expected 'each', 'if' or 'with' after '#' but found '}}'.")]
    [DataRow("{{#each}}", 1, 8, "Expected a path but found '}}'.")]
    [DataRow("{{#each a b}}", 1, 11, "Expected '}}' to end the tag but found 'b'.")]
    [DataRow("{{/foo}}", 1, 4, "Expected 'each', 'if' or 'with' after '/' but found 'foo'.")]
    [DataRow("{{/ if}}", 1, 4, "Expected 'each', 'if' or 'with' after '/' but found a space.")]
    [DataRow("{{/if x}}", 1, 7, "Expected '}}' to end the tag but found 'x'.")]
    [DataRow("{{>}}", 1, 4, "Expected the name of a partial after '>' but found '}}'.")]
    [DataRow("{{> 1a}}", 1, 5, "Expected the name of a partial after '>' but found '1'.")]
    [DataRow("{{> a.b}}", 1, 6, "Expected '}}' to end the tag but found '.'.")]
    [DataRow("{{@foo}}", 1, 3, "Expected @index, @first, @last, @global.name or @local.name but found '@foo'.")]
    [DataRow("{{@}}", 1, 3, "Expected @index, @first, @last, @global.name or @local.name but found '@'.")]
    [DataRow("{{@global}}", 1, 10, "Expected '.' and a name after '@global' but found '}}'.")]
    [DataRow("{{@global.}}", 1, 11, "Expected a name after '@global.' but found '}}'.")]
    [DataRow("{{@local.a.b}}", 1, 11, "Expected '}}' to end the tag but found '.'.")]
    [DataRow("{{@index.x}}", 1, 9, "Expected '}}' to end the tag but found '.'.")]
    [DataRow("{{a..b}}", 1, 5, "Expected a name after '.' but found '.'.")]
    [DataRow("{{a.}}", 1, 5, "Expected a name after '.' but found '}}'.")]
    [DataRow("{{.a}}", 1, 3, "Expected a path but found '.'; a parent path starts with '../'.")]
    [DataRow("{{../}}", 1, 6, "Expected a path but found '}}'.")]
    [DataRow("{{../../a}}", 1, 6, "Expected a path but found '.'.")]
    [DataRow("{{-a}}", 1, 3, "Expected a path but found '-'.")]
    [DataRow("{{é}}", 1, 3, "Expected a path but found the character U+00E9.")]
    [DataRow("{{else x}}", 1, 8, "Expected '}}' after 'else' but found 'x'.")]
    [DataRow("{{{x}}", 1, 5, "Expected '}}}' to end the tag but found '}}'.")]
    [DataRow("{{{x", 1, 5, "Expected '}}}' to end the tag but found the end of the template.")]
    [DataRow("{{{ json x }}}", 1, 10, "Expected '}}}' to end the tag but found 'x'.")]
    [DataRow("{{{{x}}", 1, 4, "Expected a path but found '{'.")]
    [DataRow("{{! unclosed", 1, 1, "The comment is not closed: expected '}}' after the comment text.")]
    [DataRow("ab {{! unclosed }", 1, 4, "The comment is not closed: expected '}}' after the comment text.")]
    [DataRow("{{^}}", 1, 4, "Expected a path but found '}}'.")]
    [DataRow("{{^ x}}", 1, 4, "Expected a path but found a space.")]
    [DataRow("{{json @foo}}", 1, 8, "Expected @index, @first, @last, @global.name or @local.name but found '@foo'.")]
    [DataRow("{{json \"x\"}}", 1, 8, "Expected a path but found '\"'.")]
    [DataRow("{{json", 1, 7, "Expected a path but found the end of the template.")]
    public void Parse_MalformedTag_ReportsTheLineColumnAndMessage(string text, int line, int column, string message)
    {
        TemplateSyntaxError error = Fail(text);

        Assert.AreEqual(line, error.Line, text);
        Assert.AreEqual(column, error.Column, text);
        Assert.AreEqual(message, error.Message, text);
        Assert.AreEqual("test.html", error.Key);
        Assert.IsFalse(error.IsLimitExceeded);
        Assert.AreEqual(s_ps3015, error.Descriptor.Code);
    }

    [TestMethod]
    [DataRow("{{#each x}}", 1, 1, "The section is never closed: expected '{{/each}}' before the end of the template.")]
    [DataRow("{{#if a}}x", 1, 1, "The section is never closed: expected '{{/if}}' before the end of the template.")]
    [DataRow("{{#with a}}{{x}}", 1, 1, "The section is never closed: expected '{{/with}}' before the end of the template.")]
    [DataRow("{{^a}}", 1, 1, "The section is never closed: expected '{{/if}}' before the end of the template.")]
    [DataRow("{{#if a}}\n{{#each b}}", 2, 1, "The section is never closed: expected '{{/each}}' before the end of the template.")]
    [DataRow("{{/each}}", 1, 1, "'{{/each}}' has no open section to close.")]
    [DataRow("x{{/if}}", 1, 2, "'{{/if}}' has no open section to close.")]
    [DataRow("{{#if a}}{{/each}}", 1, 10, "Expected '{{/if}}' to close the section opened at line 1, column 1, but found '{{/each}}'.")]
    [DataRow("{{#each a}}\n  {{/if}}", 2, 3, "Expected '{{/each}}' to close the section opened at line 1, column 1, but found '{{/if}}'.")]
    [DataRow("{{#with a}}{{/each}}", 1, 12, "Expected '{{/with}}' to close the section opened at line 1, column 1, but found '{{/each}}'.")]
    [DataRow("{{^a}}{{/each}}", 1, 7, "Expected '{{/if}}' to close the section opened at line 1, column 1, but found '{{/each}}'.")]
    [DataRow("{{#if a}}{{/if}}{{/if}}", 1, 17, "'{{/if}}' has no open section to close.")]
    [DataRow("{{else}}", 1, 1, "'{{else}}' is outside any section; it belongs inside '{{#if}}'.")]
    [DataRow("{{#each a}}{{else}}{{/each}}", 1, 12, "'{{else}}' is allowed only directly inside '{{#if}}', not inside '{{#each}}'.")]
    [DataRow("{{#with a}}{{else}}{{/with}}", 1, 12, "'{{else}}' is allowed only directly inside '{{#if}}', not inside '{{#with}}'.")]
    [DataRow("{{^a}}{{else}}{{/if}}", 1, 7, "'{{else}}' is allowed only directly inside '{{#if}}', not inside '{{^path}}'.")]
    [DataRow("{{#if a}}{{else}}{{else}}{{/if}}", 1, 18, "A '{{#if}}' section has at most one '{{else}}'.")]
    [DataRow("{{#if a}}{{#each b}}{{else}}{{/each}}{{/if}}", 1, 21, "'{{else}}' is allowed only directly inside '{{#if}}', not inside '{{#each}}'.")]
    public void Parse_BadStructure_ReportsTheTagThatIsWrong(string text, int line, int column, string message)
    {
        TemplateSyntaxError error = Fail(text);

        Assert.AreEqual(line, error.Line, text);
        Assert.AreEqual(column, error.Column, text);
        Assert.AreEqual(message, error.Message, text);
        Assert.AreEqual(s_ps3015, error.Descriptor.Code);
    }

    [TestMethod]
    public void Parse_FirstErrorWins_ThePartsAfterItAreNotRead()
    {
        TemplateSyntaxError error = Fail("ok {{a}} {{ 1 }} {{ 2 }} {{#if}}");

        Assert.AreEqual(1, error.Line);
        Assert.AreEqual(13, error.Column);
    }

    [TestMethod]
    public void SyntaxError_ToString_NamesTheCodeKeyLineAndColumn()
    {
        TemplateSyntaxError error = Fail("a\n{{}}");

        Assert.AreEqual("PS3015: template 'test.html', line 2, column 3: Expected a path but found '}}'.", error.ToString());
    }

    [TestMethod]
    public void SyntaxError_Descriptor_IsTheRegisteredPs3015AndPs3016()
    {
        Assert.AreEqual("PS3015", new TemplateSyntaxError("k", default, "m").Descriptor.Code.ToString());
        Assert.AreEqual("PS3016", new TemplateSyntaxError("k", default, "m", isLimitExceeded: true).Descriptor.Code.ToString());
    }

    // ------------------------------------------------------------------ limits and hostile input

    [TestMethod]
    public void Parse_TemplateAtTheByteLimit_IsAccepted()
    {
        var limits = new TemplateParseLimits(10, 4);

        Assert.IsTrue(TemplateParser.TryParse("k", "0123456789", limits, out _, out _));
        Assert.IsTrue(TemplateParser.TryParse("k", "ééééé", limits, out _, out _), "Five two-byte characters are ten bytes.");
        Assert.IsTrue(TemplateParser.TryParse("k", "{{a}}{{b}}", limits, out _, out _));
    }

    [TestMethod]
    [DataRow("01234567890", "The template is more than 10 bytes of UTF-8; the limit is 10 bytes.")]
    [DataRow("éééééé", "The template is 12 bytes of UTF-8; the limit is 10 bytes.")]
    [DataRow("€€€€", "The template is 12 bytes of UTF-8; the limit is 10 bytes.")]
    public void Parse_TemplateOverTheByteLimit_FailsWithPs3016(string text, string message)
    {
        TemplateSyntaxError error = Fail(text, new TemplateParseLimits(10, 4));

        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(s_ps3016, error.Descriptor.Code);
        Assert.AreEqual(message, error.Message);
        Assert.AreEqual(new TemplatePosition(0, 1, 1), error.Position);
        Assert.AreEqual("test.html", error.Key);
    }

    [TestMethod]
    public void Parse_SurrogatePair_CountsAsFourBytes()
    {
        // "a" and two emoji are 1 + 4 + 4 = 9 bytes of UTF-8 (5 UTF-16 units, so counting units would not find the overrun below).
        Assert.IsTrue(TemplateParser.TryParse("k", "a😀😀", new TemplateParseLimits(10, 4), out _, out _));

        TemplateSyntaxError tight = Fail("a😀😀", new TemplateParseLimits(8, 4));

        Assert.AreEqual("The template is 9 bytes of UTF-8; the limit is 8 bytes.", tight.Message);
    }

    [TestMethod]
    public void Parse_OneMebibyteOfText_IsAcceptedAndOneByteMoreIsNot()
    {
        string max = new('a', 1024 * 1024);

        ParsedTemplate template = Parse(max);
        Assert.HasCount(1, template.Nodes);
        Assert.AreEqual(1024 * 1024, ((TextNode)template.Nodes[0]).Text.Length);

        TemplateSyntaxError error = Fail(max + "a");
        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual("The template is more than 1048576 bytes of UTF-8; the limit is 1048576 bytes.", error.Message);
    }

    [TestMethod]
    public void Parse_NestingAtTheLimit_IsAcceptedAndOneMoreFailsWithPs3016AtTheOpenTag()
    {
        Assert.IsNotNull(Parse(Nest(64, "{{#if a}}", "{{/if}}")));

        TemplateSyntaxError error = Fail(Nest(65, "{{#if a}}", "{{/if}}"));

        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(s_ps3016, error.Descriptor.Code);
        Assert.AreEqual(1, error.Line);
        Assert.AreEqual((64 * 9) + 1, error.Column);
        Assert.AreEqual("Sections are nested deeper than the limit of 64 levels.", error.Message);
    }

    [TestMethod]
    public void Parse_HostileDepth_FailsWithoutOverflowingTheStack()
    {
        string hostile = string.Concat(Enumerable.Repeat("{{#each a}}", 90_000));

        TemplateSyntaxError error = Fail(hostile);

        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(64 * 11 + 1, error.Column);
    }

    [TestMethod]
    public void Parse_DeepestAllowedNesting_ParsesAndWritesCanonicalTextWithoutRecursionTrouble()
    {
        string text = Nest(TemplateParseLimits.AbsoluteMaxNestingDepth, "{{#with a}}x", "{{/with}}");

        TemplateParser.TryParse("k", text, new TemplateParseLimits(TemplateParseLimits.DefaultMaxTemplateBytes, TemplateParseLimits.AbsoluteMaxNestingDepth), out ParsedTemplate? template, out TemplateSyntaxError? error);

        Assert.IsNull(error);
        Assert.AreEqual(text, template!.ToCanonicalString());
    }

    [TestMethod]
    public void Parse_ManyTagsAndLongComments_RunInLinearTime()
    {
        string many = string.Concat(Enumerable.Repeat("{{x}}", 100_000));
        string comments = string.Concat(Enumerable.Repeat("{{!" + new string('-', 50) + "}}", 10_000));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        ParsedTemplate first = Parse(many);
        ParsedTemplate second = Parse(comments);
        TemplateSyntaxError unclosed = Fail(string.Concat(Enumerable.Repeat("{{! a ", 10_000)));

        Assert.HasCount(100_000, first.Nodes);
        Assert.HasCount(10_000, second.Nodes);
        Assert.AreEqual(1, unclosed.Line);
        Assert.IsLessThan(10_000, watch.ElapsedMilliseconds, "Parsing took far longer than a linear scan should.");
    }

    [TestMethod]
    public void Limits_Validate_RejectsValuesOutsideTheRange()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TemplateParser.TryParse("k", "x", new TemplateParseLimits(0, 4), out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TemplateParser.TryParse("k", "x", new TemplateParseLimits(10, 0), out _, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TemplateParser.TryParse("k", "x", new TemplateParseLimits(10, 257), out _, out _));
        Assert.IsTrue(TemplateParser.TryParse("k", "x", new TemplateParseLimits(10, 256), out _, out _));
    }

    [TestMethod]
    public void TryParse_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TemplateParser.TryParse(null!, "x", out _, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => TemplateParser.TryParse("k", null!, out _, out _));
    }

    [TestMethod]
    public void Parse_LoneSurrogatesAndControls_AreTextOrReportedWithoutThrowing()
    {
        Assert.AreEqual("\"\uD800\u0000\uFFFF\"", Dump(Parse("\uD800\u0000\uFFFF").Nodes));

        TemplateSyntaxError error = Fail("{{\uD800}}");
        Assert.AreEqual("Expected a path but found the character U+D800.", error.Message);
        Assert.AreEqual(3, error.Column);

        TemplateSyntaxError nul = Fail("{{\0}}");
        Assert.AreEqual("Expected a path but found the character U+0000.", nul.Message);
        Assert.AreEqual(3, nul.Column);
    }
}
