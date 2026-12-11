// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Hyperlinks;

/// <summary>
/// Tests of the hyperlink value, its factories and defaults, the sound and the color source (T07.07.01, FR-DOM-220,
/// FR-DOM-221, FR-DOM-222, FR-DOM-226, FR-DOM-228, spec 07 sections 4.12 and 6.11).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-220")]
[Requirement("FR-DOM-221")]
[Requirement("FR-DOM-222")]
[Requirement("FR-DOM-226")]
[Requirement("FR-DOM-228")]
public sealed class HyperlinkTests
{
    private static readonly string[] s_colorSourceNames = ["Theme", "Text"];
    private static readonly byte[] s_wav = [0x52, 0x49, 0x46, 0x46, 0x04, 0x00, 0x00, 0x00, 0x57, 0x41, 0x56, 0x45];

    // ---- Fixtures ----

    /// <summary>Asserts that every payload property other than the ones named is null or false.</summary>
    private static void AssertPayload(
        Hyperlink link,
        string? url = null,
        Slide? slide = null,
        bool returnAfter = false,
        string? path = null,
        int? slideIndex = null,
        string? macro = null,
        int? oleVerb = null,
        string? rawAction = null,
        string? rawTarget = null)
    {
        Assert.AreEqual(url, link.Url);
        Assert.AreSame(slide, link.TargetSlide);
        Assert.AreEqual(returnAfter, link.ReturnAfterCustomShow);
        Assert.AreEqual(path, link.Path);
        Assert.AreEqual(slideIndex, link.SlideIndexInTarget);
        Assert.AreEqual(macro, link.MacroName);
        Assert.AreEqual(oleVerb, link.OleVerb);
        Assert.AreEqual(rawAction, link.RawAction);
        Assert.AreEqual(rawTarget, link.RawTarget);
    }

    private static void AssertDefaultOptions(Hyperlink link)
    {
        Assert.IsNull(link.Tooltip);
        Assert.IsNull(link.TargetFrame);
        Assert.IsTrue(link.History);
        Assert.IsFalse(link.HighlightClick);
        Assert.IsFalse(link.EndSounds);
        Assert.IsNull(link.Sound);
        Assert.AreEqual(HyperlinkColorSource.Theme, link.ColorSource);
    }

    // ---- Parameterless actions (FR-DOM-221) ----

    [TestMethod]
    public void StaticActions_HaveTheirActionTypeAndNoPayload()
    {
        (Hyperlink Link, HyperlinkActionType Type)[] cases =
        [
            (Hyperlink.None, HyperlinkActionType.NoAction),
            (Hyperlink.NextSlide, HyperlinkActionType.NextSlide),
            (Hyperlink.PreviousSlide, HyperlinkActionType.PreviousSlide),
            (Hyperlink.FirstSlide, HyperlinkActionType.FirstSlide),
            (Hyperlink.LastSlide, HyperlinkActionType.LastSlide),
            (Hyperlink.LastViewedSlide, HyperlinkActionType.LastViewedSlide),
            (Hyperlink.EndShow, HyperlinkActionType.EndShow),
            (Hyperlink.StartStopMedia, HyperlinkActionType.StartStopMedia),
        ];

        foreach ((Hyperlink link, HyperlinkActionType type) in cases)
        {
            Assert.AreEqual(type, link.ActionType);
            AssertPayload(link);
            AssertDefaultOptions(link);
        }
    }

    [TestMethod]
    public void StaticActions_AreDistinctValues()
    {
        Hyperlink[] links =
        [
            Hyperlink.None,
            Hyperlink.NextSlide,
            Hyperlink.PreviousSlide,
            Hyperlink.FirstSlide,
            Hyperlink.LastSlide,
            Hyperlink.LastViewedSlide,
            Hyperlink.EndShow,
            Hyperlink.StartStopMedia,
        ];

        Assert.AreEqual(links.Length, links.Distinct().Count());
    }

