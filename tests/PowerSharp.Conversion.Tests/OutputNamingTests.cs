// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Queries;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OutputNamingTests
{
    [TestMethod]
    [Requirement("FR-LOW-024")]
    [DataRow("{name}_{number:000}.{ext}", "deck_007.png")]
    [DataRow("{index}-{id}.{ext}", "6-ID.png")]
    [DataRow("{number:D2}{number}", "077")]
    [DataRow("slide.png", "slide.png")]
    public void EveryToken_IsReplaced(string pattern, string expected)
    {
        SlideOutputContext context = Context("deck");
        Assert.AreEqual(expected.Replace("ID", context.Slide.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal), OutputNaming.NameOf(context, pattern, null));
    }

    [TestMethod]
    [Requirement("FR-LOW-024")]
    [DataRow("")]
    [DataRow("{")]
    [DataRow("a}")]
    [DataRow("{Name}")]
    [DataRow("{name:x}")]
    [DataRow("{ext:x}")]
    [DataRow("{number:Q}")]
    [DataRow("{number:D999999}")]
    public void APatternThatIsNotOne_IsRefused(string pattern)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => OutputNaming.Validate(pattern));
    }

    [TestMethod]
    [Requirement("FR-LOW-024")]
    [DataRow("../{name}.png")]
    [DataRow("a/{name}.png")]
    [DataRow("a\\{name}.png")]
    [DataRow("/{name}.png")]
    [DataRow("C:{name}.png")]
    [DataRow("..")]
    [DataRow("NUL.png")]
    [DataRow("a?.png")]
    [DataRow("a.")]
    public void ANameThatIsMoreThanAFile_IsRefused(string pattern)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => OutputNaming.NameOf(Context("deck"), pattern, null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OutputNaming.NameOf(Context("deck"), "x", _ => pattern));
    }

    [TestMethod]
    [Requirement("FR-LOW-024")]
    public void TheNameOfTheInput_CannotLeadOut_AndANamerSeesTheSlide()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => OutputNaming.NameOf(Context("../deck"), "{name}.{ext}", null));
        Assert.AreEqual("deck-6-7-Png.png", OutputNaming.NameOf(Context("deck"), "x", static c => $"{c.BaseName}-{c.Index}-{c.Number}-{c.Format}.{c.Extension}"));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => OutputNaming.NameOf(Context("deck"), "x", static _ => null!));
    }

    private static SlideOutputContext Context(string name)
    {
        return new SlideOutputContext(QueryDeck.Blank().Slide, 6, 7, ExportFormat.Png, name, "png");
    }
}
