// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Import.ImportDecks;

namespace PowerSharp.Tests.Import;

/// <summary>Tests of the hash that finds equal masters and layouts (T07.14.02, FR-DOM-282).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-282")]
public sealed class ContentHasherTests
{
    [TestMethod]
    public void TheSameMaster_InTwoDecks_HasOneHash()
    {
        using Presentation first = Create();
        using Presentation second = Create();
        using Presentation loaded = Reload(first);
        using Presentation twice = Reload(loaded);

        string expected = Master(first);

        Assert.AreEqual(expected, Master(second));
        Assert.AreEqual(Master(loaded), Master(twice));
        CollectionAssert.AreEqual(Layouts(first), Layouts(second));
        CollectionAssert.AreEqual(Layouts(loaded), Layouts(twice));
        Assert.HasCount(first.Layouts.Count, Layouts(first).Distinct());
    }

    [TestMethod]
    public void PartNamesAndRelationshipIds_DoNotCount()
    {
        using Presentation first = PageRoundTrip.Load(PictureMaster("/ppt/media/image1.png", "rId70", 1));
        using Presentation second = PageRoundTrip.Load(PictureMaster("/ppt/media/other9.png", "rId5", 1));
        using Presentation third = PageRoundTrip.Load(PictureMaster("/ppt/media/image1.png", "rId70", 2));

        Assert.AreEqual(Master(first), Master(second));
        Assert.AreNotEqual(Master(first), Master(third));
    }

    [TestMethod]
    public void AnImportedMaster_HasTheHashOfItsOriginal()
    {
        using Presentation built = Create();
        SlideMaster source = built.Masters[0];
        source.Background.Properties = new BackgroundProperties(new PictureFill(new Blip(built.Images.Add(new MemoryStream(Png)).Reference)));
        using Presentation loaded = Reload(built);
        using var target = Presentation.Create();

        SlideMaster copy = target.Masters.AddClone(loaded.Masters[0]);

        var hasher = new ContentHasher(target);
        Assert.AreEqual(Master(loaded), hasher.Hash(copy));
        CollectionAssert.AreEqual(Layouts(loaded), copy.Layouts.Select(hasher.Hash).ToArray());
        using Presentation again = Reload(target);
        Assert.AreEqual(Master(loaded), new ContentHasher(again).Hash(again.Masters[1]));
    }

    [TestMethod]
    public void AnyEdit_ChangesTheHash()
    {
        using Presentation deck = Create();
        SlideMaster master = deck.Masters[0];
        SlideLayout layout = deck.Layouts[1];
        string before = Master(deck);
        string layoutBefore = Layouts(deck)[1];

        master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(new Rgb24(1, 2, 3));
        string recolored = Master(deck);
        master.Shapes.Shapes[0].Name = "Other";
        string renamed = Master(deck);
        layout.Shapes.Shapes[0].Name = "Other";

        Assert.HasCount(3, new[] { before, recolored, renamed }.Distinct());
        Assert.AreNotEqual(layoutBefore, Layouts(deck)[1]);
        Assert.AreEqual(renamed, Master(deck), "The layouts have hashes of their own.");
    }

    [TestMethod]
    public void OtherPages_AreRefused()
    {
        using Presentation deck = Create();

        Assert.ThrowsExactly<ArgumentException>(() => new ContentHasher(deck).Hash(deck.Slides[0]));
    }

    private static string Master(Presentation deck)
    {
        return new ContentHasher(deck).Hash(deck.Masters[0]);
    }

    private static string[] Layouts(Presentation deck)
    {
        var hasher = new ContentHasher(deck);
        return [.. deck.Masters[0].Layouts.Select(hasher.Hash)];
    }

    private static byte[] PictureMaster(string part, string id, byte seed)
    {
        OpcBuilder builder = new RepairDeck().Build();
        _ = builder.AddPart(part, "image/png", [.. Png, seed]);
        OpcPart old = builder.Parts.Single(static candidate => candidate.PartName == RepairDeck.Master1);
        string picture = "<p:pic><p:nvPicPr><p:cNvPr id=\"90\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"" + id + "\"/><a:stretch/></p:blipFill><p:spPr/></p:pic></p:spTree>";
        var master = new OpcPart(old.PartName, old.ContentType, old.Xml!.Replace("</p:spTree>", picture, StringComparison.Ordinal));
        foreach (OpcRelationship relationship in old.Relationships)
        {
            master.Relationships.Add(relationship);
        }

        _ = master.AddRelationship(RepairDeck.R + "/image", part, id: id);
        builder.Parts[builder.Parts.IndexOf(old)] = master;
        return builder.Build();
    }
}