    [TestMethod]
    public void ActionType_DefaultValueIsNoAction()
    {
        Assert.AreEqual(0, (int)HyperlinkActionType.NoAction);
    }

    [TestMethod]
    public void ActionType_HasTheSeventeenKindsOfTheSpecification()
    {
        string[] expected =
        [
            "NoAction", "Url", "FirstSlide", "PreviousSlide", "NextSlide", "LastSlide", "EndShow", "LastViewedSlide", "Slide",
            "CustomShow", "OpenFile", "OpenPresentation", "StartStopMedia", "Macro", "Program", "OleVerb", "Unknown",
        ];

        CollectionAssert.AreEquivalent(expected, Enum.GetNames<HyperlinkActionType>());
    }

    // ---- ToUrl (FR-DOM-221, FR-DOM-223, FR-DOM-228) ----

    [TestMethod]
    public void ToUrl_KeepsTheStringExactly()
    {
        string[] urls =
        [
            "https://example.test/a b?q=1#frag",
            "HTTP://EXAMPLE.TEST/Path",
            "mailto:someone@example.test?subject=Hi%20there",
            "../relative/page.html",
            "  padded url ",
            "not a valid uri ::",
            "C:\\folder\\file.txt",
        ];

        foreach (string url in urls)
        {
            var link = Hyperlink.ToUrl(url);

            Assert.AreEqual(HyperlinkActionType.Url, link.ActionType);
            Assert.AreEqual(url, link.Url);
            AssertPayload(link, url: url);
            AssertDefaultOptions(link);
        }
    }

