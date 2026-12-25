// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles.EmfPlus;

/// <summary>Image effects of EMF+ (T14.18.05): they are reported once and leave the drawing as it is.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-463")]
public sealed class EmfPlusEffectsTests
{
    // The blur effect of [MS-EMFPLUS] section 2.1.3.1, {633C80A4-1843-482B-9EF2-BE2834C5FDD4}.
    private static readonly byte[] s_blur = new Guid("633C80A4-1843-482B-9EF2-BE2834C5FDD4").ToByteArray();

    [TestMethod]
    public void ABlurEffect_IsReportedOnce_AndTheDrawingStays()
    {
        var builder = new EmfPlusTests.Builder();
        _ = builder.Start()
            .Record(0x4038, 0, s_blur, 8, 4f, 0)
            .Record(0x4038, 0, s_blur, 8, 4f, 0)
            .Fill(0xFF0000FF, 0, 0, 50, 50);
        using var image = new MetafileSampler(builder.ToArray());
        Assert.AreEqual("PS1409", string.Join(" ", image.Codes));
        Assert.AreEqual("0000FF", image.At(20, 20));
    }

    [TestMethod]
    public void ARecordThatIsTooShort_IsReportedAsDamaged()
    {
        var builder = new EmfPlusTests.Builder();
        _ = builder.Start().Record(0x4038, 0, s_blur, 1000);
        using var image = new MetafileSampler(builder.ToArray());
        CollectionAssert.Contains(image.Codes, "PS1408");
    }
}
