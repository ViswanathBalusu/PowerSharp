// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Hyperlinks;

/// <summary>
/// Tests of URL handling and the safety classification of hyperlinks (T07.07.03, FR-DOM-223, FR-DOM-228, FR-DOM-229, RFC 3986).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-223")]
[Requirement("FR-DOM-228")]
[Requirement("FR-DOM-229")]
public sealed class HyperlinkUrlTests
{
    // ---- IsValidUri: RFC 3986 URI references (FR-DOM-223) ----

    [TestMethod]
    [DataRow("https://example.com/")]
    [DataRow("http://example.com")]
    [DataRow("HTTP://EXAMPLE.COM/A/B?q=1&r=2#frag")]
    [DataRow("https://user:pw@example.com:8080/p/a/t/h?query#fragment")]
    [DataRow("https://user@example.com")]
    [DataRow("https://example.com:/x")]
    [DataRow("ftp://ftp.example.com/pub/file.txt")]
    [DataRow("mailto:someone@example.com")]
    [DataRow("mailto:a@example.com,b@example.com?subject=Hello%20World&body=Line1%0D%0ALine2")]
    [DataRow("tel:+1-816-555-1212")]
    [DataRow("urn:oasis:names:specification:docbook:dtd:xml:4.1.2")]
    [DataRow("file:///C:/decks/other.pptx")]
    [DataRow("file://server/share/other.pptx")]
    [DataRow("ldap://[2001:db8::7]/c=GB?objectClass?one")]
    [DataRow("news:comp.infosystems.www.servers.unix")]
    [DataRow("a+b-c.d:rest")]
    [DataRow("C:/decks/other.pptx")]
    [DataRow("javascript:alert(1)")]
    [DataRow("data:text/plain;base64,SGVsbG8=")]
    [DataRow("")]
    [DataRow("other.pptx")]
    [DataRow("../decks/other.pptx")]
    [DataRow("./a:b")]
    [DataRow("sub/dir:with/colon")]
    [DataRow("/absolute/path")]
    [DataRow("//example.com/network-path")]
    [DataRow("//example.com")]
    [DataRow("?query-only")]
    [DataRow("#fragment-only")]
    [DataRow("#")]
    [DataRow("a?b#c")]
    [DataRow("%41%42%43.pptx")]
    [DataRow("a%2Fb")]
    [DataRow("a!$&'()*+,;=@b/:")]
    [DataRow("-._~")]
    [DataRow("http://256.256.256.256/")]
    [DataRow("http://host_name.example/")]
    [DataRow("http://[::1]/")]
    [DataRow("http://[::]/")]
    [DataRow("http://[1:2:3:4:5:6:7:8]/")]
    [DataRow("http://[1:2:3:4:5:6:7::]/")]
    [DataRow("http://[::2:3:4:5:6:7:8]/")]
    [DataRow("http://[1::8]/")]
    [DataRow("http://[1:2:3:4:5:6:1.2.3.4]/")]
    [DataRow("http://[::ffff:192.168.0.1]:80/")]
    [DataRow("http://[FE80::abcd:EF01]/")]
    [DataRow("http://[v1.fe80::a+en1]/")]
    [DataRow("http://[VF.x]/")]
    public void IsValidUri_ValidReferences_AreAccepted(string url)
    {
        Assert.IsTrue(HyperlinkUrl.IsValidUri(url), url);
    }