    [TestMethod]
    public void ToUrl_NullOrEmpty_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.ToUrl(null!));
        Assert.ThrowsExactly<ArgumentException>(() => Hyperlink.ToUrl(string.Empty));
    }

    [TestMethod]
    public void ToUrl_UnsafeSchemes_AreRefusedByDefaultInAnyCaseAndSpelling()
    {
        string[] urls =
        [
            "javascript:alert(1)",
            "JavaScript:alert(1)",
            "VBScript:msgbox(1)",
            "data:text/html;base64,PHNjcmlwdD4=",
            "DATA:text/plain,hi",
            "  javascript:alert(1)",
            "\tjavascript:alert(1)",
            "java\tscript:alert(1)",
            "java\r\nscript:alert(1)",
            "\u0001javascript:alert(1)",
        ];

        foreach (string url in urls)
        {
            ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => Hyperlink.ToUrl(url), url);
            Assert.AreEqual("url", exception.ParamName);
        }
    }

    [TestMethod]
    public void ToUrl_UnsafeSchemeAllowed_IsKeptAsGiven()
    {
        var link = Hyperlink.ToUrl("javascript:void(0)", allowUnsafeScheme: true);

        Assert.AreEqual(HyperlinkActionType.Url, link.ActionType);
        Assert.AreEqual("javascript:void(0)", link.Url);
    }

    [TestMethod]
    public void ToUrl_SafeLookalikes_AreAccepted()
    {
        string[] urls =
        [
            "https://example.test/javascript:x",
            "javascript",
            "javascript/path:x",
            "/javascript:x",
            "?data:x",
            "database:x",
            "data-x:y",
            "mydata:x",
            "javascripts:x",
            "#javascript:x",
            "1javascript:x",
            "mailto:javascript@example.test",
            "ftp://example.test/data:x",
        ];

        foreach (string url in urls)
        {
            Assert.AreEqual(url, Hyperlink.ToUrl(url).Url, url);
        }
    }

    // ---- ToSlide (FR-DOM-221) ----

    [TestMethod]
    public void ToSlide_HoldsTheSlideByReference()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);

        var link = Hyperlink.ToSlide(slide);

        Assert.AreEqual(HyperlinkActionType.Slide, link.ActionType);
        AssertPayload(link, slide: slide);
        AssertDefaultOptions(link);
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.ToSlide(null!));
    }

    // ---- Files, presentations and programs (FR-DOM-221) ----

    [TestMethod]
    public void OpenFile_KeepsThePathAsGiven()
    {
        var link = Hyperlink.OpenFile("..\\data\\sheet.xlsx");

        Assert.AreEqual(HyperlinkActionType.OpenFile, link.ActionType);
        AssertPayload(link, path: "..\\data\\sheet.xlsx");
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.OpenFile(null!));
        Assert.ThrowsExactly<ArgumentException>(() => Hyperlink.OpenFile(string.Empty));
    }

    [TestMethod]
    public void OpenPresentation_WithoutAndWithSlideIndex()
    {
        var whole = Hyperlink.OpenPresentation("other.pptx");
        var atSlide = Hyperlink.OpenPresentation("other.pptx", 3);
        var atZero = Hyperlink.OpenPresentation("other.pptx", 0);

        Assert.AreEqual(HyperlinkActionType.OpenPresentation, whole.ActionType);
        AssertPayload(whole, path: "other.pptx");
        AssertPayload(atSlide, path: "other.pptx", slideIndex: 3);
        AssertPayload(atZero, path: "other.pptx", slideIndex: 0);
        Assert.AreNotEqual(whole, atSlide);
    }

    [TestMethod]
    public void OpenPresentation_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.OpenPresentation(null!));
        Assert.ThrowsExactly<ArgumentException>(() => Hyperlink.OpenPresentation(string.Empty));
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Hyperlink.OpenPresentation("a.pptx", -1));
        Assert.AreEqual("slideIndex", exception.ParamName);
    }

    [TestMethod]
    public void RunProgram_KeepsThePathAsGiven()
    {
        var link = Hyperlink.RunProgram("C:\\Tools\\tool.exe");

        Assert.AreEqual(HyperlinkActionType.Program, link.ActionType);
        AssertPayload(link, path: "C:\\Tools\\tool.exe");
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.RunProgram(null!));
        Assert.ThrowsExactly<ArgumentException>(() => Hyperlink.RunProgram(string.Empty));
    }

    [TestMethod]
    public void RunMacro_KeepsTheName()
    {
        var link = Hyperlink.RunMacro("Module1.Refresh");

        Assert.AreEqual(HyperlinkActionType.Macro, link.ActionType);
        AssertPayload(link, macro: "Module1.Refresh");
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.RunMacro(null!));
        Assert.ThrowsExactly<ArgumentException>(() => Hyperlink.RunMacro(string.Empty));
    }

    [TestMethod]
    public void InvokeOleVerb_AcceptsAnyVerbNumber()
    {
        foreach (int verb in new[] { 0, 1, -1, -3, int.MaxValue })
        {
            var link = Hyperlink.InvokeOleVerb(verb);

            Assert.AreEqual(HyperlinkActionType.OleVerb, link.ActionType);
            AssertPayload(link, oleVerb: verb);
        }
    }

    // ---- Custom show and Unknown (FR-DOM-222) ----

    [TestMethod]
    public void ToCustomShow_HoldsTheShowAndTheReturnFlag()
    {
        using var presentation = Presentation.Create();
        var show = new Slide(presentation);

        var returning = Hyperlink.ToCustomShow(show, returnAfter: true);
        var oneWay = Hyperlink.ToCustomShow(show, returnAfter: false);

        Assert.AreEqual(HyperlinkActionType.CustomShow, returning.ActionType);
        Assert.AreSame(show, returning.CustomShowTarget);
        Assert.IsTrue(returning.ReturnAfterCustomShow);
        Assert.IsFalse(oneWay.ReturnAfterCustomShow);
        Assert.AreNotEqual(returning, oneWay);
        Assert.IsNull(returning.TargetSlide);
        Assert.IsNull(returning.Url);
        Assert.ThrowsExactly<ArgumentNullException>(() => Hyperlink.ToCustomShow(null!, returnAfter: true));
    }

    [TestMethod]
    public void Unknown_KeepsTheRawActionAndTarget()
    {
        var link = Hyperlink.Unknown("ppaction://future?x=1", "other/target.bin");

        Assert.AreEqual(HyperlinkActionType.Unknown, link.ActionType);
        AssertPayload(link, rawAction: "ppaction://future?x=1", rawTarget: "other/target.bin");
        AssertDefaultOptions(link);
    }

    [TestMethod]
    public void Unknown_WithoutActionOrTarget_KeepsNulls()
    {
        var onlyAction = Hyperlink.Unknown("ppaction://future", null);
        var onlyTarget = Hyperlink.Unknown(null, "x");
        var neither = Hyperlink.Unknown(null, null);

        AssertPayload(onlyAction, rawAction: "ppaction://future");
        AssertPayload(onlyTarget, rawTarget: "x");
        AssertPayload(neither);
        Assert.AreEqual(HyperlinkActionType.Unknown, neither.ActionType);
        Assert.AreNotEqual(Hyperlink.None, neither);
    }

    // ---- Options and value equality (FR-DOM-220) ----

    [TestMethod]
    public void Options_AreInitOnlyAndCombineWithAnyAction()
    {
        var sound = HyperlinkSound.FromWav("ding.wav", s_wav);

        Hyperlink link = Hyperlink.ToUrl("https://example.test/") with
        {
            Tooltip = "Open the site",
            TargetFrame = "_blank",
            History = false,
            HighlightClick = true,
            EndSounds = true,
            Sound = sound,
            ColorSource = HyperlinkColorSource.Text,
        };

        Assert.AreEqual("Open the site", link.Tooltip);
        Assert.AreEqual("_blank", link.TargetFrame);
        Assert.IsFalse(link.History);
        Assert.IsTrue(link.HighlightClick);
        Assert.IsTrue(link.EndSounds);
        Assert.AreSame(sound, link.Sound);
        Assert.AreEqual(HyperlinkColorSource.Text, link.ColorSource);
        Assert.AreEqual("https://example.test/", link.Url);
        Assert.AreEqual(HyperlinkActionType.Url, link.ActionType);
    }

    [TestMethod]
    public void With_DoesNotChangeTheOriginalOrTheSharedStaticValue()
    {
        Hyperlink changed = Hyperlink.NextSlide with { Tooltip = "Next" };

        Assert.IsNull(Hyperlink.NextSlide.Tooltip);
        Assert.AreEqual("Next", changed.Tooltip);
        Assert.AreEqual(HyperlinkActionType.NextSlide, changed.ActionType);
        Assert.AreNotEqual(Hyperlink.NextSlide, changed);
    }

    [TestMethod]
    public void Equality_ComparesTheActionItsPayloadAndTheOptions()
    {
        Assert.AreEqual(Hyperlink.ToUrl("https://a.test/"), Hyperlink.ToUrl("https://a.test/"));
        Assert.AreEqual(Hyperlink.ToUrl("https://a.test/").GetHashCode(), Hyperlink.ToUrl("https://a.test/").GetHashCode());
        Assert.AreNotEqual(Hyperlink.ToUrl("https://a.test/"), Hyperlink.ToUrl("https://A.test/"));
        Assert.AreNotEqual(Hyperlink.OpenFile("x"), Hyperlink.RunProgram("x"));
        Assert.AreNotEqual(Hyperlink.RunMacro("x"), Hyperlink.OpenFile("x"));
        Assert.AreEqual(Hyperlink.InvokeOleVerb(2), Hyperlink.InvokeOleVerb(2));
        Assert.AreNotEqual(Hyperlink.InvokeOleVerb(2), Hyperlink.InvokeOleVerb(3));
        Assert.AreEqual(Hyperlink.None with { Tooltip = "t" }, Hyperlink.None with { Tooltip = "t" });
        Assert.AreNotEqual(Hyperlink.None, Hyperlink.None with { History = false });
        Assert.AreEqual(Hyperlink.None, Hyperlink.None with { History = true });
        Assert.IsTrue(Hyperlink.FirstSlide == Hyperlink.FirstSlide);
        Assert.IsTrue(Hyperlink.FirstSlide != Hyperlink.LastSlide);
    }

    [TestMethod]
    public void Equality_SlideTargetsCompareByReferenceAndSoundsByContent()
    {
        using var presentation = Presentation.Create();
        var one = new Slide(presentation);
        var two = new Slide(presentation);

        Assert.AreEqual(Hyperlink.ToSlide(one), Hyperlink.ToSlide(one));
        Assert.AreNotEqual(Hyperlink.ToSlide(one), Hyperlink.ToSlide(two));

        Hyperlink a = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav("s.wav", s_wav) };
        Hyperlink b = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav("s.wav", s_wav.ToArray()) };
        Hyperlink c = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav("s.wav", s_wav, builtIn: true) };

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, c);
    }

    // ---- Sound (FR-DOM-226) ----

    [TestMethod]
    public void Sound_FromWav_KeepsNameBuiltInFlagAndBytes()
    {
        var custom = HyperlinkSound.FromWav("ding.wav", s_wav);
        var builtIn = HyperlinkSound.FromWav("applause.wav", s_wav, builtIn: true);

        Assert.AreEqual("ding.wav", custom.Name);
        Assert.IsFalse(custom.BuiltIn);
        CollectionAssert.AreEqual(s_wav, custom.Data.ToArray());
        Assert.IsTrue(builtIn.BuiltIn);
        Assert.AreEqual("applause.wav", builtIn.Name);
    }

    [TestMethod]
    public void Sound_FromWav_CopiesTheData()
    {
        byte[] source = s_wav.ToArray();
        var sound = HyperlinkSound.FromWav("s.wav", source);

        source[0] = 0;

        Assert.AreEqual(0x52, sound.Data.Span[0]);
    }

    [TestMethod]
    public void Sound_FromWav_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => HyperlinkSound.FromWav(null!, s_wav));
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => HyperlinkSound.FromWav("s.wav", ReadOnlyMemory<byte>.Empty));
        Assert.AreEqual("wav", exception.ParamName);
    }

    [TestMethod]
    public void Sound_EmptyName_IsAccepted()
    {
        Assert.AreEqual(string.Empty, HyperlinkSound.FromWav(string.Empty, s_wav).Name);
    }

    [TestMethod]
    public void Sound_Equality_ComparesNameFlagAndBytes()
    {
        var a = HyperlinkSound.FromWav("s.wav", s_wav);

        Assert.IsTrue(a.Equals(HyperlinkSound.FromWav("s.wav", s_wav.ToArray())));
        Assert.IsTrue(a.Equals((object)HyperlinkSound.FromWav("s.wav", s_wav)));
        Assert.IsFalse(a.Equals(HyperlinkSound.FromWav("S.wav", s_wav)));
        Assert.IsFalse(a.Equals(HyperlinkSound.FromWav("s.wav", s_wav.AsMemory(0, s_wav.Length - 1))));
        Assert.IsFalse(a.Equals(HyperlinkSound.FromWav("s.wav", s_wav, builtIn: true)));
        Assert.IsFalse(a.Equals(null));
        Assert.IsFalse(a.Equals("s.wav"));
        Assert.AreEqual(a.GetHashCode(), HyperlinkSound.FromWav("s.wav", s_wav).GetHashCode());
    }

    // ---- Color source (FR-DOM-227) ----

    [TestMethod]
    public void ColorSource_DefaultIsTheThemeHyperlinkColor()
    {
        Assert.AreEqual(0, (int)HyperlinkColorSource.Theme);
        Assert.AreEqual(HyperlinkColorSource.Theme, Hyperlink.ToUrl("a.html").ColorSource);
        CollectionAssert.AreEquivalent(s_colorSourceNames, Enum.GetNames<HyperlinkColorSource>());
    }
}
