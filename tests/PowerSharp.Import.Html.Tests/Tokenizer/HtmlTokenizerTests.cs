// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Tokenizer;

/// <summary>
/// Tests of <see cref="HtmlTokenizer"/> (T31.24.02, FR-IMP-342, FR-IMP-343, FR-IMP-345): the transitions of the states of WHATWG HTML 13.2.5 and their error
/// recovery. Each expected token list and parse error code was worked out by hand from the state descriptions of the standard, not from the code under test.
/// </summary>
/// <remarks>
/// Tokens are written as <c>"text"</c>, <c>&lt;name a="v"&gt;</c> (with <c>/&gt;</c> when self-closing), <c>&lt;/name&gt;</c>, <c>&lt;!--data--&gt;</c>,
/// <c>DOCTYPE(name,public,system,quirks)</c> with <c>null</c> for a missing value, and <c>PI(target,data)</c>, joined by <c>|</c>. Parse errors are their codes in
/// the standard, joined by commas.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-342")]
[Requirement("FR-IMP-343")]
[Requirement("FR-IMP-345")]
public sealed class HtmlTokenizerTests
{
    private static (string Tokens, string Errors) Run(
        string input,
        HtmlTokenizerState state = HtmlTokenizerState.Data,
        string? lastStartTag = null,
        bool foreign = false,
        bool switches = true)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var errors = new List<HtmlParseErrorEntry>();
        var tokenizer = new HtmlTokenizer(input, HtmlImportLimits.Default, guard, errors)
        {
            State = state,
            LastStartTagName = lastStartTag,
            InForeignContent = foreign,
            SwitchesContentStates = switches,
        };
        var tokens = new List<string>();
        for (HtmlToken token = tokenizer.Next(); token.Kind != HtmlTokenKind.EndOfFile; token = tokenizer.Next())
        {
            tokens.Add(Format(token));
        }

