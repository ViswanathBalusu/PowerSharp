// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;

namespace PowerSharp.Testing.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-012")]
public sealed class RequirementAttributeTests
{
    private static readonly string[] s_expectedIds = ["FR-TST-001", "FR-TST-003"];

    [TestMethod]
    [DataRow("FR-TST-012")]
    [DataRow("NFR-TST-001")]
    [DataRow("IR-PRIM-010")]
    [DataRow("SR-TST-002")]
    [DataRow("RR-TXT-100")]
    [DataRow("TR-TST-001")]
    public void IsValidId_WellFormed_IsTrue(string id)
    {
        Assert.IsTrue(RequirementAttribute.IsValidId(id));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("FR-TST-12")]
    [DataRow("FR-TST-0123")]
    [DataRow("XR-TST-012")]
    [DataRow("fr-tst-012")]
    [DataRow("FR-T-012")]
    [DataRow("FR-TST012")]
    [DataRow("FR-TST-012-1")]
    [DataRow("FR-TST-040..076")]
    [DataRow("FR-T5T-012")]
    public void IsValidId_Malformed_IsFalse(string? id)
    {
        Assert.IsFalse(RequirementAttribute.IsValidId(id));
    }

    [TestMethod]
    public void Constructor_Malformed_ThrowsWithTheOffendingText()
    {
        ArgumentException ex = Assert.Throws<ArgumentException>(() => new RequirementAttribute("FR-TST-6"));

        Assert.Contains("FR-TST-6", ex.Message);
    }

    [TestMethod]
    [Requirement("FR-TST-001")]
    [Requirement("FR-TST-003")]
    public void Attribute_Repeated_IsReadableAndExposedAsTestProperty()
    {
        MethodInfo method = typeof(RequirementAttributeTests).GetMethod(nameof(Attribute_Repeated_IsReadableAndExposedAsTestProperty))!;

        RequirementAttribute[] attributes = [.. method.GetCustomAttributes<RequirementAttribute>()];

        CollectionAssert.AreEquivalent(s_expectedIds, attributes.Select(static a => a.Id).ToArray());
        Assert.IsTrue(attributes.All(static a => a.Name == "Requirement"));
        Assert.AreEqual("FR-TST-001", attributes.First(static a => a.Id == "FR-TST-001").Value);
    }
}
