// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Options;

/// <summary>
/// Tests that <see cref="LoadOptions"/> composes <see cref="BlobStoreOptions"/> as <c>Blobs</c> (T01.07.02, FR-ARC-041, spec 07 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlobsCompositionTests
{
    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Blobs_Default_IsBlobStoreOptionsDefault()
    {
        Assert.AreSame(BlobStoreOptions.Default, new LoadOptions().Blobs);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void With_Blobs_CopiesAndLeavesTheOriginalUnchanged()
    {
        BlobStoreOptions blobs = new() { MaxInMemoryBytes = 1024, AllowTemporaryFiles = false, TemporaryDirectory = "spill" };
        LoadOptions original = new();

        LoadOptions changed = original with { Blobs = blobs };
        LoadOptions nested = changed with { Blobs = changed.Blobs with { MaxInMemoryBytes = 2048 } };

        Assert.AreSame(blobs, changed.Blobs);
        Assert.AreSame(BlobStoreOptions.Default, original.Blobs);
        Assert.AreEqual(1024, changed.Blobs.MaxInMemoryBytes);
        Assert.AreEqual(2048, nested.Blobs.MaxInMemoryBytes);
        Assert.AreNotEqual(original, changed);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Validate_ValidBlobs_DoesNotThrow()
    {
        new LoadOptions { Blobs = new BlobStoreOptions { MaxInMemoryBytes = 0, AllowTemporaryFiles = false } }.Validate();
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Validate_NullBlobs_ThrowsNamingTheProperty()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { Blobs = null! }.Validate);

        Assert.AreEqual("Blobs", thrown.ParamName);
    }

    [TestMethod]
    [Requirement("FR-ARC-041")]
    public void Validate_InvalidBlobs_ThrowsNamingBlobsAndTheInnerMember()
    {
        ArgumentException negative = Assert.Throws<ArgumentException>(new LoadOptions { Blobs = new BlobStoreOptions { MaxInMemoryBytes = -1 } }.Validate);
        ArgumentException blank = Assert.Throws<ArgumentException>(new LoadOptions { Blobs = new BlobStoreOptions { TemporaryDirectory = "" } }.Validate);

        Assert.AreEqual("Blobs", negative.ParamName);
        StringAssert.Contains(negative.Message, "MaxInMemoryBytes", StringComparison.Ordinal);
        Assert.AreEqual("Blobs", blank.ParamName);
        StringAssert.Contains(blank.Message, "TemporaryDirectory", StringComparison.Ordinal);
    }
}
