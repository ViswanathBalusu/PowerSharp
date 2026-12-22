// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the load of the properties alone (T21.12.03, FR-PPTX-263). The slide, layout and master parts of the decks are not well-formed, so a load that read one of them
/// would report a repair or drop the page; the expected values are the ones written into the parts.
/// </summary>
[TestClass]
[Requirement("FR-PPTX-263")]
public sealed class PropertiesOnlyLoadTests
{
    private const string Odr = RepairDeck.R + "/";

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_PropertiesOnly_ReadsPropertiesCustomXmlAndTheSlideList()
    {
        using Presentation presentation = Load(Deck(), LoadScope.PropertiesOnly);

        Assert.AreEqual(0, presentation.LoadReport.Repairs.Count);
        Assert.AreEqual("Quarterly", presentation.Properties.Core.Title);
        Assert.AreEqual("Contoso", presentation.Properties.Extended.Company);
        Assert.HasCount(1, presentation.CustomXmlParts);
        Assert.AreEqual("256 257", string.Join(' ', presentation.Slides.Select(static slide => slide.Id)));
        foreach (Slide slide in presentation.Slides)
        {
            Assert.AreEqual(0, slide.Shapes.Shapes.Count);
            Assert.IsNull(slide.Layout);
            Assert.IsNull(slide.Notes);
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Load_Full_ReadsThePagePartsThatThePropertiesLoadLeaves()
    {
        // The control: the same damaged pages are noticed by a full load.
        byte[] package = Deck(damageMasters: false);
        using Presentation full = Load(package, LoadScope.Full);
        using Presentation part = Load(package, LoadScope.PropertiesOnly);

        Assert.AreNotEqual(0, full.LoadReport.Repairs.Count);
        Assert.AreEqual(0, part.LoadReport.Repairs.Count);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Save_PropertiesOnly_IsRefused()
    {
        using Presentation presentation = Load(Deck(), LoadScope.PropertiesOnly);
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Save(output, DocumentFormat.Pptx));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.SaveAsync(output, DocumentFormat.Pptx).AsTask().GetAwaiter().GetResult());
        Assert.AreEqual(0, output.Length);
    }

    private static Presentation Load(byte[] package, LoadScope scope)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Scope = scope });
    }

    private static byte[] Deck(bool damageMasters = true)
    {
        RepairDeck deck = new RepairDeck()
            .With(RepairDeck.Slide1, RepairDeck.Broken("sld"))
            .With(RepairDeck.Slide2, RepairDeck.Broken("sld"));
        if (damageMasters)
        {
            _ = deck.With(RepairDeck.Master1, RepairDeck.Broken("sldMaster")).With(RepairDeck.Layout1, RepairDeck.Broken("sldLayout"));
        }

        OpcBuilder builder = deck.Build();
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Main).AddRelationship(Odr + "customXml", "../customXml/item1.xml", id: "rId73");
        return builder
            .AddPart("/customXml/item1.xml", "application/xml", Encoding.UTF8.GetBytes("<data xmlns=\"http://example.com/data\"/>"))
            .AddPart(
                "/docProps/core.xml",
                "application/vnd.openxmlformats-package.core-properties+xml",
                "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>Quarterly</dc:title></cp:coreProperties>")
            .AddPart(
                "/docProps/app.xml",
                "application/vnd.openxmlformats-officedocument.extended-properties+xml",
                "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Company>Contoso</Company></Properties>")
            .AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties", "docProps/core.xml")
            .AddPackageRelationship(Odr + "extended-properties", "docProps/app.xml")
            .Build();
    }
}
