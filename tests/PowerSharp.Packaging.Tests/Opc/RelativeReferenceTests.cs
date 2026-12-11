// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// Resolving relative references against a part and making them (T06.02.03, FR-PKG-108, FR-PKG-109, FR-PKG-162). The expected values of the
/// resolution table are the normal and abnormal examples of RFC 3986 clause 5.4 for the base <c>/b/c/d;p</c>, with the results that are not
/// part names (a query, a scheme, a folder, a reference above the root) marked as failures; the others are written out from the clauses of
/// RFC 3986 and not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-108")]
[Requirement("FR-PKG-109")]
[Requirement("FR-PKG-162")]
public sealed class RelativeReferenceTests
{
    private const string Rfc3986Base = "/b/c/d;p";

    private static readonly string[] s_segmentAlphabet = ["a", "B", "ppt", "slides", "x.y", "_rels", "a%20b", "caf%C3%A9", "n:1", "..b", "c-d"];

    [TestMethod]
    // RFC 3986 clause 5.4.1, normal examples. A result with a query or a trailing slash is not a part name.
    [DataRow("g", "/b/c/g")]
    [DataRow("./g", "/b/c/g")]
    [DataRow("g/", null)]
    [DataRow("/g", "/g")]
    [DataRow("?y", null)]
    [DataRow("g?y", null)]
    [DataRow("g#s", "/b/c/g")]
    [DataRow("g?y#s", null)]
    [DataRow(";x", "/b/c/;x")]
    [DataRow("g;x", "/b/c/g;x")]
    [DataRow("g;x?y#s", null)]
    [DataRow("", "/b/c/d;p")]
    [DataRow(".", null)]
    [DataRow("./", null)]
    [DataRow("..", null)]
    [DataRow("../", null)]
    [DataRow("../g", "/b/g")]
    [DataRow("../..", null)]
    [DataRow("../../", null)]
    [DataRow("../../g", "/g")]
    // RFC 3986 clause 5.4.2, abnormal examples. "../../../g" climbs above the root and is rejected here (RFC clause 5.2.4 would drop the surplus).
    [DataRow("../../../g", null)]
    [DataRow("../../../../g", null)]
    [DataRow("/./g", "/g")]
    [DataRow("/../g", null)]
    [DataRow("g.", null)]
    [DataRow(".g", "/b/c/.g")]
    [DataRow("g..", null)]
    [DataRow("..g", "/b/c/..g")]
    [DataRow("./../g", "/b/g")]
    [DataRow("./g/.", null)]
    [DataRow("g/./h", "/b/c/g/h")]
    [DataRow("g/../h", "/b/c/h")]
    [DataRow("g;x=1/./y", "/b/c/g;x=1/y")]
    [DataRow("g;x=1/../y", "/b/c/y")]
    [DataRow("g?y/./x", null)]
    [DataRow("g#s/./x", "/b/c/g")]
    [DataRow("g#s/../x", "/b/c/g")]
    // A reference with a scheme or an authority is not relative.
    [DataRow("g:h", null)]
    [DataRow("http://a/b/c/g", null)]
    [DataRow("mailto:a@b.c", null)]
    [DataRow("//g", null)]
    [DataRow("//g/b.xml", null)]
    public void TryResolve_Rfc3986Examples_GiveTheExpectedPartOrFail(string reference, string? expected)
    {
        var source = PartName.Parse(Rfc3986Base);

        bool resolved = source.TryResolve(reference, out PartName target);

        Assert.AreEqual(expected is not null, resolved, reference);
        Assert.AreEqual(expected ?? string.Empty, target.Value, reference);
    }

