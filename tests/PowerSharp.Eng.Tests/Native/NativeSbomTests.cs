// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Eng.Sbom;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>
/// T26.16.02 (FR-NAT-214, FR-PLT-037): the SBOM of the native libraries satisfies the published schema of SPDX 2.2. The document is the one of the
/// fixture graph in <c>native/xtask/src/sbom.rs</c>, whose unit test compares the output of <c>cargo xtask pack</c> with it.
/// </summary>
[TestClass]
public sealed class NativeSbomTests
{
    private static JsonDocument Fixture()
    {
        return JsonDocument.Parse(NativeFiles.Read("xtask", "tests", "fixtures", "sbom.spdx.json"));
    }

    [TestMethod]
    public void TheSbomOfAFixtureGraph_SatisfiesTheSchemaOfSpdx22()
    {
        using JsonDocument document = Fixture();

        CollectionAssert.AreEqual(Array.Empty<string>(), SbomSchemas.Validate(SbomSchemas.Spdx22, document.RootElement).ToArray());
    }

    [TestMethod]
    public void EveryCrateOfOthers_HasItsVersionLicenseChecksumAndPlace()
    {
        using JsonDocument document = Fixture();
        JsonElement[] packages = [.. document.RootElement.GetProperty("packages").EnumerateArray().Where(static package => package.GetProperty("name").GetString() is "some_crate" or "a-builder")];

        Assert.HasCount(2, packages);
        foreach (JsonElement package in packages)
        {
            Assert.AreEqual("1.2.3", package.GetProperty("versionInfo").GetString());
            Assert.AreEqual("MIT OR Apache-2.0", package.GetProperty("licenseDeclared").GetString());
            Assert.AreEqual($"https://crates.io/api/v1/crates/{package.GetProperty("name").GetString()}/1.2.3/download", package.GetProperty("downloadLocation").GetString());
            JsonElement checksum = Assert.ContainsSingle(package.GetProperty("checksums").EnumerateArray());
            Assert.AreEqual("SHA256", checksum.GetProperty("algorithm").GetString());
            Assert.AreEqual(64, checksum.GetProperty("checksumValue").GetString()!.Length);
        }
    }

    [TestMethod]
    public void EveryRelationship_IsBetweenPackagesOfTheDocument()
    {
        using JsonDocument document = Fixture();
        JsonElement root = document.RootElement;
        HashSet<string> known = [.. root.GetProperty("packages").EnumerateArray().Select(static package => package.GetProperty("SPDXID").GetString()!), "SPDXRef-DOCUMENT"];

        foreach (JsonElement relationship in root.GetProperty("relationships").EnumerateArray())
        {
            Assert.Contains(relationship.GetProperty("spdxElementId").GetString()!, known);
            Assert.Contains(relationship.GetProperty("relatedSpdxElement").GetString()!, known);
        }
    }
}
