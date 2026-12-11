// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Xml;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>Tests of <see cref="NamespaceDeclarations"/> (T06.06.07, FR-PKG-447): the order, duplicates and reserved prefixes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-447")]
public sealed class NamespaceDeclarationsTests
{
    private static string Order(NamespaceDeclarations declarations)
    {
        return string.Join(",", declarations.GetOrdered().Select(static pair => pair.Key.Length == 0 ? "(default)" : pair.Key));
    }

    [TestMethod]
    public void GetOrdered_ChapterOrderFirstThenAlphabetical()
    {
        var declarations = new NamespaceDeclarations(["a", "r", "p"]);
        foreach (string prefix in new[] { "x14", "p", "mc", "a", "v", "r", "Z" })
        {
            Assert.IsTrue(declarations.Add(prefix, "urn:" + prefix));
        }

        Assert.AreEqual("a,r,p,Z,mc,v,x14", Order(declarations));
        Assert.AreEqual(7, declarations.Count);
    }

    [TestMethod]
    public void GetOrdered_ChapterPrefixesThatAreNotAdded_AreSkipped()
    {
        var declarations = new NamespaceDeclarations(["a", "r", "p", "a"]);
        _ = declarations.Add("p", "urn:p");
        _ = declarations.Add("a", "urn:a");

        Assert.AreEqual("a,p", Order(declarations));
    }

    [TestMethod]
    public void GetOrdered_DefaultNamespace_IsFirstOfTheAlphabeticalOnes()
    {
        var declarations = new NamespaceDeclarations(["r"]);
        _ = declarations.Add("b", "urn:b");
        _ = declarations.Add(string.Empty, "urn:d");
        _ = declarations.Add("r", "urn:r");

        Assert.AreEqual("r,(default),b", Order(declarations));
    }

    [TestMethod]
    public void Add_SameDeclarationTwice_IsKeptOnce()
    {
        var declarations = new NamespaceDeclarations();

        Assert.IsTrue(declarations.Add("p", "urn:p"));
        Assert.IsFalse(declarations.Add("p", "urn:p"));

        Assert.AreEqual(1, declarations.Count);
        Assert.IsTrue(declarations.TryGetNamespace("p", out string? uri));
        Assert.AreEqual("urn:p", uri);
        Assert.IsFalse(declarations.TryGetNamespace("q", out string? missing));
        Assert.IsNull(missing);
    }

    [TestMethod]
    public void Add_SamePrefixForAnotherNamespace_Throws()
    {
        var declarations = new NamespaceDeclarations();
        _ = declarations.Add("p", "urn:p");

        Assert.ThrowsExactly<ArgumentException>(() => declarations.Add("p", "urn:other"));
    }

    [TestMethod]
    public void Add_SameNamespaceUnderTwoPrefixes_IsAllowed()
    {
        var declarations = new NamespaceDeclarations();

        Assert.IsTrue(declarations.Add("p", "urn:p"));
        Assert.IsTrue(declarations.Add("p2", "urn:p"));

        Assert.AreEqual(2, declarations.Count);
    }

    [TestMethod]
    public void Add_XmlPrefixWithItsNamespace_IsNotWritten()
    {
        var declarations = new NamespaceDeclarations();

        Assert.IsFalse(declarations.Add("xml", "http://www.w3.org/XML/1998/namespace"));

        Assert.AreEqual(0, declarations.Count);
    }

    [TestMethod]
    [DataRow("xml", "urn:x")]
    [DataRow("x", "http://www.w3.org/XML/1998/namespace")]
    [DataRow("xmlns", "urn:x")]
    [DataRow("x", "http://www.w3.org/2000/xmlns/")]
    [DataRow("a:b", "urn:x")]
    [DataRow("1a", "urn:x")]
    [DataRow("a b", "urn:x")]
    [DataRow("p", "")]
    public void Add_InvalidDeclaration_Throws(string prefix, string namespaceUri)
    {
        var declarations = new NamespaceDeclarations();

        Assert.Throws<ArgumentException>(() => declarations.Add(prefix, namespaceUri));
    }

    [TestMethod]
    public void Arguments_Null_Throw()
    {
        var declarations = new NamespaceDeclarations();

        Assert.ThrowsExactly<ArgumentNullException>(() => new NamespaceDeclarations(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new NamespaceDeclarations([null!]));
        Assert.ThrowsExactly<ArgumentNullException>(() => declarations.Add(null!, "urn:x"));
        Assert.ThrowsExactly<ArgumentNullException>(() => declarations.Add("x", null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => declarations.WriteTo(null!));
    }
}