    [TestMethod]
    [DataRow("https://example.com/a b")]
    [DataRow(" https://example.com/")]
    [DataRow("https://example.com/ ")]
    [DataRow("a\tb")]
    [DataRow("a\nb")]
    [DataRow("C:\\decks\\other.pptx")]
    [DataRow("\\\\server\\share\\other.pptx")]
    [DataRow("dir\\file.pptx")]
    [DataRow("1http://example.com")]
    [DataRow("-x:rest")]
    [DataRow("ht tp://example.com")]
    [DataRow("ht_tp://example.com")]
    [DataRow(":no-scheme")]
    [DataRow("a:b:c d")]
    [DataRow("a!$&'()*+,;=:@b")]
    [DataRow("a:b\\c")]
    [DataRow("a<b")]
    [DataRow("a>b")]
    [DataRow("a\"b")]
    [DataRow("a{b}")]
    [DataRow("a|b")]
    [DataRow("a^b")]
    [DataRow("a`b")]
    [DataRow("a[b]")]
    [DataRow("a%")]
    [DataRow("a%2")]
    [DataRow("a%zz")]
    [DataRow("a%2g")]
    [DataRow("%")]
    [DataRow("a?b%")]
    [DataRow("a#b%x")]
    [DataRow("a#b#c")]
    [DataRow("a?b c")]
    [DataRow("http://exa mple.com/")]
    [DataRow("http://example.com:80a/")]
    [DataRow("http://example.com:80:90/")]
    [DataRow("http://user@name@example.com/")]
    [DataRow("http://[::1/")]
    [DataRow("http://[::1]x/")]
    [DataRow("http://[::1]:x/")]
    [DataRow("http://ho[st/")]
    [DataRow("http://[]/")]
    [DataRow("http://[1:2:3:4:5:6:7]/")]
    [DataRow("http://[1:2:3:4:5:6:7:8:9]/")]
    [DataRow("http://[1::2::3]/")]
    [DataRow("http://[:1:2:3:4:5:6:7]/")]
    [DataRow("http://[1:2:3:4:5:6:7:]/")]
    [DataRow("http://[1:::2]/")]
    [DataRow("http://[12345::1]/")]
    [DataRow("http://[g::1]/")]
    [DataRow("http://[1:2:3:4:5:6:7::8]/")]
    [DataRow("http://[1:2:3:4:5:6:7:8::]/")]
    [DataRow("http://[1.2.3.4::]/")]
    [DataRow("http://[::1.2.3]/")]
    [DataRow("http://[::1.2.3.256]/")]
    [DataRow("http://[::01.2.3.4]/")]
    [DataRow("http://[v.x]/")]
    [DataRow("http://[v1.]/")]
    [DataRow("http://[v1]/")]
    [DataRow("http://[vg.x]/")]
    [DataRow("http://[v1.a b]/")]
    [DataRow("http://example.com/é")]
    [DataRow("http://exämple.com/")]
    [DataRow("http://example.com/\u0000")]
    public void IsValidUri_InvalidStrings_AreRejected(string url)
    {
        Assert.IsFalse(HyperlinkUrl.IsValidUri(url), url);
    }

    [TestMethod]
    public void IsValidUri_Null_IsFalse()
    {
        Assert.IsFalse(HyperlinkUrl.IsValidUri(null));
    }

    // ---- Scheme reading (FR-DOM-228) ----

    [TestMethod]
    [DataRow("https://example.com", "https")]
    [DataRow("HTTPS://example.com", "https")]
    [DataRow("JavaScript:alert(1)", "javascript")]
    [DataRow("  \t\r\n javascript:alert(1)", "javascript")]
    [DataRow("\u0001\u0000VBScript:x", "vbscript")]
    [DataRow("java\tscript:alert(1)", "javascript")]
    [DataRow("j\na\rv\tascript:x", "javascript")]
    [DataRow("DATA:text/html,x", "data")]
    [DataRow("a+b-c.d:rest", "a+b-c.d")]
    [DataRow("C:\\x", "c")]
    [DataRow("mailto:a@b", "mailto")]
    public void GetScheme_ReadsTheSchemeLikeApplicationsDo(string url, string expected)
    {
        Assert.AreEqual(expected, HyperlinkUrl.GetScheme(url));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("other.pptx")]
    [DataRow("/a:b")]
    [DataRow("#a:b")]
    [DataRow("1a:b")]
    [DataRow(":b")]
    [DataRow("a b:c")]
    [DataRow("a_b:c")]
    [DataRow("a/b:c")]
    [DataRow("a?b:c")]
    [DataRow("noscheme")]
    public void GetScheme_NoScheme_IsNull(string? url)
    {
        Assert.IsNull(HyperlinkUrl.GetScheme(url));
    }

