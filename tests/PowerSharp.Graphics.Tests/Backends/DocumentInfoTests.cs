// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Backends;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-070")]
[Requirement("FR-DLS-075")]
public sealed class DocumentInfoTests
{
    [TestMethod]
    public void Constructor_StoresEveryField()
    {
        var info = new DocumentInfo("Q3 review", "A. Author", "zh-Hant-TW", 12, structureTreeWanted: true);

        Assert.AreEqual("Q3 review", info.Title);
        Assert.AreEqual("A. Author", info.Author);
        Assert.AreEqual("zh-Hant-TW", info.Language);
        Assert.AreEqual(12, info.PageCountHint);
        Assert.IsTrue(info.StructureTreeWanted);
    }

    [TestMethod]
    public void Default_HasNoMetadataNoHintAndNoStructureTree()
    {
        DocumentInfo info = DocumentInfo.Default;

        Assert.IsNull(info.Title);
        Assert.IsNull(info.Author);
        Assert.IsNull(info.Language);
        Assert.IsNull(info.PageCountHint);
        Assert.IsFalse(info.StructureTreeWanted);
        Assert.AreEqual(new DocumentInfo(), info);
        Assert.AreEqual("DocumentInfo", info.ToString());
    }

    [TestMethod]
    public void Constructor_RejectsAnIllFormedLanguageAndANegativeHint()
    {
        ArgumentException language = Assert.ThrowsExactly<ArgumentException>(() => new DocumentInfo(language: "not a tag"));
        Assert.AreEqual("language", language.ParamName);

        ArgumentOutOfRangeException hint = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DocumentInfo(pageCountHint: -1));
        Assert.AreEqual("pageCountHint", hint.ParamName);

        Assert.AreEqual(0, new DocumentInfo(pageCountHint: 0).PageCountHint);
    }

    [TestMethod]
    public void Equality_ComparesEveryFieldAndStringsOrdinally()
    {
        var info = new DocumentInfo("T", "A", "en", 3, true);

        Assert.AreEqual(info, new DocumentInfo("T", "A", "en", 3, true));
        Assert.AreEqual(info.GetHashCode(), new DocumentInfo("T", "A", "en", 3, true).GetHashCode());
        Assert.AreNotEqual(info, new DocumentInfo("t", "A", "en", 3, true));
        Assert.AreNotEqual(info, new DocumentInfo("T", "B", "en", 3, true));
        Assert.AreNotEqual(info, new DocumentInfo("T", "A", "de", 3, true));
        Assert.AreNotEqual(info, new DocumentInfo("T", "A", "en", 4, true));
        Assert.AreNotEqual(info, new DocumentInfo("T", "A", "en", 3, false));
        Assert.AreNotEqual(info, new DocumentInfo("T", "A", "en", null, true));
    }

    [TestMethod]
    public void ToString_ListsThePresentFieldsWithTheInvariantCulture()
    {
        Assert.AreEqual("DocumentInfo \"Q3 review\" by \"A. Author\" lang=en-US pages=12 structure", new DocumentInfo("Q3 review", "A. Author", "en-US", 12, true).ToString());
        Assert.AreEqual("DocumentInfo lang=de", new DocumentInfo(language: "de").ToString());
    }
}
