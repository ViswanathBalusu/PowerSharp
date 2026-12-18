// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The overload of <see cref="ContentTypesWriter"/> that takes the decided <c>Default</c> and <c>Override</c> lists (T21.02.04; FR-PKG-138,
/// SR-PKG-002, SR-PKG-003). The expected documents are typed from the ordering rules of the requirements.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-138")]
[Requirement("SR-PKG-002")]
[Requirement("SR-PKG-003")]
public sealed class ContentTypesWriterExplicitEntriesTests
{
    private const string Ns = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Rels = "application/vnd.openxmlformats-package.relationships+xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static string Write(KeyValuePair<string, string>[] defaults, KeyValuePair<PartName, string>[] overrides)
    {
        using var output = new MemoryStream();
        ContentTypesWriter.Write(defaults, overrides, output);
        Assert.IsTrue(output.CanWrite, "The writer must not close the stream.");
        return Encoding.UTF8.GetString(output.ToArray());
    }

    private static KeyValuePair<string, string> D(string extension, string contentType)
    {
        return new KeyValuePair<string, string>(extension, contentType);
    }

    private static KeyValuePair<PartName, string> O(string name, string contentType)
    {
        return new KeyValuePair<PartName, string>(PartName.Parse(name), contentType);
    }

    [TestMethod]
    public void Write_Entries_AreSortedAndDefaultsComeFirst()
    {
        string actual = Write(
            [D("zzz", "text/x-z"), D("dat", "application/x-d"), D("xml", "application/xml"), D("rels", Rels)],
            [O("/b/Z.xml", "text/x-1"), O("/b/a.xml", "text/x-2")]);

        string expected = Declaration + "<Types xmlns=\"" + Ns + "\">"
            + "<Default Extension=\"dat\" ContentType=\"application/x-d\" />"
            + "<Default Extension=\"rels\" ContentType=\"" + Rels + "\" />"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\" />"
            + "<Default Extension=\"zzz\" ContentType=\"text/x-z\" />"
            + "<Override PartName=\"/b/a.xml\" ContentType=\"text/x-2\" />"
            + "<Override PartName=\"/b/Z.xml\" ContentType=\"text/x-1\" />"
            + "</Types>";
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Write_NoEntries_AddsTheRelsAndXmlDefaults()
    {
        string expected = Declaration + "<Types xmlns=\"" + Ns + "\">"
            + "<Default Extension=\"rels\" ContentType=\"" + Rels + "\" />"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\" />"
            + "</Types>";
        Assert.AreEqual(expected, Write([], []));
    }

    [TestMethod]
    public void Write_Invalid_Throws()
    {
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesWriter.Write([D("", "a/b")], [], output));
        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesWriter.Write([D(".png", "image/png")], [], output));
        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesWriter.Write([D("PNG", "image/png")], [], output));
        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesWriter.Write([D("png", "image/png"), D("png", "image/png")], [], output));
        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesWriter.Write([D("png", "nonsense")], [], output));
        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesWriter.Write([], [O("/a.xml", "a/b"), O("/A.XML", "a/b")], output));
        Assert.ThrowsExactly<ArgumentException>(() => ContentTypesWriter.Write([], [new KeyValuePair<PartName, string>(default, "a/b")], output));
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentTypesWriter.Write((IEnumerable<KeyValuePair<string, string>>)null!, [], output));
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentTypesWriter.Write([], null!, output));
        Assert.ThrowsExactly<ArgumentNullException>(() => ContentTypesWriter.Write([], [], null!));
    }
}