    [TestMethod]
    [DataRow("javascript:alert(1)", true)]
    [DataRow("JAVASCRIPT:alert(1)", true)]
    [DataRow("  vbscript:msgbox(1)", true)]
    [DataRow("data:text/html;base64,AAAA", true)]
    [DataRow("Data:,x", true)]
    [DataRow("\tjava\nscript:x", true)]
    [DataRow("\u0001javascript:x", true)]
    [DataRow("javascripts:x", false)]
    [DataRow("xjavascript:x", false)]
    [DataRow("database:x", false)]
    [DataRow("https://example.com/?u=javascript:x", false)]
    [DataRow("javascript", false)]
    [DataRow("javascript.pptx", false)]
    [DataRow("data/file.pptx", false)]
    [DataRow("mailto:javascript:x", false)]
    [DataRow("https://example.com", false)]
    [DataRow("", false)]
    [DataRow(null, false)]
    public void HasUnsafeScheme_FindsOnlyTheThreeSchemes(string? url, bool expected)
    {
        Assert.AreEqual(expected, HyperlinkUrl.HasUnsafeScheme(url), url);
    }

    // ---- Hyperlink.ToUrl keeps strings and rejects unsafe schemes (FR-DOM-223, FR-DOM-228) ----

    [TestMethod]
    [DataRow("https://example.com/a?b=1#c")]
    [DataRow("HTTPS://Example.COM/%7Euser")]
    [DataRow("mailto:someone@example.com?subject=Hi%20there")]
    [DataRow("other.pptx")]
    [DataRow("../a/b.pptx#3")]
    [DataRow("#slide2")]
    [DataRow("//example.com/x")]
    [DataRow("  padded  ")]
    [DataRow("C:\\decks\\a b.pptx")]
    [DataRow("\\\\server\\share\\x.pptx")]
    [DataRow("not a url at all")]
    [DataRow("http://[::1")]
    [DataRow("é://ü")]
    public void ToUrl_KeepsTheOriginalStringExactly(string url)
    {
        var link = Hyperlink.ToUrl(url);

        Assert.AreEqual(HyperlinkActionType.Url, link.ActionType);
        Assert.AreSame(url, link.Url);
        Assert.AreEqual(HyperlinkUrl.IsValidUri(url), link.IsValidUri);
    }

