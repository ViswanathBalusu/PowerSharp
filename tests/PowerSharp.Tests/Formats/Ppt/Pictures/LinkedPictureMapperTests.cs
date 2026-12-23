// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>Linked pictures (T22.11.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LinkedPictureMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-179")]
    [DataRow(0x9, "C:\\pictures\\a.png", true)]
    [DataRow(0xA, "http://example.com/a.png", true)]
    [DataRow(0xE, "http://example.com/a.png", true)]
    [DataRow(0x8, "a.png", false)]
    [DataRow(0x1, "C:\\pictures\\a.png", false)]
    [DataRow(0x0, "a comment", false)]
    [DataRow(0x9, "", false)]
    public void Flags_TellALinkFromAName(int flags, string name, bool isLink)
    {
        Uri? target = LinkedPictureMapper.GetTarget(name, (uint)flags);

        Assert.AreEqual(isLink ? name : null, target?.OriginalString);
    }

    [TestMethod]
    [Requirement("FR-PPT-179")]
    public void LinkedPicture_StoresItsTarget_AndOpensNothing()
    {
        // The readers have no way to a resolver: nothing that the fixture passes them can open the target, which does not exist.
        var fixture = F.Load(F.Shape(75, (0x0105, F.Text("http://example.invalid/a.png")), (0x0106, 0xE), (0x0104, 0)));

        var frame = (PictureFrame)fixture.Shapes[0];
        Blip blip = frame.Fill.Blip;
        Assert.AreEqual("http://example.invalid/a.png", blip.Link!.OriginalString);
        Assert.IsNull(blip.Image);
        Assert.IsEmpty(fixture.Presentation.Images);
        Assert.IsEmpty(fixture.Codes);
    }
}