    [TestMethod]
    // A sibling of the source, with and without "./".
    [DataRow("/ppt/presentation.xml", "slides/slide1.xml", "/ppt/slides/slide1.xml")]
    [DataRow("/ppt/presentation.xml", "./slides/slide1.xml", "/ppt/slides/slide1.xml")]
    [DataRow("/ppt/slides/slide1.xml", "slide2.xml", "/ppt/slides/slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "./slide2.xml", "/ppt/slides/slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "slide1.xml", "/ppt/slides/slide1.xml")]
    // A parent and further ancestors.
    [DataRow("/ppt/slides/slide1.xml", "../slideLayouts/slideLayout1.xml", "/ppt/slideLayouts/slideLayout1.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../media/image1.png", "/ppt/media/image1.png")]
    [DataRow("/ppt/slides/slide1.xml", "../../docProps/core.xml", "/docProps/core.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../../x.xml", "/x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../slides/../slides/slide9.xml", "/ppt/slides/slide9.xml")]
    [DataRow("/a/b/c/d/e.xml", "../../x/../y.xml", "/a/b/y.xml")]
    [DataRow("/a/b/c/d/e.xml", "./../.././f/./g.xml", "/a/b/f/g.xml")]
    // The root-relative form is independent of the source.
    [DataRow("/ppt/slides/slide1.xml", "/ppt/presentation.xml", "/ppt/presentation.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/../x.xml", "/x.xml")]
    [DataRow("/a.xml", "/b.xml", "/b.xml")]
    // The source is in the root folder.
    [DataRow("/a.xml", "b.xml", "/b.xml")]
    [DataRow("/a.xml", "x/../b.xml", "/b.xml")]
    [DataRow("/a.xml", "x/y/../../b.xml", "/b.xml")]
    // The fragment is not part of the name.
    [DataRow("/ppt/slides/slide1.xml", "slide2.xml#top", "/ppt/slides/slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "slide2.xml#", "/ppt/slides/slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "#anchor", "/ppt/slides/slide1.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../x.xml#a#b", "/ppt/x.xml")]
    // An empty reference is the source itself.
    [DataRow("/ppt/slides/slide1.xml", "", "/ppt/slides/slide1.xml")]
    // Percent-encoded segments are kept, and the hexadecimal digits and non-ASCII characters are put in canonical form by the part name.
    [DataRow("/ppt/slides/slide1.xml", "a%20b.xml", "/ppt/slides/a%20b.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../my%20media/caf%c3%a9.png", "/ppt/my%20media/caf%C3%A9.png")]
    [DataRow("/ppt/slides/slide1.xml", "caf\u00E9.xml", "/ppt/slides/caf%C3%A9.xml")]
    [DataRow("/ppt/my%20slides/slide1.xml", "../x.xml", "/ppt/x.xml")]
    [DataRow("/ppt/my%20slides/slide1.xml", "x.xml", "/ppt/my%20slides/x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "./a:b.xml", "/ppt/slides/a:b.xml")]
    [DataRow("/ppt/slides/slide1.xml", "x/a:b.xml", "/ppt/slides/x/a:b.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/a:b.xml", "/a:b.xml")]
    // The case of letters is kept as written.
    [DataRow("/PPT/Slides/Slide1.xml", "Slide2.XML", "/PPT/Slides/Slide2.XML")]
    [DataRow("/PPT/Slides/Slide1.xml", "../MEDIA/x.png", "/PPT/MEDIA/x.png")]
    public void TryResolve_ReferenceAgainstSource_ResolvesToTheExpectedPart(string source, string reference, string expected)
    {
        Assert.IsTrue(PartName.Parse(source).TryResolve(reference, out PartName target), reference);
        Assert.AreEqual(expected, target.Value);
    }

    [TestMethod]
    // Above the root.
    [DataRow("/ppt/slides/slide1.xml", "../../../x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "../../../../../../x.xml")]
    [DataRow("/a.xml", "../b.xml")]
    [DataRow("/a.xml", "./../b.xml")]
    [DataRow("/a/b.xml", "../../c.xml")]
    [DataRow("/a/b.xml", "x/../../../c.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/../x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/../../x.xml")]
    // A result in a folder or without a name.
    [DataRow("/ppt/slides/slide1.xml", "..")]
    [DataRow("/ppt/slides/slide1.xml", "../")]
    [DataRow("/ppt/slides/slide1.xml", "../..")]
    [DataRow("/ppt/slides/slide1.xml", "x/..")]
    [DataRow("/ppt/slides/slide1.xml", "slides/")]
    [DataRow("/ppt/slides/slide1.xml", "/")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/")]
    [DataRow("/ppt/slides/slide1.xml", "x.xml/.")]
    [DataRow("/ppt/slides/slide1.xml", "./.")]
    // Segments that are not valid in a part name, kept after the dot segments are gone.
    [DataRow("/ppt/slides/slide1.xml", "a//b.xml")]
    [DataRow("/ppt/slides/slide1.xml", "//b.xml")]
    [DataRow("/ppt/slides/slide1.xml", "x.xml.")]
    [DataRow("/ppt/slides/slide1.xml", "a/b./c.xml")]
    [DataRow("/ppt/slides/slide1.xml", "a b.xml")]
    [DataRow("/ppt/slides/slide1.xml", "..\\media\\x.png")]
    [DataRow("/ppt/slides/slide1.xml", "a%2Fb.xml")]
    [DataRow("/ppt/slides/slide1.xml", "a%5Cb.xml")]
    [DataRow("/ppt/slides/slide1.xml", "a%41.xml")]
    [DataRow("/ppt/slides/slide1.xml", "%2E%2E/x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "%2e/x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "a%2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "a%.xml")]
    [DataRow("/ppt/slides/slide1.xml", "x[1].xml")]
    [DataRow("/ppt/slides/slide1.xml", "\uD800.xml")]
    // A query, a scheme or an authority.
    [DataRow("/ppt/slides/slide1.xml", "x.xml?v=1")]
    [DataRow("/ppt/slides/slide1.xml", "?v=1")]
    [DataRow("/ppt/slides/slide1.xml", "?v=1#top")]
    [DataRow("/ppt/slides/slide1.xml", "https://example.com/x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "file:///c:/x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "mailto:someone@example.com")]
    [DataRow("/ppt/slides/slide1.xml", "a:b.xml")]
    [DataRow("/ppt/slides/slide1.xml", "1:x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "//example.com/x.xml")]
    public void TryResolve_ReferenceThatDoesNotResolve_Fails_AndGivesDefault(string source, string reference)
    {
        Assert.IsFalse(PartName.Parse(source).TryResolve(reference, out PartName target), reference);
        Assert.AreEqual(default, target);
        Assert.AreEqual(string.Empty, target.Value);

        Assert.IsFalse(PartName.Parse(source).TryResolve(reference, out PartName target3, out string? fragment), reference);
        Assert.AreEqual(default, target3);
        Assert.IsNull(fragment);
    }

    [TestMethod]
    [DataRow("slide2.xml", "/ppt/slides/slide2.xml", null)]
    [DataRow("slide2.xml#", "/ppt/slides/slide2.xml", "")]
    [DataRow("slide2.xml#top", "/ppt/slides/slide2.xml", "top")]
    [DataRow("../notesSlides/notesSlide1.xml#_Toc123", "/ppt/notesSlides/notesSlide1.xml", "_Toc123")]
    [DataRow("#anchor", "/ppt/slides/slide1.xml", "anchor")]
    [DataRow("#", "/ppt/slides/slide1.xml", "")]
    [DataRow("", "/ppt/slides/slide1.xml", null)]
    // The fragment is kept as written: no decoding, no case change, and a second '#', a '/', a '?' or dot segments in it are plain text.
    [DataRow("x.xml#a%20B", "/ppt/slides/x.xml", "a%20B")]
    [DataRow("x.xml#a#b", "/ppt/slides/x.xml", "a#b")]
    [DataRow("x.xml#../y?z/", "/ppt/slides/x.xml", "../y?z/")]
    [DataRow("x.xml#caf\u00E9 \\", "/ppt/slides/x.xml", "caf\u00E9 \\")]
    [DataRow("x.xml#slide=2&x", "/ppt/slides/x.xml", "slide=2&x")]
    public void TryResolve_WithFragment_ReturnsTheFragmentAsWritten(string reference, string expectedTarget, string? expectedFragment)
    {
        var source = PartName.Parse("/ppt/slides/slide1.xml");

        Assert.IsTrue(source.TryResolve(reference, out PartName target, out string? fragment), reference);
        Assert.AreEqual(expectedTarget, target.Value);
        Assert.AreEqual(expectedFragment, fragment);

        // The overload without the fragment resolves to the same part.
        Assert.IsTrue(source.TryResolve(reference, out PartName withoutFragment));
        Assert.AreEqual(target, withoutFragment);
    }

    [TestMethod]
    public void TryResolve_NullReference_Fails()
    {
        var source = PartName.Parse("/ppt/slides/slide1.xml");

        Assert.IsFalse(source.TryResolve(null!, out PartName target));
        Assert.AreEqual(default, target);
        Assert.IsFalse(source.TryResolve(null!, out PartName target2, out string? fragment));
        Assert.AreEqual(default, target2);
        Assert.IsNull(fragment);
    }

    [TestMethod]
    public void TryResolve_DefaultSource_Fails()
    {
        PartName source = default;

        Assert.IsFalse(source.TryResolve("a.xml", out PartName target));
        Assert.AreEqual(default, target);
        Assert.IsFalse(source.TryResolve("", out PartName empty));
        Assert.AreEqual(default, empty);
        Assert.IsFalse(source.TryResolve("/a.xml", out PartName absolute, out string? fragment));
        Assert.AreEqual(default, absolute);
        Assert.IsNull(fragment);
    }

    [TestMethod]
    public void TryResolve_ResultFollowsThePartNameLimit_OfTheCanonicalForm()
    {
        // The source folder takes 1,001 characters, so a name of 23 characters fits and one of 24 does not.
        string folder = "/" + string.Concat(Enumerable.Repeat("aaaaaaaaa/", 99)) + "bbbbbbbbb/"; // 1 + 990 + 10 = 1001 characters
        Assert.AreEqual(1001, folder.Length);
        var source = PartName.Parse(folder + "s.xml");

        Assert.IsTrue(source.TryResolve(new string('n', 23), out PartName fits));
        Assert.AreEqual(1024, fits.Value.Length);
        Assert.AreEqual(folder + new string('n', 23), fits.Value);

        Assert.IsFalse(source.TryResolve(new string('n', 24), out _));

        // The limit is on the canonical form: a non-ASCII character becomes at least six characters.
        Assert.IsTrue(source.TryResolve(new string('n', 17) + "\u00E9", out PartName encoded));
        Assert.AreEqual(1001 + 17 + 6, encoded.Value.Length);
        Assert.IsFalse(source.TryResolve(new string('n', 18) + "\u00E9", out _));

        // A reference longer than the limit that resolves to a short name is fine; a long one that stays long is not. Neither costs a buffer
        // of the size of the reference.
        string climbs = string.Concat(Enumerable.Repeat("x/../", 5000)) + "ok.xml";
        Assert.IsTrue(source.TryResolve(climbs, out PartName shortName));
        Assert.AreEqual(folder + "ok.xml", shortName.Value);
        Assert.IsFalse(source.TryResolve(new string('n', 100_000), out _));
        Assert.IsFalse(source.TryResolve(string.Concat(Enumerable.Repeat("../", 100_000)) + "x.xml", out _));
        Assert.IsFalse(source.TryResolve(string.Concat(Enumerable.Repeat("a/", 100_000)) + "x.xml", out _));
        Assert.IsFalse(source.TryResolve(new string('.', 100_000), out _));
        Assert.IsFalse(source.TryResolve(new string('/', 100_000), out _));
    }

    [TestMethod]
    public void TryResolve_ClimbingExactlyToTheRoot_IsAllowed()
    {
        var source = PartName.Parse("/a/b/c/d.xml");

        Assert.IsTrue(source.TryResolve("../../../x.xml", out PartName root));
        Assert.AreEqual("/x.xml", root.Value);
        Assert.IsFalse(source.TryResolve("../../../../x.xml", out _));
    }

    [TestMethod]
    [DataRow("/ppt/presentation.xml", "/ppt/presentation.xml", "presentation.xml")]
    [DataRow("/ppt/presentation.xml", "/ppt/slides/slide1.xml", "slides/slide1.xml")]
    [DataRow("/ppt/presentation.xml", "/ppt/slides/_rels/slide1.xml.rels", "slides/_rels/slide1.xml.rels")]
    [DataRow("/ppt/presentation.xml", "/ppt/slideMasters/slideMaster1.xml", "slideMasters/slideMaster1.xml")]
    [DataRow("/ppt/presentation.xml", "/ppt/theme/theme1.xml", "theme/theme1.xml")]
    [DataRow("/ppt/presentation.xml", "/docProps/app.xml", "../docProps/app.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/slideLayouts/slideLayout1.xml", "../slideLayouts/slideLayout1.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml", "slide2.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/slides/slide1.xml", "slide1.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/media/image1.png", "../media/image1.png")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/presentation.xml", "../presentation.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/docProps/core.xml", "../../docProps/core.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/x.xml", "../../x.xml")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/slides/notes/n.xml", "notes/n.xml")]
    [DataRow("/a/b/c/d.xml", "/a/b/e/f/g.xml", "../e/f/g.xml")]
    [DataRow("/a/b/c/d.xml", "/a/x/c/d.xml", "../../x/c/d.xml")]
    [DataRow("/a/b/c/d.xml", "/b/c/d.xml", "../../../b/c/d.xml")]
    [DataRow("/a.xml", "/b.xml", "b.xml")]
    [DataRow("/a.xml", "/p/q/b.xml", "p/q/b.xml")]
    [DataRow("/a/b.xml", "/b.xml", "../b.xml")]
    // The shared folders are found whole segment by whole segment: "/ppt" is not a folder prefix of "/pptx".
    [DataRow("/ppt/a.xml", "/pptx/a.xml", "../pptx/a.xml")]
    [DataRow("/ppt/slides/a.xml", "/ppt/slides2/a.xml", "../slides2/a.xml")]
    // A file of the source's name as a folder of the target.
    [DataRow("/a/b", "/a/b/c", "b/c")]
    [DataRow("/a/b", "/a", "../a")]
    // The folders are compared like part names: ignoring the case of ASCII letters.
    [DataRow("/PPT/Slides/a.xml", "/ppt/slides/B.xml", "B.xml")]
    [DataRow("/PPT/Slides/a.xml", "/ppt/media/B.xml", "../media/B.xml")]
    // Percent-encoded and non-ASCII names.
    [DataRow("/ppt/my%20slides/a.xml", "/ppt/my%20slides/b%20c.xml", "b%20c.xml")]
    [DataRow("/ppt/caf%C3%A9/a.xml", "/ppt/caf%C3%A9/b.xml", "b.xml")]
    [DataRow("/ppt/caf%C3%A9/a.xml", "/ppt/cafe/b.xml", "../cafe/b.xml")]
    // A first segment with a colon would read as a scheme.
    [DataRow("/ppt/a.xml", "/ppt/b:c.xml", "./b:c.xml")]
    [DataRow("/ppt/a.xml", "/ppt/b:c/d.xml", "./b:c/d.xml")]
    [DataRow("/ppt/a.xml", "/ppt/b/c:d.xml", "b/c:d.xml")]
    [DataRow("/ppt/x/a.xml", "/ppt/b:c.xml", "../b:c.xml")]
    [DataRow("/a.xml", "/b:c.xml", "./b:c.xml")]
    public void MakeRelative_ReturnsTheShortestForm(string source, string target, string expected)
    {
        string relative = PartName.Parse(source).MakeRelative(PartName.Parse(target));

        Assert.AreEqual(expected, relative);
        Assert.IsTrue(PartName.Parse(source).TryResolve(relative, out PartName resolved));
        Assert.AreEqual(PartName.Parse(target), resolved);
    }

    [TestMethod]
    public void MakeRelative_SamePairTwice_GivesTheSameText()
    {
        var source = PartName.Parse("/ppt/slides/slide1.xml");
        var target = PartName.Parse("/ppt/media/image1.png");

        string first = source.MakeRelative(target);
        string second = source.MakeRelative(PartName.Parse("/ppt/media/image1.png"));

        Assert.AreEqual(first, second);
        Assert.AreEqual("../media/image1.png", first);
    }

    [TestMethod]
    public void MakeRelative_DefaultSourceOrTarget_Throws()
    {
        var part = PartName.Parse("/a.xml");

        Assert.ThrowsExactly<InvalidOperationException>(() => default(PartName).MakeRelative(part));
        Assert.ThrowsExactly<ArgumentException>(() => part.MakeRelative(default));
        Assert.ThrowsExactly<InvalidOperationException>(() => default(PartName).MakeRelative(default));
    }

    [TestMethod]
    public void MakeRelative_Random_HasTheShapeOfAShortestReference()
    {
        Random random = new(20261211);
        for (int i = 0; i < 1000; i++)
        {
            PartName source = RandomPartName(random);
            PartName target = RandomPartName(random);
            string relative = source.MakeRelative(target);

            // The shape of a shortest reference: zero or more "../" first, never one after another segment, and no "." segment except the
            // leading "./" that guards a colon.
            string[] segments = relative.Split('/');
            int ups = 0;
            while (ups < segments.Length && segments[ups] == "..")
            {
                ups++;
            }

            for (int k = ups; k < segments.Length; k++)
            {
                Assert.AreNotEqual("..", segments[k], relative);
                Assert.IsTrue(segments[k] != "." || (k == 0 && segments.Length > 1 && segments[1].Contains(':', StringComparison.Ordinal)), relative);
                Assert.AreNotEqual(string.Empty, segments[k], relative);
            }

            // The number of "../" is the number of source folders that the target does not share, found here by comparing the folder lists.
            string[] sourceFolders = source.Value.Split('/')[1..^1];
            string[] targetFolders = target.Value.Split('/')[1..^1];
            int shared = 0;
            while (shared < sourceFolders.Length && shared < targetFolders.Length
                && string.Equals(sourceFolders[shared], targetFolders[shared], StringComparison.OrdinalIgnoreCase))
            {
                shared++;
            }

            Assert.AreEqual(sourceFolders.Length - shared, ups, $"{source.Value} -> {target.Value}: {relative}");
            Assert.AreEqual(targetFolders.Length - shared + 1, segments.Length - ups - (segments[ups] == "." ? 1 : 0), $"{source.Value} -> {target.Value}: {relative}");
        }
    }

    [TestMethod]
    public void TryResolve_OfMakeRelative_ReturnsTheTarget_For1000RandomPairs()
    {
        Random random = new(3986);
        for (int i = 0; i < 1000; i++)
        {
            PartName source = RandomPartName(random);
            PartName target = RandomPartName(random);

            string relative = source.MakeRelative(target);

            Assert.IsTrue(source.TryResolve(relative, out PartName resolved), $"{source.Value} -> {target.Value}: {relative}");
            Assert.AreEqual(target, resolved, $"{source.Value} -> {target.Value}: {relative}");
        }
    }

    [TestMethod]
    public void TryResolve_Random_AgreesWithAForwardStackModelOfRfc3986()
    {
        // The model is the algorithm of RFC 3986 clause 5.2.4 written as a stack of segments from the first to the last, which is the opposite
        // order from the code under test, with the two differences that this task specifies: no climbing above the root and no result in a folder.
        Random random = new(5_2_4);
        string[] pieces = ["a", "bb", "..", "..", ".", "c.d", "x%20y", "", "q:r"];
        int resolvedCount = 0;
        for (int i = 0; i < 4000; i++)
        {
            PartName source = RandomPartName(random);
            bool absolute = random.Next(5) == 0;
            int count = random.Next(1, 7);
            StringBuilder reference = new(absolute ? "/" : string.Empty);
            for (int k = 0; k < count; k++)
            {
                if (k > 0)
                {
                    reference.Append('/');
                }

                reference.Append(pieces[random.Next(pieces.Length)]);
            }

            string? expected = ModelResolve(source.Value, reference.ToString());
            bool resolved = source.TryResolve(reference.ToString(), out PartName actual);

            Assert.AreEqual(expected is not null, resolved, $"{source.Value} + {reference}");
            if (expected is not null)
            {
                resolvedCount++;
                Assert.AreEqual(expected, actual.Value, $"{source.Value} + {reference}");
            }
        }

        // The generator must reach both outcomes often enough for the comparison to mean something.
        Assert.IsGreaterThan(300, resolvedCount);
        Assert.IsLessThan(3700, resolvedCount);
    }

    // The model of the resolution. Returns the canonical name or null. Segments in the generator are valid part-name segments or "", "." and
    // "..", so the model only has to apply the dot segments and the rules about folders; the part-name validation of the rest is by TryParse.
    private static string? ModelResolve(string source, string reference)
    {
        if (reference.Length == 0)
        {
            return source;
        }

        // An authority, or a first segment with a colon.
        if (reference.StartsWith("//", StringComparison.Ordinal) || (!reference.StartsWith('/') && reference.Split('/')[0].Contains(':', StringComparison.Ordinal)))
        {
            return null;
        }

        List<string> stack = [];
        string[] referenceSegments;
        if (reference.StartsWith('/'))
        {
            referenceSegments = reference[1..].Split('/');
        }
        else
        {
            string[] sourceSegments = source[1..].Split('/');
            stack.AddRange(sourceSegments[..^1]);
            referenceSegments = reference.Split('/');
        }

        for (int i = 0; i < referenceSegments.Length; i++)
        {
            string segment = referenceSegments[i];
            bool isLast = i == referenceSegments.Length - 1;
            if (segment == "..")
            {
                if (stack.Count == 0)
                {
                    return null;
                }

                stack.RemoveAt(stack.Count - 1);
                if (isLast)
                {
                    return null;
                }
            }
            else if (segment == ".")
            {
                if (isLast)
                {
                    return null;
                }
            }
            else
            {
                if (segment.Length == 0)
                {
                    // An empty segment is an empty segment of the name, which no part name has, unless a later ".." removes it.
                    if (isLast)
                    {
                        return null;
                    }
                }

                stack.Add(segment);
            }
        }

        // An empty segment that was not removed makes the name invalid.
        if (stack.Contains(string.Empty))
        {
            return null;
        }

        // A segment that ends with a dot is not a part name segment; "x%20y" is a valid escape of a space.
        return "/" + string.Join('/', stack);
    }

    private static PartName RandomPartName(Random random)
    {
        int folders = random.Next(0, 5);
        StringBuilder text = new();
        for (int i = 0; i < folders; i++)
        {
            text.Append('/').Append(s_segmentAlphabet[random.Next(s_segmentAlphabet.Length)]);
            if (random.Next(4) == 0)
            {
                // The same folder in another case, so that the names are equivalent but not equal.
                text[^1] = char.ToUpperInvariant(text[^1]);
            }
        }

        text.Append('/').Append(s_segmentAlphabet[random.Next(s_segmentAlphabet.Length)]);
        return PartName.Parse(text.ToString());
    }
}