    [TestMethod]
    [DataRow("javascript:alert(1)")]
    [DataRow("JavaScript:alert(1)")]
    [DataRow("vbscript:msgbox(1)")]
    [DataRow("VBSCRIPT:x")]
    [DataRow("data:text/html,<script>alert(1)</script>")]
    [DataRow("Data:x")]
    [DataRow(" \tjavascript:alert(1)")]
    [DataRow("java\r\nscript:alert(1)")]
    [DataRow("\u0001\u001fdata:x")]
    public void ToUrl_UnsafeScheme_IsRejectedUnlessAllowed(string url)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => Hyperlink.ToUrl(url), url);
        var allowed = Hyperlink.ToUrl(url, allowUnsafeScheme: true);

        Assert.AreEqual("url", exception.ParamName);
        Assert.AreSame(url, allowed.Url);
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, allowed.Classify());
    }

    [TestMethod]
    [DataRow("javascripts:x")]
    [DataRow("datafile.pptx")]
    [DataRow("data/x.pptx")]
    [DataRow("mailto:data:x")]
    [DataRow("https://example.com/javascript:x")]
    public void ToUrl_SchemesThatMerelyLookSimilar_AreAccepted(string url)
    {
        Assert.AreSame(url, Hyperlink.ToUrl(url).Url);
    }

    [TestMethod]
    public void IsValidUri_OnHyperlink_IsFalseOnlyForAnInvalidUrl()
    {
        Assert.IsFalse(Hyperlink.ToUrl("not a url").IsValidUri);
        Assert.IsFalse(Hyperlink.ToUrl("C:\\a.pptx").IsValidUri);
        Assert.IsTrue(Hyperlink.ToUrl("https://example.com").IsValidUri);
        Assert.IsTrue(Hyperlink.ToUrl("mailto:a@example.com").IsValidUri);
        Assert.IsTrue(Hyperlink.ToUrl("relative/ref.pptx").IsValidUri);
        Assert.IsTrue(Hyperlink.None.IsValidUri);
        Assert.IsTrue(Hyperlink.NextSlide.IsValidUri);
        Assert.IsTrue(Hyperlink.OpenFile("C:\\a b.pptx").IsValidUri);
        Assert.IsTrue(Hyperlink.Unknown("ppaction://x", "a b").IsValidUri);
    }

    // ---- Classify: the six risk classes (FR-DOM-229) ----

    [TestMethod]
    [DataRow("https://example.com/", HyperlinkRisk.ExternalWeb)]
    [DataRow("http://example.com/", HyperlinkRisk.ExternalWeb)]
    [DataRow("HTTPS://EXAMPLE.COM/", HyperlinkRisk.ExternalWeb)]
    [DataRow("ftp://example.com/x", HyperlinkRisk.ExternalWeb)]
    [DataRow("mailto:a@example.com", HyperlinkRisk.ExternalWeb)]
    [DataRow("tel:+15555550100", HyperlinkRisk.ExternalWeb)]
    [DataRow("ms-excel:ofe|u|https://example.com/a.xlsx", HyperlinkRisk.ExternalWeb)]
    [DataRow("file:///C:/decks/a.pptx", HyperlinkRisk.ExternalFile)]
    [DataRow("FILE://server/share/a.pptx", HyperlinkRisk.ExternalFile)]
    [DataRow("C:\\decks\\a.pptx", HyperlinkRisk.ExternalFile)]
    [DataRow("c:/decks/a.pptx", HyperlinkRisk.ExternalFile)]
    [DataRow("\\\\server\\share\\a.pptx", HyperlinkRisk.ExternalFile)]
    [DataRow("a.pptx", HyperlinkRisk.ExternalFile)]
    [DataRow("../a.pptx#2", HyperlinkRisk.ExternalFile)]
    [DataRow("//example.com/x", HyperlinkRisk.ExternalFile)]
    [DataRow("javascript:alert(1)", HyperlinkRisk.UnsafeScheme)]
    [DataRow("  JavaScript:alert(1)", HyperlinkRisk.UnsafeScheme)]
    [DataRow("vbscript:x", HyperlinkRisk.UnsafeScheme)]
    [DataRow("data:text/html,x", HyperlinkRisk.UnsafeScheme)]
    [DataRow("#slide-2", HyperlinkRisk.Internal)]
    [DataRow("  #x", HyperlinkRisk.Internal)]
    [DataRow("#", HyperlinkRisk.Internal)]
    [DataRow("", HyperlinkRisk.Internal)]
    [DataRow(null, HyperlinkRisk.Internal)]
    public void HyperlinkUrlClassify_ClassifiesUrlStrings(string? url, HyperlinkRisk expected)
    {
        Assert.AreEqual(expected, HyperlinkUrl.Classify(url), url);
    }

    [TestMethod]
    public void Classify_UrlLinks_FollowTheUrlRules()
    {
        Assert.AreEqual(HyperlinkRisk.ExternalWeb, Hyperlink.ToUrl("https://example.com/").Classify());
        Assert.AreEqual(HyperlinkRisk.ExternalWeb, Hyperlink.ToUrl("mailto:a@example.com").Classify());
        Assert.AreEqual(HyperlinkRisk.ExternalFile, Hyperlink.ToUrl("file:///a.pptx").Classify());
        Assert.AreEqual(HyperlinkRisk.ExternalFile, Hyperlink.ToUrl("relative.pptx").Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.ToUrl("#2").Classify());
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, Hyperlink.ToUrl("javascript:x", allowUnsafeScheme: true).Classify());
    }

    [TestMethod]
    public void Classify_InternalActions_AreInternal()
    {
        using var presentation = Presentation.Create();

        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.None.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.NextSlide.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.PreviousSlide.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.FirstSlide.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.LastSlide.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.LastViewedSlide.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.EndShow.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.StartStopMedia.Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.InvokeOleVerb(1).Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.ToSlide(new Slide(presentation)).Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.ToCustomShow((ModelNode)new Slide(presentation), returnAfter: false).Classify());
    }

    [TestMethod]
    public void Classify_FileProgramAndMacroActions_HaveTheirOwnClasses()
    {
        Assert.AreEqual(HyperlinkRisk.ExternalFile, Hyperlink.OpenFile("C:\\a.docx").Classify());
        Assert.AreEqual(HyperlinkRisk.ExternalFile, Hyperlink.OpenPresentation("other.pptx", 2).Classify());
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, Hyperlink.OpenFile("javascript:alert(1)").Classify());
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, Hyperlink.OpenPresentation(" data:x").Classify());
        Assert.AreEqual(HyperlinkRisk.Program, Hyperlink.RunProgram("C:\\Windows\\notepad.exe").Classify());
        Assert.AreEqual(HyperlinkRisk.Macro, Hyperlink.RunMacro("Module1.Run").Classify());
    }

    [TestMethod]
    public void Classify_UnknownActions_UseTheirRawTarget()
    {
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.Unknown(null, null).Classify());
        Assert.AreEqual(HyperlinkRisk.Internal, Hyperlink.Unknown("ppaction://future", null).Classify());
        Assert.AreEqual(HyperlinkRisk.ExternalWeb, Hyperlink.Unknown("ppaction://future", "https://example.com").Classify());
        Assert.AreEqual(HyperlinkRisk.ExternalFile, Hyperlink.Unknown("ppaction://future", "other.bin").Classify());
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, Hyperlink.Unknown("ppaction://future", "javascript:x").Classify());
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, Hyperlink.Unknown("javascript:x", null).Classify());
        Assert.AreEqual(HyperlinkRisk.UnsafeScheme, Hyperlink.Unknown("data:x", "a.bin").Classify());
    }

    [TestMethod]
    public void Classify_EveryActionType_IsCovered()
    {
        using var presentation = Presentation.Create();
        Hyperlink[] links =
        [
            Hyperlink.None,
            Hyperlink.ToUrl("https://example.com"),
            Hyperlink.FirstSlide,
            Hyperlink.PreviousSlide,
            Hyperlink.NextSlide,
            Hyperlink.LastSlide,
            Hyperlink.EndShow,
            Hyperlink.LastViewedSlide,
            Hyperlink.ToSlide(new Slide(presentation)),
            Hyperlink.ToCustomShow((ModelNode)new Slide(presentation), returnAfter: true),
            Hyperlink.OpenFile("a"),
            Hyperlink.OpenPresentation("a"),
            Hyperlink.StartStopMedia,
            Hyperlink.RunMacro("m"),
            Hyperlink.RunProgram("p"),
            Hyperlink.InvokeOleVerb(0),
            Hyperlink.Unknown(null, null),
        ];

        HyperlinkActionType[] covered = [.. links.Select(link => link.ActionType).Distinct()];

        Assert.AreEqual(Enum.GetValues<HyperlinkActionType>().Length, covered.Length);
        foreach (Hyperlink link in links)
        {
            Assert.IsTrue(Enum.IsDefined(link.Classify()), link.ActionType.ToString());
        }
    }

    [TestMethod]
    public void HyperlinkRisk_HasTheSixClassesOfFrDom229InOrder()
    {
        string[] names = [.. Enum.GetNames<HyperlinkRisk>()];

        Assert.AreEqual("Internal,ExternalWeb,ExternalFile,Program,Macro,UnsafeScheme", string.Join(',', names));
        Assert.AreEqual(0, (int)HyperlinkRisk.Internal);
    }
}
