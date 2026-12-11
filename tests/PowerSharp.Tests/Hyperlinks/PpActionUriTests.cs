// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Hyperlinks;

/// <summary>
/// Tests of the parser and formatter of <c>ppaction://</c> action strings (T07.07.02, FR-DOM-222, SR-DOM-081, spec 07
/// section 6.11).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-222")]
[Requirement("SR-DOM-081")]
public sealed class PpActionUriTests
{
    // ---- Parsing: every row of the table (spec 07 section 6.11) ----

    [TestMethod]
    [DataRow("ppaction://noaction", HyperlinkActionType.NoAction)]
    [DataRow("ppaction://hlinkshowjump?jump=nextslide", HyperlinkActionType.NextSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=previousslide", HyperlinkActionType.PreviousSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=firstslide", HyperlinkActionType.FirstSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=lastslide", HyperlinkActionType.LastSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=lastslideviewed", HyperlinkActionType.LastViewedSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=endshow", HyperlinkActionType.EndShow)]
    [DataRow("ppaction://hlinksldjump", HyperlinkActionType.Slide)]
    [DataRow("ppaction://hlinkfile", HyperlinkActionType.OpenFile)]
    [DataRow("ppaction://program", HyperlinkActionType.Program)]
    [DataRow("ppaction://media", HyperlinkActionType.StartStopMedia)]
    public void Parse_ParameterlessRows_GiveTheirActionWithoutExtraContent(string action, HyperlinkActionType expected)
    {
        PpAction result = PpActionUri.Parse(action);

        Assert.AreEqual(expected, result.ActionType);
        Assert.IsFalse(result.HasExtraContent);
        Assert.IsNull(result.CustomShowId);
        Assert.IsNull(result.SlideIndex);
        Assert.IsNull(result.SlideTitle);
        Assert.IsNull(result.MacroName);
        Assert.IsNull(result.OleVerb);
        Assert.IsFalse(result.ReturnAfterCustomShow);
    }

    [TestMethod]
    [DataRow("PPACTION://NOACTION", HyperlinkActionType.NoAction)]
    [DataRow("PpAction://HlinkShowJump?JUMP=NextSlide", HyperlinkActionType.NextSlide)]
    [DataRow("ppaction://hlinkshowjump?jump=LASTSLIDEVIEWED", HyperlinkActionType.LastViewedSlide)]
    [DataRow("Ppaction://HLINKSLDJUMP", HyperlinkActionType.Slide)]
    [DataRow("ppaction://HlinkFile", HyperlinkActionType.OpenFile)]
    [DataRow("ppaction://PROGRAM", HyperlinkActionType.Program)]
    [DataRow("ppaction://Media", HyperlinkActionType.StartStopMedia)]
    public void Parse_MixedCase_IsAccepted(string action, HyperlinkActionType expected)
    {
        PpAction result = PpActionUri.Parse(action);

        Assert.AreEqual(expected, result.ActionType);
        Assert.IsFalse(result.HasExtraContent);
    }

    [TestMethod]
    public void Parse_CustomShow_ReadsIdAndReturn()
    {
        PpAction withReturn = PpActionUri.Parse("ppaction://customshow?id=3&return=true");
        PpAction withoutReturn = PpActionUri.Parse("ppaction://customshow?id=0&return=false");
        PpAction missingReturn = PpActionUri.Parse("ppaction://customshow?id=4294967295");
        PpAction mixedCase = PpActionUri.Parse("PPACTION://CustomShow?RETURN=TRUE&ID=7");

        Assert.AreEqual(HyperlinkActionType.CustomShow, withReturn.ActionType);
        Assert.AreEqual(3u, withReturn.CustomShowId);
        Assert.IsTrue(withReturn.ReturnAfterCustomShow);
        Assert.IsFalse(withReturn.HasExtraContent);
        Assert.AreEqual(0u, withoutReturn.CustomShowId);
        Assert.IsFalse(withoutReturn.ReturnAfterCustomShow);
        Assert.AreEqual(uint.MaxValue, missingReturn.CustomShowId);
        Assert.IsFalse(missingReturn.ReturnAfterCustomShow);
        Assert.IsFalse(missingReturn.HasExtraContent);
        Assert.AreEqual(7u, mixedCase.CustomShowId);
        Assert.IsTrue(mixedCase.ReturnAfterCustomShow);
    }

    [TestMethod]
    [DataRow("ppaction://customshow")]
    [DataRow("ppaction://customshow?return=true")]
    [DataRow("ppaction://customshow?id=")]
    [DataRow("ppaction://customshow?id=x")]
    [DataRow("ppaction://customshow?id=-1")]
    [DataRow("ppaction://customshow?id=+1")]
    [DataRow("ppaction://customshow?id=4294967296")]
    [DataRow("ppaction://customshow?id=1&return=yes")]
    [DataRow("ppaction://customshow?id=1&return=")]
    public void Parse_CustomShowWithoutValidId_IsUnknown(string action)
    {
        Assert.AreEqual(HyperlinkActionType.Unknown, PpActionUri.Parse(action).ActionType);
    }

    [TestMethod]
    public void Parse_OpenPresentation_ReadsIndexAndTitle()
    {
        PpAction both = PpActionUri.Parse("ppaction://hlinkpres?slideindex=2&slidetitle=Intro");
        PpAction emptyTitle = PpActionUri.Parse("ppaction://hlinkpres?slideindex=1&slidetitle=");
        PpAction none = PpActionUri.Parse("ppaction://hlinkpres");
        PpAction indexOnly = PpActionUri.Parse("ppaction://hlinkpres?slideindex=0");
        PpAction titleOnly = PpActionUri.Parse("ppaction://hlinkpres?SlideTitle=A%20B");
        PpAction encoded = PpActionUri.Parse("ppaction://hlinkpres?slideindex=5&slidetitle=Caf%C3%A9%20%26%20Bar%3D1");

        Assert.AreEqual(HyperlinkActionType.OpenPresentation, both.ActionType);
        Assert.AreEqual(2, both.SlideIndex);
        Assert.AreEqual("Intro", both.SlideTitle);
        Assert.IsFalse(both.HasExtraContent);
        Assert.AreEqual(1, emptyTitle.SlideIndex);
        Assert.AreEqual(string.Empty, emptyTitle.SlideTitle);
        Assert.AreEqual(HyperlinkActionType.OpenPresentation, none.ActionType);
        Assert.IsNull(none.SlideIndex);
        Assert.IsNull(none.SlideTitle);
        Assert.AreEqual(0, indexOnly.SlideIndex);
        Assert.IsNull(titleOnly.SlideIndex);
        Assert.AreEqual("A B", titleOnly.SlideTitle);
        Assert.AreEqual("Café & Bar=1", encoded.SlideTitle);
    }

    [TestMethod]
    [DataRow("ppaction://hlinkpres?slideindex=")]
    [DataRow("ppaction://hlinkpres?slideindex=x")]
    [DataRow("ppaction://hlinkpres?slideindex=-1")]
    [DataRow("ppaction://hlinkpres?slideindex=2147483648")]
    public void Parse_OpenPresentationWithBadIndex_IsUnknown(string action)
    {
        Assert.AreEqual(HyperlinkActionType.Unknown, PpActionUri.Parse(action).ActionType);
    }

    [TestMethod]
    public void Parse_Macro_PercentDecodesTheName()
    {
        PpAction plain = PpActionUri.Parse("ppaction://macro?name=Module1.Run");
        PpAction encoded = PpActionUri.Parse("ppaction://macro?name=My%20Macro%25%E2%82%AC");
        PpAction literalNonAscii = PpActionUri.Parse("ppaction://macro?name=Übung");
        PpAction plus = PpActionUri.Parse("ppaction://macro?name=a+b");

        Assert.AreEqual(HyperlinkActionType.Macro, plain.ActionType);
        Assert.AreEqual("Module1.Run", plain.MacroName);
        Assert.AreEqual("My Macro%€", encoded.MacroName);
        Assert.AreEqual("Übung", literalNonAscii.MacroName);
        Assert.AreEqual("a+b", plus.MacroName, "RFC 3986 percent-decoding keeps a plus sign");
    }

    [TestMethod]
    [DataRow("ppaction://macro")]
    [DataRow("ppaction://macro?name=")]
    [DataRow("ppaction://macro?other=x")]
    public void Parse_MacroWithoutName_IsUnknown(string action)
    {
        Assert.AreEqual(HyperlinkActionType.Unknown, PpActionUri.Parse(action).ActionType);
    }

    [TestMethod]
    public void Parse_OleVerb_ReadsASignedNumber()
    {
        Assert.AreEqual(2, PpActionUri.Parse("ppaction://ole?verb=2").OleVerb);
        Assert.AreEqual(0, PpActionUri.Parse("ppaction://OLE?VERB=0").OleVerb);
        Assert.AreEqual(-3, PpActionUri.Parse("ppaction://ole?verb=-3").OleVerb);
        Assert.AreEqual(HyperlinkActionType.OleVerb, PpActionUri.Parse("ppaction://ole?verb=1").ActionType);
    }

    [TestMethod]
    [DataRow("ppaction://ole")]
    [DataRow("ppaction://ole?verb=")]
    [DataRow("ppaction://ole?verb=x")]
    [DataRow("ppaction://ole?verb=1.5")]
    [DataRow("ppaction://ole?verb=2147483648")]
    public void Parse_OleWithoutValidVerb_IsUnknown(string action)
    {
        Assert.AreEqual(HyperlinkActionType.Unknown, PpActionUri.Parse(action).ActionType);
    }

    [TestMethod]
    [DataRow("ppaction://hlinkshowjump")]
    [DataRow("ppaction://hlinkshowjump?")]
    [DataRow("ppaction://hlinkshowjump?jump=")]
    [DataRow("ppaction://hlinkshowjump?jump=sideways")]
    [DataRow("ppaction://hlinkshowjump?target=nextslide")]
    public void Parse_JumpWithoutKnownTarget_IsUnknown(string action)
    {
        Assert.AreEqual(HyperlinkActionType.Unknown, PpActionUri.Parse(action).ActionType);
    }

    // ---- Extra and repeated parameters ----

    [TestMethod]
    public void Parse_ExtraParameters_AreIgnoredAndFlagged()
    {
        PpAction jump = PpActionUri.Parse("ppaction://hlinkshowjump?jump=endshow&x=1");
        PpAction noAction = PpActionUri.Parse("ppaction://noaction?x=1");
        PpAction slide = PpActionUri.Parse("ppaction://hlinksldjump?slideindex=2&b");
        PpAction customShow = PpActionUri.Parse("ppaction://customshow?id=3&return=true&other=1");
        PpAction repeated = PpActionUri.Parse("ppaction://hlinkshowjump?jump=nextslide&jump=endshow");
        PpAction fragment = PpActionUri.Parse("ppaction://hlinkfile#top");
        PpAction fragmentAfterQuery = PpActionUri.Parse("ppaction://hlinkshowjump?jump=firstslide#top");

        Assert.AreEqual(HyperlinkActionType.EndShow, jump.ActionType);
        Assert.IsTrue(jump.HasExtraContent);
        Assert.AreEqual(HyperlinkActionType.NoAction, noAction.ActionType);
        Assert.IsTrue(noAction.HasExtraContent);
        Assert.AreEqual(HyperlinkActionType.Slide, slide.ActionType);
        Assert.IsTrue(slide.HasExtraContent);
        Assert.AreEqual(3u, customShow.CustomShowId);
        Assert.IsTrue(customShow.HasExtraContent);
        Assert.AreEqual(HyperlinkActionType.NextSlide, repeated.ActionType, "the first of repeated parameters wins");
        Assert.IsTrue(repeated.HasExtraContent);
        Assert.AreEqual(HyperlinkActionType.OpenFile, fragment.ActionType);
        Assert.IsTrue(fragment.HasExtraContent);
        Assert.AreEqual(HyperlinkActionType.FirstSlide, fragmentAfterQuery.ActionType);
        Assert.IsTrue(fragmentAfterQuery.HasExtraContent);
    }

    [TestMethod]
    public void Parse_EmptySegmentsAndTrailingSeparators_AreNotExtra()
    {
        PpAction action = PpActionUri.Parse("ppaction://customshow?&id=3&&return=false&");

        Assert.AreEqual(3u, action.CustomShowId);
        Assert.IsFalse(action.HasExtraContent);
        Assert.IsFalse(PpActionUri.Parse("ppaction://noaction?").HasExtraContent);
    }

    // ---- Malformed and unknown values ----

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("noaction")]
    [DataRow("http://example.com/")]
    [DataRow("javascript:alert(1)")]
    [DataRow("ppaction:")]
    [DataRow("ppaction:/noaction")]
    [DataRow("ppaction//noaction")]
    [DataRow("ppaction://")]
    [DataRow("ppaction://?jump=nextslide")]
    [DataRow("ppaction://unknown")]
    [DataRow("ppaction://unknown?x=1")]
    [DataRow("ppaction://noaction/")]
    [DataRow("ppaction://noactions")]
    [DataRow(" ppaction://noaction")]
    [DataRow("ppaction://noaction ")]
    [DataRow("xppaction://noaction")]
    public void Parse_NotAKnownAction_IsUnknown(string? action)
    {
        PpAction result = PpActionUri.Parse(action);

        Assert.AreEqual(HyperlinkActionType.Unknown, result.ActionType);
        Assert.IsFalse(result.HasExtraContent);
        Assert.AreEqual(PpAction.Unrecognized, result);
    }

    [TestMethod]
    [DataRow("ppaction://macro?name=a%")]
    [DataRow("ppaction://macro?name=a%2")]
    [DataRow("ppaction://macro?name=a%zz")]
    [DataRow("ppaction://macro?name=%C3")]
    [DataRow("ppaction://macro?name=%FF%FE")]
    [DataRow("ppaction://macro?name=%ED%A0%80")]
    [DataRow("ppaction://hlinkpres?slideindex=1&slidetitle=%")]
    public void Parse_MalformedPercentEncoding_IsUnknown(string action)
    {
        Assert.AreEqual(HyperlinkActionType.Unknown, PpActionUri.Parse(action).ActionType);
    }

    [TestMethod]
    public void Parse_LoneSurrogateInValue_IsUnknown()
    {
        Assert.AreEqual(HyperlinkActionType.Unknown, PpActionUri.Parse("ppaction://macro?name=a\uD800b").ActionType);
    }

    [TestMethod]
    public void Parse_LongEncodedValue_UsesTheHeapPath()
    {
        string name = new string('x', 300) + "%20" + new string('y', 300);

        PpAction result = PpActionUri.Parse("ppaction://macro?name=" + name);

        Assert.AreEqual(new string('x', 300) + " " + new string('y', 300), result.MacroName);
    }

    [TestMethod]
    public void Parse_NeverReturnsUrl()
    {
        Assert.AreNotEqual(HyperlinkActionType.Url, PpActionUri.Parse("ppaction://hlinkfile").ActionType);
        Assert.AreNotEqual(HyperlinkActionType.Url, PpActionUri.Parse("https://example.com").ActionType);
    }

    // ---- Formatting: the lower-case forms of the table ----

    [TestMethod]
    [DataRow(HyperlinkActionType.NoAction, "ppaction://noaction")]
    [DataRow(HyperlinkActionType.NextSlide, "ppaction://hlinkshowjump?jump=nextslide")]
    [DataRow(HyperlinkActionType.PreviousSlide, "ppaction://hlinkshowjump?jump=previousslide")]
    [DataRow(HyperlinkActionType.FirstSlide, "ppaction://hlinkshowjump?jump=firstslide")]
    [DataRow(HyperlinkActionType.LastSlide, "ppaction://hlinkshowjump?jump=lastslide")]
    [DataRow(HyperlinkActionType.LastViewedSlide, "ppaction://hlinkshowjump?jump=lastslideviewed")]
    [DataRow(HyperlinkActionType.EndShow, "ppaction://hlinkshowjump?jump=endshow")]
    [DataRow(HyperlinkActionType.Slide, "ppaction://hlinksldjump")]
    [DataRow(HyperlinkActionType.OpenFile, "ppaction://hlinkfile")]
    [DataRow(HyperlinkActionType.Program, "ppaction://program")]
    [DataRow(HyperlinkActionType.StartStopMedia, "ppaction://media")]
    public void Format_ParameterlessRows_UseTheLowerCaseForms(HyperlinkActionType type, string expected)
    {
        Assert.AreEqual(expected, PpActionUri.Format(new PpAction(type)));
        Assert.AreEqual(type, PpActionUri.Parse(expected).ActionType);
    }

    [TestMethod]
    public void Format_CustomShow_WritesIdAndReturn()
    {
        Assert.AreEqual("ppaction://customshow?id=3&return=true", PpActionUri.Format(new PpAction(HyperlinkActionType.CustomShow, CustomShowId: 3, ReturnAfterCustomShow: true)));
        Assert.AreEqual("ppaction://customshow?id=0&return=false", PpActionUri.Format(new PpAction(HyperlinkActionType.CustomShow, CustomShowId: 0)));
        Assert.AreEqual("ppaction://customshow?id=4294967295&return=false", PpActionUri.Format(new PpAction(HyperlinkActionType.CustomShow, CustomShowId: uint.MaxValue)));
    }

    [TestMethod]
    public void Format_OpenPresentation_WritesIndexAndTitleWhenGiven()
    {
        Assert.AreEqual("ppaction://hlinkpres", PpActionUri.Format(new PpAction(HyperlinkActionType.OpenPresentation)));
        Assert.AreEqual("ppaction://hlinkpres?slideindex=3", PpActionUri.Format(new PpAction(HyperlinkActionType.OpenPresentation, SlideIndex: 3)));
        Assert.AreEqual("ppaction://hlinkpres?slideindex=0", PpActionUri.Format(new PpAction(HyperlinkActionType.OpenPresentation, SlideIndex: 0)));
        Assert.AreEqual("ppaction://hlinkpres?slideindex=1&slidetitle=", PpActionUri.Format(new PpAction(HyperlinkActionType.OpenPresentation, SlideIndex: 1, SlideTitle: string.Empty)));
        Assert.AreEqual("ppaction://hlinkpres?slideindex=2&slidetitle=Q%26A%20%C3%9Cbung", PpActionUri.Format(new PpAction(HyperlinkActionType.OpenPresentation, SlideIndex: 2, SlideTitle: "Q&A Übung")));
        Assert.AreEqual("ppaction://hlinkpres?slidetitle=Only", PpActionUri.Format(new PpAction(HyperlinkActionType.OpenPresentation, SlideTitle: "Only")));
    }

    [TestMethod]
    public void Format_MacroAndOleVerb_WriteTheirParameter()
    {
        Assert.AreEqual("ppaction://macro?name=Module1.Run", PpActionUri.Format(new PpAction(HyperlinkActionType.Macro, MacroName: "Module1.Run")));
        Assert.AreEqual("ppaction://macro?name=My%20Macro%25%E2%82%AC%2B~_-", PpActionUri.Format(new PpAction(HyperlinkActionType.Macro, MacroName: "My Macro%€+~_-")));
        Assert.AreEqual("ppaction://ole?verb=2", PpActionUri.Format(new PpAction(HyperlinkActionType.OleVerb, OleVerb: 2)));
        Assert.AreEqual("ppaction://ole?verb=-3", PpActionUri.Format(new PpAction(HyperlinkActionType.OleVerb, OleVerb: -3)));
    }

    [TestMethod]
    public void Format_EncodesSupplementaryCharactersAndLoneSurrogates()
    {
        Assert.AreEqual("ppaction://macro?name=%F0%9F%98%80", PpActionUri.Format(new PpAction(HyperlinkActionType.Macro, MacroName: "\U0001F600")));
        Assert.AreEqual("ppaction://macro?name=a%EF%BF%BDb", PpActionUri.Format(new PpAction(HyperlinkActionType.Macro, MacroName: "a\uD800b")));
    }

    [TestMethod]
    public void Format_UrlAndUnknownActions_HaveNoValue()
    {
        Assert.IsNull(PpActionUri.Format(new PpAction(HyperlinkActionType.Url)));
        Assert.IsNull(PpActionUri.Format(new PpAction(HyperlinkActionType.Unknown)));
    }

    [TestMethod]
    public void Format_MissingRequiredValue_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => PpActionUri.Format(new PpAction(HyperlinkActionType.CustomShow)));
        Assert.ThrowsExactly<ArgumentException>(() => PpActionUri.Format(new PpAction(HyperlinkActionType.Macro)));
        Assert.ThrowsExactly<ArgumentException>(() => PpActionUri.Format(new PpAction(HyperlinkActionType.Macro, MacroName: string.Empty)));
        Assert.ThrowsExactly<ArgumentException>(() => PpActionUri.Format(new PpAction(HyperlinkActionType.OleVerb)));
        Assert.ThrowsExactly<ArgumentException>(() => PpActionUri.Format(new PpAction(HyperlinkActionType.OpenPresentation, SlideIndex: -1)));
    }

    // ---- Round trips ----

    [TestMethod]
    [DataRow("ppaction://noaction")]
    [DataRow("ppaction://hlinkshowjump?jump=nextslide")]
    [DataRow("ppaction://hlinkshowjump?jump=lastslideviewed")]
    [DataRow("ppaction://hlinksldjump")]
    [DataRow("ppaction://hlinkfile")]
    [DataRow("ppaction://program")]
    [DataRow("ppaction://media")]
    [DataRow("ppaction://customshow?id=12&return=true")]
    [DataRow("ppaction://customshow?id=12&return=false")]
    [DataRow("ppaction://hlinkpres")]
    [DataRow("ppaction://hlinkpres?slideindex=4")]
    [DataRow("ppaction://hlinkpres?slideindex=4&slidetitle=Two%20Words")]
    [DataRow("ppaction://macro?name=Module1.Run")]
    [DataRow("ppaction://macro?name=With%20Space%26More")]
    [DataRow("ppaction://ole?verb=-1")]
    public void FormatOfParse_IsTheCanonicalStringItself(string canonical)
    {
        Assert.AreEqual(canonical, PpActionUri.Format(PpActionUri.Parse(canonical)));
    }

    [TestMethod]
    public void FormatOfParse_NormalizesCaseAndEncoding()
    {
        Assert.AreEqual("ppaction://hlinkshowjump?jump=endshow", PpActionUri.Format(PpActionUri.Parse("PPAction://HLINKSHOWJUMP?Jump=EndShow")));
        Assert.AreEqual("ppaction://customshow?id=5&return=false", PpActionUri.Format(PpActionUri.Parse("ppaction://customshow?id=5")));
        Assert.AreEqual("ppaction://macro?name=a%20b", PpActionUri.Format(PpActionUri.Parse("ppaction://macro?name=a b")));
        Assert.AreEqual("ppaction://macro?name=%C3%9C", PpActionUri.Format(PpActionUri.Parse("ppaction://macro?name=%c3%9c")));
    }

    // ---- Hyperlink values ----

    [TestMethod]
    public void FormatHyperlink_EveryFactory_GivesItsAction()
    {
        Assert.AreEqual("ppaction://noaction", PpActionUri.Format(Hyperlink.None));
        Assert.AreEqual("ppaction://hlinkshowjump?jump=nextslide", PpActionUri.Format(Hyperlink.NextSlide));
        Assert.AreEqual("ppaction://hlinkshowjump?jump=previousslide", PpActionUri.Format(Hyperlink.PreviousSlide));
        Assert.AreEqual("ppaction://hlinkshowjump?jump=firstslide", PpActionUri.Format(Hyperlink.FirstSlide));
        Assert.AreEqual("ppaction://hlinkshowjump?jump=lastslide", PpActionUri.Format(Hyperlink.LastSlide));
        Assert.AreEqual("ppaction://hlinkshowjump?jump=lastslideviewed", PpActionUri.Format(Hyperlink.LastViewedSlide));
        Assert.AreEqual("ppaction://hlinkshowjump?jump=endshow", PpActionUri.Format(Hyperlink.EndShow));
        Assert.AreEqual("ppaction://media", PpActionUri.Format(Hyperlink.StartStopMedia));
        Assert.AreEqual("ppaction://hlinkfile", PpActionUri.Format(Hyperlink.OpenFile("a.docx")));
        Assert.AreEqual("ppaction://program", PpActionUri.Format(Hyperlink.RunProgram("a.exe")));
        Assert.AreEqual("ppaction://hlinkpres", PpActionUri.Format(Hyperlink.OpenPresentation("a.pptx")));
        Assert.AreEqual("ppaction://hlinkpres?slideindex=3", PpActionUri.Format(Hyperlink.OpenPresentation("a.pptx", 3)));
        Assert.AreEqual("ppaction://macro?name=My%20Macro", PpActionUri.Format(Hyperlink.RunMacro("My Macro")));
        Assert.AreEqual("ppaction://ole?verb=-2", PpActionUri.Format(Hyperlink.InvokeOleVerb(-2)));
    }

    [TestMethod]
    public void FormatHyperlink_UrlHasNoActionAndUnknownKeepsItsRawAction()
    {
        Assert.IsNull(PpActionUri.Format(Hyperlink.ToUrl("https://example.com/")));
        Assert.AreEqual("ppaction://Future?x=1", PpActionUri.Format(Hyperlink.Unknown("ppaction://Future?x=1", "t.bin")));
        Assert.IsNull(PpActionUri.Format(Hyperlink.Unknown(null, "t.bin")));
    }

    [TestMethod]
    public void FormatHyperlink_CustomShowNeedsTheIdFromTheCaller()
    {
        using var presentation = Presentation.Create();
        var link = Hyperlink.ToCustomShow(new Slide(presentation), returnAfter: true);

        Assert.AreEqual("ppaction://customshow?id=9&return=true", PpActionUri.Format(link, 9));
        Assert.ThrowsExactly<ArgumentException>(() => PpActionUri.Format(link));
        Assert.ThrowsExactly<ArgumentNullException>(() => PpActionUri.Format((Hyperlink)null!));
    }

    [TestMethod]
    public void From_CarriesTheLinkPayload()
    {
        var presentation = PpAction.From(Hyperlink.OpenPresentation("a.pptx", 7));
        var macro = PpAction.From(Hyperlink.RunMacro("M"));
        var ole = PpAction.From(Hyperlink.InvokeOleVerb(4));

        Assert.AreEqual(HyperlinkActionType.OpenPresentation, presentation.ActionType);
        Assert.AreEqual(7, presentation.SlideIndex);
        Assert.IsNull(presentation.SlideTitle);
        Assert.AreEqual("M", macro.MacroName);
        Assert.AreEqual(4, ole.OleVerb);
        Assert.ThrowsExactly<ArgumentNullException>(() => PpAction.From(null!));
    }
}
