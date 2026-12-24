// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Resources;

/// <summary>
/// Tests of URI handling and data URIs (T05.04.03, spec 05 section 6.6 steps 1 to 3, FR-DIA-236, FR-DIA-260): the resolution of
/// relative references by RFC 3986 section 5.4, the scheme policy, normalization and the decoding of <c>data:</c> URIs (RFC 2397).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ResourceUriTests
{
    private static readonly string[] s_alwaysDenied = ["javascript", "vbscript", "mhtml", "jar", "smb"];
    private static readonly Uri s_rfcBase = new("http://a/b/c/d;p?q");
    private static readonly IReadOnlySet<string> s_defaultSchemes = new ResourceResolutionOptions().AllowedSchemes;
    private static readonly HashSet<string> s_everything = new(["http", "https", "file", "data", "ftp", "javascript", "vbscript", "mhtml", "jar", "smb"], StringComparer.OrdinalIgnoreCase);

    private static ResourceTargetCheck Evaluate(string target, Uri? baseUri = null)
    {
        return ResourceUris.Evaluate(target, baseUri, s_defaultSchemes);
    }

    private static string Resolved(string reference, Uri? baseUri)
    {
        Assert.IsTrue(ResourceUris.TryResolve(reference, baseUri, out Uri? resolved), "The reference is malformed: " + reference);
        Assert.IsNotNull(resolved);
        return resolved.OriginalString;
    }

    private static DataUriContent Decode(string reference, long maxBytes = 1024 * 1024)
    {
        DataUriStatus status = DataUri.TryDecode(reference, maxBytes, out DataUriContent? content);
        Assert.AreEqual(DataUriStatus.Decoded, status, reference);
        Assert.IsNotNull(content);
        return content;
    }

    // ------------------------------------------------------------------ RFC 3986 section 5.4

    [TestMethod]
    [Requirement("FR-DIA-232")]
    [DataRow("gg:h", "gg:h")]
    [DataRow("g", "http://a/b/c/g")]
    [DataRow("./g", "http://a/b/c/g")]
    [DataRow("g/", "http://a/b/c/g/")]
    [DataRow("/g", "http://a/g")]
    [DataRow("//g", "http://g")]
    [DataRow("?y", "http://a/b/c/d;p?y")]
    [DataRow("g?y", "http://a/b/c/g?y")]
    [DataRow("#s", "http://a/b/c/d;p?q#s")]
    [DataRow("g#s", "http://a/b/c/g#s")]
    [DataRow("g?y#s", "http://a/b/c/g?y#s")]
    [DataRow(";x", "http://a/b/c/;x")]
    [DataRow("g;x", "http://a/b/c/g;x")]
    [DataRow("g;x?y#s", "http://a/b/c/g;x?y#s")]
    [DataRow("", "http://a/b/c/d;p?q")]
    [DataRow(".", "http://a/b/c/")]
    [DataRow("./", "http://a/b/c/")]
    [DataRow("..", "http://a/b/")]
    [DataRow("../", "http://a/b/")]
    [DataRow("../g", "http://a/b/g")]
    [DataRow("../..", "http://a/")]
    [DataRow("../../", "http://a/")]
    [DataRow("../../g", "http://a/g")]
    public void TryResolve_NormalExamplesOfRfc3986Section541(string reference, string expected)
    {
        Assert.AreEqual(expected, Resolved(reference, s_rfcBase));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    [DataRow("../../../g", "http://a/g")]
    [DataRow("../../../../g", "http://a/g")]
    [DataRow("/./g", "http://a/g")]
    [DataRow("/../g", "http://a/g")]
    [DataRow("g.", "http://a/b/c/g.")]
    [DataRow(".g", "http://a/b/c/.g")]
    [DataRow("g..", "http://a/b/c/g..")]
    [DataRow("..g", "http://a/b/c/..g")]
    [DataRow("./../g", "http://a/b/g")]
    [DataRow("./g/.", "http://a/b/c/g/")]
    [DataRow("g/./h", "http://a/b/c/g/h")]
    [DataRow("g/../h", "http://a/b/c/h")]
    [DataRow("g;x=1/./y", "http://a/b/c/g;x=1/y")]
    [DataRow("g;x=1/../y", "http://a/b/c/y")]
    [DataRow("g?y/./x", "http://a/b/c/g?y/./x")]
    [DataRow("g?y/../x", "http://a/b/c/g?y/../x")]
    [DataRow("g#s/./x", "http://a/b/c/g#s/./x")]
    [DataRow("g#s/../x", "http://a/b/c/g#s/../x")]
    public void TryResolve_AbnormalExamplesOfRfc3986Section542(string reference, string expected)
    {
        Assert.AreEqual(expected, Resolved(reference, s_rfcBase));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void TryResolve_AuthorityWithEmptyPath_MergesAtTheRoot()
    {
        Assert.AreEqual("http://a/g", Resolved("g", new Uri("http://a")));
        Assert.AreEqual("file:///deck/img/logo.png", Resolved("img/logo.png", new Uri("file:///deck/")));
        Assert.AreEqual("file:///deck/logo.png", Resolved("../logo.png", new Uri("file:///deck/slides/")));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void TryResolve_NoBase_AbsoluteResolvesAndRelativeAnswersNull()
    {
        Assert.IsTrue(ResourceUris.TryResolve("https://example.com/a/../b.png", null, out Uri? absolute));
        Assert.AreEqual("https://example.com/b.png", absolute!.OriginalString);

        Assert.IsTrue(ResourceUris.TryResolve("images/logo.png", null, out Uri? relative));
        Assert.IsNull(relative);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void TryResolve_BaseWithFragment_IgnoresIt()
    {
        Assert.AreEqual("http://a/b/c/g", Resolved("g", new Uri("http://a/b/c/d#frag")));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    [DataRow("%zz")]
    [DataRow("a%2")]
    [DataRow("a%")]
    [DataRow("a\u0001b")]
    [DataRow("a\nb")]
    [DataRow("1http://x/")]
    [DataRow(":x")]
    [DataRow("a b:c")]
    [DataRow("http://exa mple.com/x")]
    public void TryResolve_MalformedReference_ReturnsFalse(string reference)
    {
        Assert.IsFalse(ResourceUris.TryResolve(reference, s_rfcBase, out Uri? resolved));
        Assert.IsNull(resolved);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void TryResolve_UnpairedSurrogate_ReturnsFalse()
    {
        // Not a DataRow: the test framework does not carry an unpaired surrogate through its serialization.
        string lowSurrogateFirst = "http://x/" + new string(['\udc00', 'a']);
        string highSurrogateLast = "http://x/a" + new string(['\ud800']);

        Assert.IsFalse(ResourceUris.TryResolve(lowSurrogateFirst, s_rfcBase, out _));
        Assert.IsFalse(ResourceUris.TryResolve(highSurrogateLast, s_rfcBase, out _));
        Assert.AreEqual(ResourceTargetOutcome.Malformed, Evaluate(highSurrogateLast).Outcome);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void TryResolve_SpacesAndNonAsciiAreEncodedAsUtf8()
    {
        Assert.AreEqual("file:///deck/my%20file.png", Resolved("my file.png", new Uri("file:///deck/")));
        Assert.AreEqual("file:///deck/%D0%BA%D0%B0%D1%80%D1%82%D0%B8%D0%BD%D0%BA%D0%B0.png", Resolved("\u043a\u0430\u0440\u0442\u0438\u043d\u043a\u0430.png", new Uri("file:///deck/")));
        Assert.AreEqual("file:///deck/%F0%9F%98%80.png", Resolved("\U0001F600.png", new Uri("file:///deck/")));
        Assert.AreEqual("file:///deck/a%20b.png", Resolved("a%20b.png", new Uri("file:///deck/")));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void TryResolve_BackslashesOfAFileUri_AreSeparators_AndOnlyThere()
    {
        Assert.AreEqual("file:///C:/decks/my%20song.wav", Resolved("file:///C:\\decks\\my song.wav", null));
        Assert.AreEqual("file:///C:/song.wav", Resolved("file:///C:\\decks\\..\\song.wav", null));
        Assert.AreEqual("https://example.com/a%5Cb.png", Resolved("https://example.com/a\\b.png", null));

        ResourceTargetCheck check = ResourceUris.Evaluate("file:///C:\\decks\\song.wav", null, new HashSet<string>(StringComparer.Ordinal) { "file" });
        Assert.AreEqual(ResourceTargetOutcome.Accepted, check.Outcome);
        Assert.AreEqual("file:///C:/decks/song.wav", check.ResolvedUri?.AbsoluteUri);
        Assert.AreEqual(ResourceTargetOutcome.Malformed, ResourceUris.Evaluate("file://server\\share\\a.png", null, new HashSet<string>(StringComparer.Ordinal) { "file" }).Outcome);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void TryResolve_NullOrRelativeBase_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceUris.TryResolve(null!, null, out _));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceUris.TryResolve("a", new Uri("b/c", UriKind.Relative), out _));
    }

    // ------------------------------------------------------------------ Evaluate

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void Evaluate_RelativeTargetWithBase_ResolvesAgainstTheBase()
    {
        ResourceTargetCheck check = Evaluate("img/logo.png", new Uri("file:///deck/"));

        Assert.AreEqual(ResourceTargetOutcome.Accepted, check.Outcome);
        Assert.AreEqual("file", check.Scheme);
        Assert.AreEqual(new Uri("file:///deck/img/logo.png"), check.ResolvedUri);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void Evaluate_RelativeTargetWithoutBase_IsAcceptedWithoutAResolvedUri()
    {
        ResourceTargetCheck check = Evaluate("img/logo.png");

        Assert.AreEqual(ResourceTargetOutcome.Accepted, check.Outcome);
        Assert.IsNull(check.Scheme);
        Assert.IsNull(check.ResolvedUri);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void Evaluate_AbsoluteTarget_KeepsItsSchemeInLowerCase()
    {
        ResourceTargetCheck check = Evaluate("HTTPS://Example.com/a/./b.png", new Uri("file:///deck/"));

        Assert.AreEqual(ResourceTargetOutcome.Accepted, check.Outcome);
        Assert.AreEqual("https", check.Scheme);
        Assert.AreEqual(new Uri("https://example.com/a/b.png"), check.ResolvedUri);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void Evaluate_TargetWithSurroundingWhiteSpace_IsTrimmed()
    {
        ResourceTargetCheck check = Evaluate("  \tfile:///deck/a.png\r\n");

        Assert.AreEqual(ResourceTargetOutcome.Accepted, check.Outcome);
        Assert.AreEqual(new Uri("file:///deck/a.png"), check.ResolvedUri);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t\r\n")]
    [DataRow("%zz")]
    [DataRow("a\u0001b")]
    [DataRow("a b:c")]
    [DataRow("http://exa mple.com/")]
    public void Evaluate_EmptyOrMalformedTarget_IsMalformed(string target)
    {
        ResourceTargetCheck check = Evaluate(target, new Uri("file:///deck/"));

        Assert.AreEqual(ResourceTargetOutcome.Malformed, check.Outcome);
        Assert.IsNull(check.ResolvedUri);
    }

    // ------------------------------------------------------------------ the scheme policy (FR-DIA-260)

    [TestMethod]
    [Requirement("FR-DIA-260")]
    [DataRow("javascript:alert(1)")]
    [DataRow("JavaScript:alert(1)")]
    [DataRow("vbscript:msgbox(1)")]
    [DataRow("mhtml:file://C:/a.mht!x.png")]
    [DataRow("jar:file:///a.jar!/x.png")]
    [DataRow("smb://server/share/x.png")]
    [DataRow("javascript:%zz")]
    public void Evaluate_AlwaysDeniedScheme_IsDeniedWithPs0535EvenWhenTheOptionsAllowIt(string target)
    {
        ResourceTargetCheck byDefault = ResourceUris.Evaluate(target, null, s_defaultSchemes);
        ResourceTargetCheck allowed = ResourceUris.Evaluate(target, null, s_everything);

        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, byDefault.Outcome);
        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, allowed.Outcome);
        Assert.IsNull(allowed.ResolvedUri);
        Assert.AreEqual(target[..target.IndexOf(':', StringComparison.Ordinal)].ToLowerInvariant(), allowed.Scheme);
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void AlwaysDeniedSchemes_AreTheFiveOfTheSpec()
    {
        CollectionAssert.AreEquivalent(s_alwaysDenied, ResourceUris.AlwaysDeniedSchemes.ToArray());
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void Evaluate_SchemeOutsideTheAllowedSet_IsDenied()
    {
        ResourceTargetCheck check = Evaluate("ftp://example.com/a.png");

        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, check.Outcome);
        Assert.AreEqual("ftp", check.Scheme);
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void Evaluate_AllowedSchemesAreMatchedWithoutRegardToCase()
    {
        HashSet<string> caseSensitive = new(["FILE", "Https"], StringComparer.Ordinal);

        Assert.AreEqual(ResourceTargetOutcome.Accepted, ResourceUris.Evaluate("file:///a.png", null, caseSensitive).Outcome);
        Assert.AreEqual(ResourceTargetOutcome.Accepted, ResourceUris.Evaluate("HTTPS://x/a.png", null, caseSensitive).Outcome);
        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, ResourceUris.Evaluate("http://x/a.png", null, caseSensitive).Outcome);
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void Evaluate_EmptyAllowedSet_DeniesEveryAbsoluteTargetAndARelativeOneThatInheritsAScheme()
    {
        HashSet<string> none = [];

        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, ResourceUris.Evaluate("file:///a.png", null, none).Outcome);
        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, ResourceUris.Evaluate("a.png", new Uri("file:///deck/"), none).Outcome);
        Assert.AreEqual(ResourceTargetOutcome.Accepted, ResourceUris.Evaluate("a.png", null, none).Outcome);
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void Evaluate_RelativeTargetThatInheritsADeniedScheme_IsDenied()
    {
        ResourceTargetCheck check = Evaluate("a.png", new Uri("smb://server/share/"));

        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, check.Outcome);
        Assert.AreEqual("smb", check.Scheme);
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void IsSchemeAllowed_AppliesTheAllowedSetAndTheAlwaysDeniedSet()
    {
        Assert.IsTrue(ResourceUris.IsSchemeAllowed("file", s_defaultSchemes));
        Assert.IsTrue(ResourceUris.IsSchemeAllowed("FILE", s_defaultSchemes));
        Assert.IsFalse(ResourceUris.IsSchemeAllowed("ftp", s_defaultSchemes));
        Assert.IsFalse(ResourceUris.IsSchemeAllowed("javascript", s_everything));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceUris.IsSchemeAllowed(null!, s_defaultSchemes));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceUris.IsSchemeAllowed("file", null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void Evaluate_WindowsDrivePath_IsReadAsAUriWithOneLetterScheme_AndDeniedByDefault()
    {
        ResourceTargetCheck check = Evaluate("C:\\Users\\me\\logo.png");

        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, check.Outcome);
        Assert.AreEqual("c", check.Scheme);
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void Evaluate_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceUris.Evaluate(null!, null, s_defaultSchemes));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceUris.Evaluate("a", null, null!));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceUris.Evaluate("a", new Uri("b", UriKind.Relative), s_defaultSchemes));
    }

    // ------------------------------------------------------------------ normalization

    [TestMethod]
    [Requirement("FR-DIA-235")]
    [DataRow("HTTP://Example.COM:80/%7euser/a/./b/../c?q=%2f#frag", "http://example.com/~user/a/c?q=%2F")]
    [DataRow("https://example.com:443/", "https://example.com/")]
    [DataRow("https://example.com:8443/", "https://example.com:8443/")]
    [DataRow("https://example.com", "https://example.com/")]
    [DataRow("https://User@Example.com/", "https://User@example.com/")]
    [DataRow("file:///deck/a%2db.png", "file:///deck/a-b.png")]
    [DataRow("https://example.com/a%20b", "https://example.com/a%20b")]
    [DataRow("https://example.com/?", "https://example.com/?")]
    public void Normalize_AppliesRfc3986Section62(string uri, string expected)
    {
        Assert.AreEqual(expected, ResourceUris.Normalize(new Uri(uri)));
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public void Normalize_EquivalentUrisGiveEqualText()
    {
        string a = ResourceUris.Normalize(new Uri("HTTPS://EXAMPLE.com/%7Efoo/./bar/../baz.png"));
        string b = ResourceUris.Normalize(new Uri("https://example.com:443/~foo/baz.png#top"));

        Assert.AreEqual(a, b);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public void Normalize_RelativeOrNullUri_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceUris.Normalize(null!));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceUris.Normalize(new Uri("a/b", UriKind.Relative)));
    }

    // ------------------------------------------------------------------ data URIs (FR-DIA-236)

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_Base64WithMediaType_Decodes()
    {
        DataUriContent content = Decode("data:image/png;base64,iVBORw0KGgo=");

        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, content.Bytes.ToArray());
        Assert.AreEqual("image/png", content.MediaType);
        Assert.IsNull(content.Charset);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_PercentEncodedWithMediaTypeAndCharset_Decodes()
    {
        DataUriContent content = Decode("data:Text/Plain;charset=utf-8,Hello%20W%C3%B6rld%21");

        Assert.AreEqual("Hello W\u00f6rld!", Encoding.UTF8.GetString(content.Bytes.Span));
        Assert.AreEqual("text/plain", content.MediaType);
        Assert.AreEqual("utf-8", content.Charset);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_QuotedCharsetAndFurtherParameters_AreRead()
    {
        DataUriContent content = Decode("data:text/html;name=a.html;charset=\"UTF-16\";base64,PGI+");

        Assert.AreEqual("text/html", content.MediaType);
        Assert.AreEqual("UTF-16", content.Charset);
        Assert.AreEqual("<b>", Encoding.ASCII.GetString(content.Bytes.Span));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_WithoutMediaType_DefaultsToTextPlainUsAscii()
    {
        DataUriContent plain = Decode("data:,Hello");
        DataUriContent encoded = Decode("data:;base64,SGVsbG8=");
        DataUriContent onlyParameter = Decode("data:;charset=utf-8,Hi");

        Assert.AreEqual("text/plain", plain.MediaType);
        Assert.AreEqual("US-ASCII", plain.Charset);
        Assert.AreEqual("Hello", Encoding.ASCII.GetString(plain.Bytes.Span));
        Assert.AreEqual("text/plain", encoded.MediaType);
        Assert.AreEqual("Hello", Encoding.ASCII.GetString(encoded.Bytes.Span));
        Assert.AreEqual("text/plain", onlyParameter.MediaType);
        Assert.AreEqual("utf-8", onlyParameter.Charset);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_EmptyData_DecodesToNoBytes()
    {
        Assert.AreEqual(0, Decode("data:text/plain,").Bytes.Length);
        Assert.AreEqual(0, Decode("data:text/plain;base64,").Bytes.Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    [DataRow("data:;base64,SGVsbG8", "Hello")]
    [DataRow("data:;base64,SGVsbG8h", "Hello!")]
    [DataRow("data:;base64,SGVsbA==", "Hell")]
    [DataRow("data:;base64,SGVs\r\nbG8=", "Hello")]
    [DataRow("data:;base64,SGVs bG8=", "Hello")]
    [DataRow("data:;base64,SGVsbG8%3D", "Hello")]
    [DataRow("data:;base64,SGVsbG8=%20", "Hello")]
    [DataRow("DATA:;BASE64,SGVsbG8=", "Hello")]
    [DataRow("  data:;base64,SGVsbG8=\n", "Hello")]
    [DataRow("data:;base64,SGVsbG8=#fragment", "Hello")]
    public void DataUri_Base64Variants_Decode(string reference, string expected)
    {
        Assert.AreEqual(expected, Encoding.ASCII.GetString(Decode(reference).Bytes.Span));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_PercentEncodedNonAsciiAndLiteralCharacters_BecomeUtf8()
    {
        DataUriContent content = Decode("data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg'>\u00e9\U0001F600</svg>");

        Assert.AreEqual("<svg xmlns='http://www.w3.org/2000/svg'>\u00e9\U0001F600</svg>", Encoding.UTF8.GetString(content.Bytes.Span));
        Assert.AreEqual("image/svg+xml", content.MediaType);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_FragmentIsNotPartOfTheData()
    {
        Assert.AreEqual("abc", Encoding.ASCII.GetString(Decode("data:,abc#ignored").Bytes.Span));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_TabsAndLineBreaksAreIgnoredEverywhere()
    {
        Assert.AreEqual("abcd", Encoding.ASCII.GetString(Decode("data:te\txt/pl\nain,a\tb\r\nc\nd").Bytes.Span));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_ContentWithinTheLimit_IsDecodedAtTheBoundary()
    {
        Assert.AreEqual(6, Decode("data:;base64,AAAAAAAA", 6).Bytes.Length);
        Assert.AreEqual(5, Decode("data:,Hello", 5).Bytes.Length);
        Assert.AreEqual(0, Decode("data:,", 0).Bytes.Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_ContentOverTheLimit_IsTooLargeAndAllocatesNothing()
    {
        Assert.AreEqual(DataUriStatus.TooLarge, DataUri.TryDecode("data:;base64,AAAAAAAA", 5, out DataUriContent? base64));
        Assert.IsNull(base64);
        Assert.AreEqual(DataUriStatus.TooLarge, DataUri.TryDecode("data:,Hello", 4, out DataUriContent? text));
        Assert.IsNull(text);
        Assert.AreEqual(DataUriStatus.TooLarge, DataUri.TryDecode("data:,%41", 0, out _));
        Assert.AreEqual(DataUriStatus.TooLarge, DataUri.TryDecode("data:,\u00e9", 1, out _));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_OversizedDataUri_IsCheckedAgainstTheDecodedSize()
    {
        const int Limit = 16 * 1024 * 1024;
        string over = "data:application/octet-stream;base64," + new string('A', ((Limit / 3) + 1) * 4);
        string at = "data:application/octet-stream;base64," + new string('A', (Limit / 3) * 4);

        Assert.AreEqual(DataUriStatus.TooLarge, DataUri.TryDecode(over, Limit, out DataUriContent? tooLarge));
        Assert.IsNull(tooLarge);
        Assert.AreEqual(DataUriStatus.Decoded, DataUri.TryDecode(at, Limit, out DataUriContent? fits));
        Assert.AreEqual((Limit / 3) * 3, fits!.Bytes.Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    [DataRow("http://example.com/")]
    [DataRow("data")]
    [DataRow("data:image/png;base64")]
    [DataRow("data:image/png")]
    [DataRow("data:image/png;base64,@@@@")]
    [DataRow("data:;base64,A")]
    [DataRow("data:;base64,AAAAA")]
    [DataRow("data:;base64,AA=A")]
    [DataRow("data:;base64,A===")]
    [DataRow("data:;base64,AAA==")]
    [DataRow("data:;base64,AB=")]
    [DataRow("data:;base64,A-A_")]
    [DataRow("data:;base64,%zz")]
    [DataRow("data:;base64,AA%2")]
    [DataRow("data:,%G0")]
    [DataRow("data:,abc%")]
    [DataRow("data:,ab%4")]
    [DataRow("data:,a\u0001b")]
    [DataRow("data:image,AA")]
    [DataRow("data:image/,AA")]
    [DataRow("data:/png,AA")]
    [DataRow("data:image/png/x,AA")]
    [DataRow("data:image/pn g,AA")]
    [DataRow("data:charset=utf-8,x")]
    public void DataUri_Malformed_IsReportedAsMalformed(string reference)
    {
        Assert.AreEqual(DataUriStatus.Malformed, DataUri.TryDecode(reference, 1024, out DataUriContent? content));
        Assert.IsNull(content);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_UnpairedSurrogateInTheData_IsMalformed()
    {
        string lone = "data:,a" + new string(['\ud800']) + "b";

        Assert.AreEqual(DataUriStatus.Malformed, DataUri.TryDecode(lone, 1024, out DataUriContent? content));
        Assert.IsNull(content);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    [DataRow("data:text/plain;charset,x", null)]
    [DataRow("data:text/plain;=utf-8,x", null)]
    [DataRow("data:text/plain;charset=\"utf-8,x", null)]
    [DataRow("data:text/plain;;charset=utf-8,x", "utf-8")]
    [DataRow("data:text/plain;base64;charset=utf-8,x", "utf-8")]
    [DataRow("data:text/plain;utf8;charset=utf-8,x", "utf-8")]
    public void DataUri_ParameterThatIsNotNameAndValue_IsIgnored(string reference, string? charset)
    {
        DataUriContent content = Decode(reference);

        Assert.AreEqual("text/plain", content.MediaType);
        Assert.AreEqual(charset, content.Charset);
        Assert.AreEqual("x", Encoding.ASCII.GetString(content.Bytes.Span));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_TryDecode_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => DataUri.TryDecode(null!, 1, out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DataUri.TryDecode("data:,a", -1, out _));
        Assert.ThrowsExactly<ArgumentNullException>(() => DataUri.IsDataUri(null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void DataUri_IsDataUri_RecognizesTheSchemeInAnyCase()
    {
        Assert.IsTrue(DataUri.IsDataUri("data:,a"));
        Assert.IsTrue(DataUri.IsDataUri("  DATA:,a"));
        Assert.IsFalse(DataUri.IsDataUri("database:,a"));
        Assert.IsFalse(DataUri.IsDataUri("img/data:a"));
        Assert.IsFalse(DataUri.IsDataUri(string.Empty));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public async Task DataUri_Bytes_FeedResourceContent()
    {
        DataUriContent content = Decode("data:image/gif;base64,R0lGODlhAQABAAAAACw=");

        var resource = ResourceContent.FromBytes(content.Bytes, content.MediaType);
        await using Stream stream = await resource.OpenAsync(CancellationToken.None);

        Assert.AreEqual(content.Bytes.Length, stream.Length);
        Assert.AreEqual("image/gif", resource.MediaType);
    }

    // ------------------------------------------------------------------ data URIs through Evaluate

    [TestMethod]
    [Requirement("FR-DIA-236")]
    [Requirement("FR-DIA-260")]
    public void Evaluate_DataUri_IsAcceptedWhenTheSchemeIsAllowed()
    {
        ResourceTargetCheck check = Evaluate("data:image/png;base64,iVBORw0KGgo=", new Uri("file:///deck/"));

        Assert.AreEqual(ResourceTargetOutcome.Accepted, check.Outcome);
        Assert.AreEqual("data", check.Scheme);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    [Requirement("FR-DIA-260")]
    public void Evaluate_DataUriWithoutTheDataSchemeAllowed_IsDenied()
    {
        HashSet<string> filesOnly = new(["file"], StringComparer.OrdinalIgnoreCase);

        ResourceTargetCheck check = ResourceUris.Evaluate("data:,a", null, filesOnly);

        Assert.AreEqual(ResourceTargetOutcome.SchemeNotAllowed, check.Outcome);
        Assert.AreEqual("data", check.Scheme);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public void Evaluate_HugeDataUri_IsAcceptedWithoutBuildingAnythingFromItsPayload()
    {
        string huge = "data:application/octet-stream;base64," + new string('A', 20 * 1024 * 1024);

        ResourceTargetCheck check = Evaluate(huge);

        Assert.AreEqual(ResourceTargetOutcome.Accepted, check.Outcome);
        Assert.AreEqual("data", check.Scheme);
    }
}