        Assert.AreEqual(errors.Count, tokenizer.ParseErrorCount);
        return (string.Join("|", tokens), string.Join(",", errors.Select(static e => Code(e.Error))));
    }

    private static string Format(HtmlToken token)
    {
        switch (token.Kind)
        {
            case HtmlTokenKind.Character:
                return "\"" + token.Data + "\"";
            case HtmlTokenKind.StartTag:
                StringBuilder builder = new StringBuilder("<").Append(token.Name);
                foreach (HtmlAttribute attribute in token.Attributes)
                {
                    builder.Append(' ').Append(attribute.Name).Append("=\"").Append(attribute.Value).Append('"');
                }

                return builder.Append(token.SelfClosing ? "/>" : ">").ToString();
            case HtmlTokenKind.EndTag:
                return "</" + token.Name + (token.SelfClosing ? "/>" : ">");
            case HtmlTokenKind.Comment:
                return "<!--" + token.Data + "-->";
            case HtmlTokenKind.Doctype:
                return "DOCTYPE(" + (token.Name ?? "null") + "," + (token.PublicIdentifier ?? "null") + "," + (token.SystemIdentifier ?? "null") + ","
                    + (token.ForceQuirks ? "quirks" : "no-quirks") + ")";
            case HtmlTokenKind.ProcessingInstruction:
                return "PI(" + token.Name + "," + token.Data + ")";
            default:
                throw new AssertFailedException("Unexpected token kind " + token.Kind);
        }
    }

    // The code of a parse error in the standard: the words of the enum member, lowercased and joined by hyphens.
    private static string Code(HtmlParseError error)
    {
        string name = error.ToString();
        var builder = new StringBuilder();
        foreach (char c in name)
        {
            if (char.IsUpper(c) && builder.Length > 0)
            {
                builder.Append('-');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    private static void AssertTokens(string input, string expectedTokens, string expectedErrors = "")
    {
        (string tokens, string errors) = Run(input);
        Assert.AreEqual(expectedTokens, tokens, "tokens of " + input);
        Assert.AreEqual(expectedErrors, errors, "errors of " + input);
    }

    // ------------------------------------------------------------------ data state, tag open, end tag open, tag name

    [TestMethod]
    public void Data_TextAndTags_AreSeparateTokens()
    {
        AssertTokens("Hi <b>there</b>!", "\"Hi \"|<b>|\"there\"|</b>|\"!\"");
    }

    [TestMethod]
    public void Data_EmptyInput_IsOnlyTheEndOfFile()
    {
        AssertTokens(string.Empty, string.Empty);
    }

    [TestMethod]
    public void Data_Newlines_AreNormalizedToLineFeeds()
    {
        AssertTokens("a\r\nb\rc\n\r", "\"a\nb\nc\n\n\"");
    }

    [TestMethod]
    public void Data_Null_IsEmittedWithAnError()
    {
        AssertTokens("a\0b", "\"a\0b\"", "unexpected-null-character");
    }

    [TestMethod]
    public void TagOpen_InvalidFirstCharacter_IsText()
    {
        AssertTokens("a < b <3", "\"a < b <3\"", "invalid-first-character-of-tag-name,invalid-first-character-of-tag-name");
    }

    [TestMethod]
    public void TagOpen_EndOfFile_EmitsTheLessThanSign()
    {
        AssertTokens("a<", "\"a<\"", "eof-before-tag-name");
    }

    [TestMethod]
    public void EndTagOpen_GreaterThanSign_IsDropped()
    {
        AssertTokens("a</>b", "\"ab\"", "missing-end-tag-name");
    }

    [TestMethod]
    public void EndTagOpen_EndOfFile_EmitsLessThanSignAndSolidus()
    {
        AssertTokens("</", "\"</\"", "eof-before-tag-name");
    }

    [TestMethod]
    public void EndTagOpen_NonLetter_IsABogusComment()
    {
        AssertTokens("</3 x>y", "<!--3 x-->|\"y\"", "invalid-first-character-of-tag-name");
    }

    [TestMethod]
    public void TagName_IsAsciiLowercased()
    {
        AssertTokens("<DiV></SPAN><\u00C4b>", "<div>|</span>|\"<\u00C4b>\"", "invalid-first-character-of-tag-name");
    }

    [TestMethod]
    public void TagName_NonAsciiAfterTheFirstLetter_IsKeptAsIs()
    {
        AssertTokens("<a\u00C4B>", "<a\u00C4b>");
    }

    [TestMethod]
    public void TagName_Null_BecomesReplacementCharacter()
    {
        AssertTokens("<a\0b>", "<a\uFFFDb>", "unexpected-null-character");
    }

    [TestMethod]
    public void TagName_EndOfFile_DropsTheTag()
    {
        AssertTokens("x<div", "\"x\"", "eof-in-tag");
    }

    [TestMethod]
    public void Tag_WhitespaceKinds_SeparateTheNameFromAttributes()
    {
        AssertTokens("<a\tb\nc\fd\re  f>", "<a b=\"\" c=\"\" d=\"\" e=\"\" f=\"\">");
    }

    // ------------------------------------------------------------------ attributes

    [TestMethod]
    public void Attributes_AllValueForms_AreRead()
    {
        AssertTokens(
            "<a HREF=x Title='t' data-x=\"1 2\" checked>",
            "<a href=\"x\" title=\"t\" data-x=\"1 2\" checked=\"\">");
    }

    [TestMethod]
    public void Attributes_SpacesAroundTheEqualsSign_AreSkipped()
    {
        AssertTokens("<a b = \"c\" d\n=\ne >", "<a b=\"c\" d=\"e\">");
    }

    [TestMethod]
    public void Attributes_Duplicate_FirstWins()
    {
        AssertTokens("<a x=1 X=2 y x=3>", "<a x=\"1\" y=\"\">", "duplicate-attribute,duplicate-attribute");
    }

    [TestMethod]
    public void Attributes_EqualsSignBeforeName_StartsTheName()
    {
        AssertTokens("<a =b>", "<a =b=\"\">", "unexpected-equals-sign-before-attribute-name");
    }

    [TestMethod]
    public void Attributes_QuoteOrLessThanInName_IsKept()
    {
        AssertTokens("<a b\"c<d=e>", "<a b\"c<d=\"e\">", "unexpected-character-in-attribute-name,unexpected-character-in-attribute-name");
    }

    [TestMethod]
    public void Attributes_NullInNameAndValue_BecomesReplacementCharacter()
    {
        AssertTokens("<a b\0=\"\0\" c='\0' d=\0>", "<a b\uFFFD=\"\uFFFD\" c=\"\uFFFD\" d=\"\uFFFD\">", "unexpected-null-character,unexpected-null-character,unexpected-null-character,unexpected-null-character");
    }

    [TestMethod]
    public void Attributes_UnexpectedCharacterInUnquotedValue_IsKept()
    {
        AssertTokens("<a b=c\"d'e<f=g`h>", "<a b=\"c\"d'e<f=g`h\">", string.Join(",", Enumerable.Repeat("unexpected-character-in-unquoted-attribute-value", 5)));
    }

    [TestMethod]
    public void Attributes_MissingValue_IsEmpty()
    {
        AssertTokens("<a b=>", "<a b=\"\">", "missing-attribute-value");
    }

    [TestMethod]
    public void Attributes_MissingWhitespaceBetween_StillSplits()
    {
        AssertTokens("<a b=\"c\"d='e'>", "<a b=\"c\" d=\"e\">", "missing-whitespace-between-attributes");
    }

    [TestMethod]
    public void Attributes_QuotedValues_KeepNewlinesNormalizedAndOtherQuotes()
    {
        AssertTokens("<a b=\"x'\r\ny\" c='\"'>", "<a b=\"x'\ny\" c=\"\"\">");
    }

    [TestMethod]
    public void Attributes_EndOfFileInValue_DropsTheTag()
    {
        AssertTokens("<a b=\"c", string.Empty, "eof-in-tag");
        AssertTokens("<a b='c", string.Empty, "eof-in-tag");
        AssertTokens("<a b=c", string.Empty, "eof-in-tag");
        AssertTokens("<a b=", string.Empty, "eof-in-tag");
        AssertTokens("<a b", string.Empty, "eof-in-tag");
        AssertTokens("<a b ", string.Empty, "eof-in-tag");
        AssertTokens("<a b=\"c\"", string.Empty, "eof-in-tag");
    }

    [TestMethod]
    public void SelfClosing_StartTag_SetsTheFlag()
    {
        AssertTokens("<br/><img src=x />", "<br/>|<img src=\"x\"/>");
    }

    [TestMethod]
    public void SelfClosing_SolidusInsideTheTag_IsIgnored()
    {
        AssertTokens("<a/b>", "<a b=\"\">", "unexpected-solidus-in-tag");
    }

    [TestMethod]
    public void SelfClosing_EndOfFile_DropsTheTag()
    {
        AssertTokens("<a/", string.Empty, "eof-in-tag");
    }

    [TestMethod]
    public void EndTag_WithAttributesAndSolidus_ReportsBoth()
    {
        AssertTokens("</a b=c></p/>", "</a>|</p/>", "end-tag-with-attributes,end-tag-with-trailing-solidus");
    }

    [TestMethod]
    public void Attributes_BeyondTheLimit_AreDroppedWithOnePS3137PerTag()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "html");
        var guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = aggregator };
        var limits = new HtmlImportLimits { MaxAttributesPerElement = 2 };
        var tokenizer = new HtmlTokenizer("<a x=1 x=2 y=3 z=4 w=5><b p=1 q=2 r=\"3\"><c s=1 t=2>", limits, guard);

        HtmlToken a = tokenizer.Next();
        HtmlToken b = tokenizer.Next();
        HtmlToken c = tokenizer.Next();

        Assert.AreEqual("x=1,y=3", string.Join(",", a.Attributes.Select(static at => at.Name + "=" + at.Value)));
        Assert.AreEqual("p=1,q=2", string.Join(",", b.Attributes.Select(static at => at.Name + "=" + at.Value)));
        Assert.AreEqual("s=1,t=2", string.Join(",", c.Attributes.Select(static at => at.Name + "=" + at.Value)));
        Assert.AreEqual(HtmlTokenKind.EndOfFile, tokenizer.Next().Kind);
        Assert.AreEqual(2, aggregator.GetCount(DiagnosticDescriptors.HtmlStructureLimited.Code));
    }

    [TestMethod]
    public void Attributes_LimitZero_DropsEveryAttribute()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new HtmlTokenizer("<a href=\"x&amp;y\">", new HtmlImportLimits { MaxAttributesPerElement = 0 }, guard);

        HtmlToken token = tokenizer.Next();

        Assert.AreEqual("a", token.Name);
        Assert.IsEmpty(token.Attributes);
    }

    [TestMethod]
    public void Token_GetAttribute_FindsByName()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new HtmlTokenizer("<A HREF='u'>", HtmlImportLimits.Default, guard);

        HtmlToken token = tokenizer.Next();

        Assert.AreEqual("u", token.GetAttribute("href"));
        Assert.IsNull(token.GetAttribute("title"));
    }

    // ------------------------------------------------------------------ RCDATA, RAWTEXT and PLAINTEXT (FR-IMP-345)

    [TestMethod]
    [DataRow("title")]
    [DataRow("textarea")]
    public void Rcdata_TitleAndTextarea_ReadMarkupAsTextAndResolveReferences(string name)
    {
        AssertTokens(
            "<" + name + ">a<b>&amp;</p></" + name.ToUpperInvariant() + ">c",
            "<" + name + ">|\"a<b>&</p>\"|</" + name + ">|\"c\"");
    }

    [TestMethod]
    [DataRow("style")]
    [DataRow("xmp")]
    [DataRow("iframe")]
    [DataRow("noembed")]
    [DataRow("noframes")]
    [DataRow("script")]
    public void Rawtext_Elements_ReadMarkupAndReferencesAsText(string name)
    {
        AssertTokens(
            "<" + name + " a=b>x<b>&amp;</" + name + "x></" + name + " >y",
            "<" + name + " a=\"b\">|\"x<b>&amp;</" + name + "x>\"|</" + name + ">|\"y\"");
    }

    [TestMethod]
    public void Rawtext_Script_IsNotScriptData()
    {
        AssertTokens("<script><!--<script></script>--></script>", "<script>|\"<!--<script>\"|</script>|\"-->\"|</script>");
    }

    [TestMethod]
    public void Noscript_IsParsedAsMarkup()
    {
        AssertTokens("<noscript><p>x</p></noscript>", "<noscript>|<p>|\"x\"|</p>|</noscript>");
    }

    [TestMethod]
    public void Plaintext_ReadsEverythingAsText()
    {
        AssertTokens("<plaintext></plaintext><b>&amp;\0", "<plaintext>|\"</plaintext><b>&amp;\uFFFD\"", "unexpected-null-character");
    }

    [TestMethod]
    public void Rcdata_NotAnEndTag_IsText()
    {
        AssertTokens("<title>a</ b</ti</title", "<title>|\"a</ b</ti</title\"");
    }

    [TestMethod]
    public void Rcdata_LessThanSignAtTheEnd_IsText()
    {
        AssertTokens("<textarea>a<", "<textarea>|\"a<\"");
    }

    [TestMethod]
    public void Rcdata_AppropriateEndTagWithAttributes_EndsTheText()
    {
        AssertTokens("<title>x</title id=1><title>y</title/>", "<title>|\"x\"|</title>|<title>|\"y\"|</title/>", "end-tag-with-attributes,end-tag-with-trailing-solidus");
    }

    [TestMethod]
    public void Rcdata_Null_BecomesReplacementCharacter()
    {
        AssertTokens("<title>\0</title>", "<title>|\"\uFFFD\"|</title>", "unexpected-null-character");
    }

    [TestMethod]
    public void Rawtext_Null_BecomesReplacementCharacter()
    {
        AssertTokens("<style>\0</style>", "<style>|\"\uFFFD\"|</style>", "unexpected-null-character");
    }

    [TestMethod]
    public void Rawtext_SelfClosingStartTag_StillSwitches()
    {
        AssertTokens("<style/><b></style>", "<style/>|\"<b>\"|</style>");
    }

    [TestMethod]
    public void State_SetByTheCaller_WithoutLastStartTag_HasNoAppropriateEndTag()
    {
        (string tokens, string errors) = Run("a</textarea>b", HtmlTokenizerState.Rcdata);

        Assert.AreEqual("\"a</textarea>b\"", tokens);
        Assert.AreEqual(string.Empty, errors);
    }

    [TestMethod]
    public void State_SetByTheCaller_WithLastStartTag_EndsAtTheAppropriateEndTag()
    {
        Assert.AreEqual("\"a\"|</textarea>|\"b\"", Run("a</textarea>b", HtmlTokenizerState.Rcdata, "textarea").Tokens);
        Assert.AreEqual("\"<b>\"|</xmp>|<i>", Run("<b></xmp><i>", HtmlTokenizerState.Rawtext, "xmp").Tokens);
        Assert.AreEqual("\"</p><b>\"", Run("</p><b>", HtmlTokenizerState.Plaintext, "p").Tokens);
    }

    [TestMethod]
    public void ForeignContent_StartTagsDoNotSwitch()
    {
        Assert.AreEqual("<title>|<b>|</title>", Run("<title><b></title>", foreign: true).Tokens);
    }

    [TestMethod]
    public void SwitchingTurnedOff_StartTagsDoNotSwitch()
    {
        Assert.AreEqual("<style>|<b>|</style>", Run("<style><b></style>", switches: false).Tokens);
    }

    // ------------------------------------------------------------------ comments and bogus comments

    [TestMethod]
    [DataRow("<!--x-->", "<!--x-->", "")]
    [DataRow("<!---->", "<!---->", "")]
    [DataRow("<!-->", "<!---->", "abrupt-closing-of-empty-comment")]
    [DataRow("<!--->", "<!---->", "abrupt-closing-of-empty-comment")]
    [DataRow("<!--a-b-->", "<!--a-b-->", "")]
    [DataRow("<!--a--b-->", "<!--a--b-->", "")]
    [DataRow("<!--a---->", "<!--a---->", "")]
    [DataRow("<!---a-->", "<!---a-->", "")]
    [DataRow("<!--a--!>", "<!--a-->", "incorrectly-closed-comment")]
    [DataRow("<!--a--!b-->", "<!--a--!b-->", "")]
    [DataRow("<!--a--!-->", "<!--a--!-->", "")]
    [DataRow("<!--a<b-->", "<!--a<b-->", "")]
    [DataRow("<!--a<<!b-->", "<!--a<<!b-->", "")]
    [DataRow("<!--<!-->", "<!--<!-->", "")]
    [DataRow("<!--<!--->", "<!--<!--->", "nested-comment")]
    [DataRow("<!--a<!--b-->", "<!--a<!--b-->", "nested-comment")]
    [DataRow("<!--a<!-b-->", "<!--a<!-b-->", "")]
    [DataRow("<!--\0-->", "<!--\uFFFD-->", "unexpected-null-character")]
    [DataRow("<!--a\r\nb-->", "<!--a\nb-->", "")]
    public void Comment_States(string input, string expected, string errors)
    {
        AssertTokens(input, expected, errors);
    }

    [TestMethod]
    [DataRow("<!--a", "<!--a-->")]
    [DataRow("<!--a-", "<!--a-->")]
    [DataRow("<!--a--", "<!--a-->")]
    [DataRow("<!--a--!", "<!--a-->")]
    [DataRow("<!---", "<!---->")]
    [DataRow("<!--", "<!---->")]
    [DataRow("<!--<!--", "<!--<!-->")]
    public void Comment_EndOfFile_EmitsTheComment(string input, string expected)
    {
        AssertTokens(input, expected, "eof-in-comment");
    }

    [TestMethod]
    [DataRow("<!x>y", "<!--x-->|\"y\"", "incorrectly-opened-comment")]
    [DataRow("<!-x>", "<!---x-->", "incorrectly-opened-comment")]
    [DataRow("<!>", "<!---->", "incorrectly-opened-comment")]
    [DataRow("<!", "<!---->", "incorrectly-opened-comment")]
    [DataRow("<!a\0b", "<!--a\uFFFDb-->", "incorrectly-opened-comment,unexpected-null-character")]
    [DataRow("<![CDATA[x]]>", "<!--[CDATA[x]]-->", "cdata-in-html-content")]
    [DataRow("<![cdata[x]]>", "<!--[cdata[x]]-->", "incorrectly-opened-comment")]
    public void BogusComment_States(string input, string expected, string errors)
    {
        AssertTokens(input, expected, errors);
    }

    // ------------------------------------------------------------------ CDATA sections in foreign content

    [TestMethod]
    public void Cdata_InForeignContent_IsText()
    {
        (string tokens, string errors) = Run("<![CDATA[a]b]]c]]]>d<x>", foreign: true);

        Assert.AreEqual("\"a]b]]c]d\"|<x>", tokens);
        Assert.AreEqual(string.Empty, errors);
    }

    [TestMethod]
    public void Cdata_EndOfFile_ReportsAnError()
    {
        (string tokens, string errors) = Run("<![CDATA[x]", foreign: true);

        Assert.AreEqual("\"x]\"", tokens);
        Assert.AreEqual("eof-in-cdata", errors);
    }

    // ------------------------------------------------------------------ processing instructions

    [TestMethod]
    [DataRow("<?php echo 1 ?>after", "PI(php,echo 1 )|\"after\"", "")]
    [DataRow("<?target?>", "PI(target,)", "")]
    [DataRow("<?t>", "PI(t,)", "")]
    [DataRow("<?a?b>", "PI(a,?b)", "")]
    [DataRow("<?a x>y?>", "PI(a,x)|\"y?>\"", "")]
    [DataRow("<?_a-1 d??>", "PI(_a-1,d?)", "")]
    [DataRow("<?>", "<!--?-->", "invalid-first-character-of-processing-instruction-target")]
    [DataRow("<?1x>", "<!--?1x-->", "invalid-first-character-of-processing-instruction-target")]
    [DataRow("<?a.b>", "<!--?a.b-->", "invalid-processing-instruction-target")]
    [DataRow("<?xml version=\"1.0\"?>", "<!--?xml version=\"1.0\"?-->", "disallowed-processing-instruction-target")]
    [DataRow("<?XML-Stylesheet href=\"a\"?>", "<!--?XML-Stylesheet href=\"a\"?-->", "disallowed-processing-instruction-target")]
    [DataRow("<?xmlx y?>", "PI(xmlx,y)", "")]
    [DataRow("<?", "", "eof-in-processing-instruction")]
    [DataRow("<?abc", "", "eof-in-processing-instruction")]
    [DataRow("<?abc d", "", "eof-in-processing-instruction")]
    [DataRow("<?abc d?", "", "eof-in-processing-instruction")]
    public void ProcessingInstruction_States(string input, string expected, string errors)
    {
        AssertTokens(input, expected, errors);
    }

    // ------------------------------------------------------------------ DOCTYPE

    [TestMethod]
    [DataRow("<!DOCTYPE html>", "DOCTYPE(html,null,null,no-quirks)", "")]
    [DataRow("<!doctype HTML >", "DOCTYPE(html,null,null,no-quirks)", "")]
    [DataRow("<!DoCtYpE\nhtml\t>", "DOCTYPE(html,null,null,no-quirks)", "")]
    [DataRow("<!DOCTYPE>", "DOCTYPE(null,null,null,quirks)", "missing-doctype-name")]
    [DataRow("<!DOCTYPE >", "DOCTYPE(null,null,null,quirks)", "missing-doctype-name")]
    [DataRow("<!DOCTYPEhtml>", "DOCTYPE(html,null,null,no-quirks)", "missing-whitespace-before-doctype-name")]
    [DataRow("<!DOCTYPE \0x>", "DOCTYPE(\uFFFDx,null,null,no-quirks)", "unexpected-null-character")]
    [DataRow("<!DOCTYPE a\0>", "DOCTYPE(a\uFFFD,null,null,no-quirks)", "unexpected-null-character")]
    [DataRow(
        "<!DOCTYPE html PUBLIC \"-//W3C//DTD HTML 4.01//EN\" \"http://www.w3.org/TR/html4/strict.dtd\">",
        "DOCTYPE(html,-//W3C//DTD HTML 4.01//EN,http://www.w3.org/TR/html4/strict.dtd,no-quirks)",
        "")]
    [DataRow("<!DOCTYPE html public 'a' 'b'>", "DOCTYPE(html,a,b,no-quirks)", "")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\">", "DOCTYPE(html,a,null,no-quirks)", "")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\" >", "DOCTYPE(html,a,null,no-quirks)", "")]
    [DataRow("<!DOCTYPE html SYSTEM 'about:legacy-compat'>", "DOCTYPE(html,null,about:legacy-compat,no-quirks)", "")]
    [DataRow("<!DOCTYPE html SYSTEM \"a\" >", "DOCTYPE(html,null,a,no-quirks)", "")]
    [DataRow("<!DOCTYPE html PUBLIC\"x\">", "DOCTYPE(html,x,null,no-quirks)", "missing-whitespace-after-doctype-public-keyword")]
    [DataRow("<!DOCTYPE html PUBLIC'x'>", "DOCTYPE(html,x,null,no-quirks)", "missing-whitespace-after-doctype-public-keyword")]
    [DataRow("<!DOCTYPE html SYSTEM\"x\">", "DOCTYPE(html,null,x,no-quirks)", "missing-whitespace-after-doctype-system-keyword")]
    [DataRow("<!DOCTYPE html PUBLIC>", "DOCTYPE(html,null,null,quirks)", "missing-doctype-public-identifier")]
    [DataRow("<!DOCTYPE html PUBLIC >", "DOCTYPE(html,null,null,quirks)", "missing-doctype-public-identifier")]
    [DataRow("<!DOCTYPE html SYSTEM>", "DOCTYPE(html,null,null,quirks)", "missing-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html SYSTEM >", "DOCTYPE(html,null,null,quirks)", "missing-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html PUBLIC x>", "DOCTYPE(html,null,null,quirks)", "missing-quote-before-doctype-public-identifier")]
    [DataRow("<!DOCTYPE html PUBLICx>", "DOCTYPE(html,null,null,quirks)", "missing-quote-before-doctype-public-identifier")]
    [DataRow("<!DOCTYPE html SYSTEM x>", "DOCTYPE(html,null,null,quirks)", "missing-quote-before-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html SYSTEMx>", "DOCTYPE(html,null,null,quirks)", "missing-quote-before-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\" x>", "DOCTYPE(html,a,null,quirks)", "missing-quote-before-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\"x>", "DOCTYPE(html,a,null,quirks)", "missing-quote-before-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html PUBLIC \"a>", "DOCTYPE(html,a,null,quirks)", "abrupt-doctype-public-identifier")]
    [DataRow("<!DOCTYPE html PUBLIC 'a>", "DOCTYPE(html,a,null,quirks)", "abrupt-doctype-public-identifier")]
    [DataRow("<!DOCTYPE html SYSTEM \"a>", "DOCTYPE(html,null,a,quirks)", "abrupt-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html SYSTEM 'a>", "DOCTYPE(html,null,a,quirks)", "abrupt-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\"\"b\">", "DOCTYPE(html,a,b,no-quirks)", "missing-whitespace-between-doctype-public-and-system-identifiers")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\"'b'>", "DOCTYPE(html,a,b,no-quirks)", "missing-whitespace-between-doctype-public-and-system-identifiers")]
    [DataRow("<!DOCTYPE html PUBLIC \"\0\" \"\0\">", "DOCTYPE(html,\uFFFD,\uFFFD,no-quirks)", "unexpected-null-character,unexpected-null-character")]
    [DataRow("<!DOCTYPE html SYSTEM \"a\" x>", "DOCTYPE(html,null,a,no-quirks)", "unexpected-character-after-doctype-system-identifier")]
    [DataRow("<!DOCTYPE html SYSTEM \"a\" x\0>", "DOCTYPE(html,null,a,no-quirks)", "unexpected-character-after-doctype-system-identifier,unexpected-null-character")]
    [DataRow("<!DOCTYPE html foo>", "DOCTYPE(html,null,null,quirks)", "invalid-character-sequence-after-doctype-name")]
    [DataRow("<!DOCTYPE html PUBLI>", "DOCTYPE(html,null,null,quirks)", "invalid-character-sequence-after-doctype-name")]
    public void Doctype_States(string input, string expected, string errors)
    {
        AssertTokens(input, expected, errors);
    }

    [TestMethod]
    [DataRow("<!DOCTYPE", "DOCTYPE(null,null,null,quirks)")]
    [DataRow("<!DOCTYPE ", "DOCTYPE(null,null,null,quirks)")]
    [DataRow("<!DOCTYPE html", "DOCTYPE(html,null,null,quirks)")]
    [DataRow("<!DOCTYPE html ", "DOCTYPE(html,null,null,quirks)")]
    [DataRow("<!DOCTYPE html PUBLIC", "DOCTYPE(html,null,null,quirks)")]
    [DataRow("<!DOCTYPE html PUBLIC ", "DOCTYPE(html,null,null,quirks)")]
    [DataRow("<!DOCTYPE html PUBLIC \"a", "DOCTYPE(html,a,null,quirks)")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\"", "DOCTYPE(html,a,null,quirks)")]
    [DataRow("<!DOCTYPE html PUBLIC \"a\" ", "DOCTYPE(html,a,null,quirks)")]
    [DataRow("<!DOCTYPE html SYSTEM", "DOCTYPE(html,null,null,quirks)")]
    [DataRow("<!DOCTYPE html SYSTEM ", "DOCTYPE(html,null,null,quirks)")]
    [DataRow("<!DOCTYPE html SYSTEM 'a", "DOCTYPE(html,null,a,quirks)")]
    [DataRow("<!DOCTYPE html SYSTEM 'a' ", "DOCTYPE(html,null,a,quirks)")]
    public void Doctype_EndOfFile_EmitsAQuirksDoctype(string input, string expected)
    {
        AssertTokens(input, expected, "eof-in-doctype");
    }

    [TestMethod]
    public void Doctype_BogusAtEndOfFile_EmitsWithoutAnotherError()
    {
        AssertTokens("<!DOCTYPE html PUB", "DOCTYPE(html,null,null,quirks)", "invalid-character-sequence-after-doctype-name");
    }

    // ------------------------------------------------------------------ the tokenizer as a whole

    [TestMethod]
    public void Next_AfterTheEnd_ReturnsTheEndAgain()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new HtmlTokenizer("x", HtmlImportLimits.Default, guard);

        Assert.AreEqual(HtmlTokenKind.Character, tokenizer.Next().Kind);
        Assert.AreSame(HtmlToken.EndOfFile, tokenizer.Next());
        Assert.AreSame(HtmlToken.EndOfFile, tokenizer.Next());
        Assert.AreEqual(1, tokenizer.Position);
    }

    [TestMethod]
    public void Next_StopsAfterEachTag_SoTheCallerCanSwitchTheState()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new HtmlTokenizer("<x><b>", HtmlImportLimits.Default, guard) { SwitchesContentStates = false };

        Assert.AreEqual("x", tokenizer.Next().Name);
        Assert.AreEqual(3, tokenizer.Position);
        tokenizer.State = HtmlTokenizerState.Rawtext;

        Assert.AreEqual("<b>", tokenizer.Next().Data);
    }

    [TestMethod]
    public void Input_LongerThanMaxInputChars_Throws()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var limits = new HtmlImportLimits { MaxInputChars = 4 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => _ = new HtmlTokenizer("abcde", limits, guard).Position);

        Assert.AreEqual("HtmlImportLimits.MaxInputChars", exception.LimitId.Name);
        Assert.AreEqual(5, exception.ObservedValue);
    }

    [TestMethod]
    public void Input_AtMaxInputChars_IsRead()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var tokenizer = new HtmlTokenizer("abcd", new HtmlImportLimits { MaxInputChars = 4 }, guard);

        Assert.AreEqual("abcd", tokenizer.Next().Data);
    }

    [TestMethod]
    public void Cancellation_BeforeTheStart_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var cancelled = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), 1, source.Token);

        Assert.ThrowsExactly<OperationCanceledException>(() => _ = new HtmlTokenizer("<p>x", HtmlImportLimits.Default, cancelled).Position);
    }

    [TestMethod]
    public void Cancellation_DuringTokenizing_StopsTheNextCall()
    {
        using var source = new CancellationTokenSource();
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), 1, source.Token);
        string input = string.Concat(Enumerable.Repeat("<p>x", 10));

        Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            var tokenizer = new HtmlTokenizer(input, HtmlImportLimits.Default, guard);
            Assert.AreEqual("p", tokenizer.Next().Name);
            source.Cancel();
            _ = tokenizer.Next();
        });
    }

    [TestMethod]
    public void ParseErrors_AreRecordedWithTheirOffsets()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        var errors = new List<HtmlParseErrorEntry>();
        var tokenizer = new HtmlTokenizer("ab<3", HtmlImportLimits.Default, guard, errors);
        while (tokenizer.Next().Kind != HtmlTokenKind.EndOfFile)
        {
        }

        Assert.HasCount(1, errors);
        Assert.AreEqual(new HtmlParseErrorEntry(HtmlParseError.InvalidFirstCharacterOfTagName, 3), errors[0]);
    }

    [TestMethod]
    public void RandomMarkup_AlwaysEnds_WithoutExceptions()
    {
        const string Alphabet = "<>/!?-[]&#;=\"'`xXaA09 \t\0\r\nDOCTYPEPUBLICSYSTEMCDATAamplt\u00A0\uD800";
        var random = new Random(31_24_02);
        HtmlTokenizerState[] states = [HtmlTokenizerState.Data, HtmlTokenizerState.Rcdata, HtmlTokenizerState.Rawtext, HtmlTokenizerState.Plaintext, HtmlTokenizerState.CdataSection];
        for (int i = 0; i < 5_000; i++)
        {
            char[] chars = new char[random.Next(0, 48)];
            for (int j = 0; j < chars.Length; j++)
            {
                chars[j] = Alphabet[random.Next(Alphabet.Length)];
            }

            var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            var tokenizer = new HtmlTokenizer(chars, new HtmlImportLimits { MaxAttributesPerElement = 3 }, guard)
            {
                State = states[i % states.Length],
                InForeignContent = i % 2 == 0,
                LastStartTagName = "a",
            };
            int tokens = 0;
            while (tokenizer.Next().Kind != HtmlTokenKind.EndOfFile)
            {
                tokens++;
                Assert.IsLessThanOrEqualTo(chars.Length, tokens, new string(chars));
            }

            Assert.AreEqual(chars.Length, tokenizer.Position, new string(chars));
        }
    }

    [TestMethod]
    public void LongText_IsOneCharacterToken()
    {
        string text = new('x', 100_000);
        (string tokens, _) = Run(text + "<p>" + text);

        Assert.AreEqual("\"" + text + "\"|<p>|\"" + text + "\"", tokens);
    }

    [TestMethod]
    public void Tokens_AreDeterministic()
    {
        const string Input = "<!DOCTYPE html><html lang=en><title>T &amp; t</title><p class=a>x&nbsp;y<!--c--><br/></p>";
        string expected = "DOCTYPE(html,null,null,no-quirks)|<html lang=\"en\">|<title>|\"T & t\"|</title>|<p class=\"a\">|\"x\u00A0y\"|<!--c-->|<br/>|</p>";

        Assert.AreEqual(expected, Run(Input).Tokens);
        Assert.AreEqual(expected, Run(Input).Tokens);
        Assert.AreEqual(string.Empty, Run(Input).Errors);
    }
}
