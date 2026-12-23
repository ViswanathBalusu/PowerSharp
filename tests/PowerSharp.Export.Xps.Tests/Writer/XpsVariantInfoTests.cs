// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>T28.10.01: the two tables of spec 28 section 6.1.</summary>
[TestClass]
public sealed class XpsVariantInfoTests
{
    [TestMethod]
    [Requirement("FR-XPS-012")]
    [DataRow(XpsVariant.MsXps, "http://schemas.microsoft.com/xps/2005/06", "http://schemas.microsoft.com/xps/2005/06/documentstructure", "application/vnd.ms-xpsdocument", ".xps")]
    [DataRow(XpsVariant.OpenXps, "http://schemas.openxps.org/oxps/v1.0", "http://schemas.openxps.org/oxps/v1.0/documentstructure", "application/oxps", ".oxps")]
    public void Get_HasTheValuesOfTheTable(XpsVariant variant, string ns, string structure, string mediaType, string extension)
    {
        var expected = new XpsVariantInfo(ns, ns, structure, mediaType, extension);

        Assert.AreEqual(expected, XpsVariantInfo.Get(variant));
        Assert.AreEqual(ns, XpsRelationships.TypeBase(variant));
    }
}
