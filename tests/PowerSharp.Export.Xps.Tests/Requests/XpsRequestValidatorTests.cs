// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Xps.Requests;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Requests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-XPS-111")]
public sealed class XpsRequestValidatorTests
{
    [TestMethod]
    [DataRow("{}", "a.xps", XpsVariant.MsXps)]
    [DataRow("{}", "folder/A.OXPS", XpsVariant.OpenXps)]
    [DataRow("{}", "a.zip", XpsVariant.MsXps)]
    [DataRow("{}", null, XpsVariant.MsXps)]
    [DataRow("""{"variant":"oxps"}""", "a.oxps", XpsVariant.OpenXps)]
    [DataRow("""{"variant":"oxps"}""", "a.zip", XpsVariant.OpenXps)]
    [DataRow("""{"variant":"xps"}""", "a", XpsVariant.MsXps)]
    public void Variant_IsTheOneOfTheRequest_OrOfTheExtension(string json, string? target, XpsVariant expected)
    {
        Assert.AreEqual(expected, Resolve(json, target, out List<OpError> errors).Variant);
        Assert.IsEmpty(errors);
    }

    [TestMethod]
    [DataRow("oxps", "a.xps", "xps")]
    [DataRow("xps", "a.oxps", "oxps")]
    public void Variant_ThatTheExtensionContradicts_IsRefused(string variant, string target, string allowed)
    {
        _ = Resolve("{\"variant\":\"" + variant + "\"}", target, out List<OpError> errors);
        OpError error = errors.Single();
        Assert.AreEqual("PSA2801", error.Code);
        Assert.AreEqual("/xps/variant", error.JsonPointer);
        CollectionAssert.AreEqual(new[] { allowed }, error.Expected.ToArray());
        StringAssert.Contains(error.Hint, "." + variant + ".");
    }

    [TestMethod]
    public void EachVariant_HasItsMediaTypeAndExtension()
    {
        Assert.AreEqual(("application/vnd.ms-xpsdocument", ".xps"), XpsRequestValidator.FileOf(XpsVariant.MsXps));
        Assert.AreEqual(("application/oxps", ".oxps"), XpsRequestValidator.FileOf(XpsVariant.OpenXps));
    }

    private static XpsExportOptions Resolve(string json, string? target, out List<OpError> errors)
    {
        errors = [];
        XpsExportOptions options = XpsRequestMapper.Map(JsonElement.Parse(json), errors);
        return XpsRequestValidator.ResolveVariant(options, target, errors);
    }
}
