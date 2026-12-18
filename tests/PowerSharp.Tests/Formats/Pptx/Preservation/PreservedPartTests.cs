// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of the preserved parts and the reference remapping of spec 21 sections 4.2, 6.5 and 6.6 (<see cref="PreservedPartCopier"/>, T21.03.05; FR-PPTX-032,
/// FR-PPTX-108): unknown parts and their closure, the links of parts that the model owns, relinking after a rename, the verbatim copy of the planner, and
/// the rewrite of recorded references inside preserved payloads. Packages are built with the independent <see cref="OpcBuilder"/> and read through the part
/// graph; every expected name, order and identifier is worked out by hand from the relationships written in <see cref="Deck"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-032")]
[Requirement("FR-PPTX-108")]
public sealed class PreservedPartTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string RNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Vendor = "http://example.com/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string VendorType = "application/vnd.example.vendor+xml";
    private const string BlobType = "application/vnd.example.blob";

    private const string Main = "/ppt/presentation.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Image1 = "/ppt/media/image1.png";
    private const string Image9 = "/ppt/media/image9.png";
    private const string Data1 = "/ppt/vendor/data1.xml";
    private const string Data5 = "/ppt/vendor/data5.xml";
    private const string Sub = "/ppt/vendor/extra/sub.bin";
    private const string Private = "/ppt/media/private.png";
    private const string Data2 = "/ppt/vendor/data2.xml";

    // ---- what is preserved -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Collect_UnknownRelationshipTypes_PreserveTheirPartsAndTheirClosure()
    {
        // Graph order: presentation, slide1, data1 (found through the unknown relationship of the presentation), image1, sub.bin, private.png, data2.
        // The model owns presentation, slide1 and image1 (their relationships have known types). data1 is reached only through the unknown "vendor"
        // type; sub.bin, private.png and data2 are reached only through data1 and sub.bin, whatever their types.
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect();

        AssertSequence([Data1, Sub, Private, Data2], copier.Parts.Select(static p => p.Name.Value));
        AssertSequence([PartKind.Unknown, PartKind.Unknown, PartKind.Image, PartKind.Unknown], copier.Parts.Select(static p => p.Kind));
        AssertSequence([VendorType, BlobType, "image/png", VendorType], copier.Parts.Select(static p => p.ContentType));
        Assert.IsFalse(copier.TryGetPart(PartName.Parse(Image1), out _), "image1 is owned by the slide, which reads its image relationship");
        Assert.IsFalse(copier.TryGetPart(PartName.Parse(Slide1), out _));
        Assert.IsFalse(copier.TryGetPart(PartName.Parse(Main), out _));
        Assert.IsFalse(copier.IsEmpty);

        // The two unknown relationships of owned parts, in graph order; the external one has a known external treatment and is not a link by default.
        AssertSequence(
            [Main + "|rId2|" + Data1, Slide1 + "|rId2|" + Data1],
            copier.Links.Select(static l => l.Owner!.Value.Value + "|" + l.Relationship.Id + "|" + l.Relationship.ResolvedTarget!.Value.Value));
        Assert.AreEqual(0, copier.GetLinks(null).Length);
        Assert.AreEqual(1, copier.GetLinks(PartName.Parse(Main)).Length);
        Assert.AreEqual(0, copier.GetLinks(PartName.Parse(Image1)).Length);

        // data1's own relationships: the dangling rId5 is gone, the self reference and the owned target stay, every target is resolved.
        PreservedPart data1 = Get(copier, Data1);
        AssertSequence(
            ["rId1>" + Sub, "rId2>" + Image1, "rId3>" + Private, "rId4>" + Data1],
            data1.Relationships.Select(static r => r.Id + ">" + r.ResolvedTarget!.Value.Value));

        // Why each part is preserved: the first relationship that led to it.
        AssertVia(data1, Main, "rId2");
        AssertVia(Get(copier, Sub), Data1, "rId1");
        AssertVia(Get(copier, Private), Data1, "rId3");
        AssertVia(Get(copier, Data2), Sub, "rId1");
    }

    [TestMethod]
    public void Collect_Content_IsTheBytesOfTheSourceAndTheSizeItDeclares()
    {
        OpcBuilder builder = Deck();
        using Run run = new(builder);
        PreservedPartCopier copier = run.Collect();

        foreach (PreservedPart part in copier.Parts)
        {
            byte[] expected = builder.Parts.Single(p => p.PartName == part.Name.Value).Data;
            using Stream read = part.OpenRead();
            using var copy = new MemoryStream();
            read.CopyTo(copy);
            CollectionAssert.AreEqual(expected, copy.ToArray(), part.Name.Value);
            Assert.AreEqual((long?)expected.LongLength, part.Length, part.Name.Value);
        }

        Assert.IsFalse(Get(copier, Data1).IsBlob, "an unknown part is written by the writer's XML path, as read");
        Assert.IsTrue(Get(copier, Private).IsBlob, "a part of a binary kind is served from the blob store");
    }

    [TestMethod]
    public void Collect_ModelledRelationshipsAndTargetsOwnedByTheModel_StayTheModels()
    {
        // The reader of the model claims every relationship: nothing is preserved, whatever the types are.
        using Run run = new(Deck());
        PreservedPartCopier everything = run.Collect(static (_, _) => true);
        Assert.IsTrue(everything.IsEmpty);
        Assert.AreEqual(0, everything.Parts.Length);
        Assert.AreEqual(0, everything.Links.Length);

        // Only the image relationships of slide1 and data1 are unclaimed. data1 and the parts below it are owned (the vendor type is claimed), so the
        // image parts are preserved through the links of their two owners, and private.png only through data1.
        using Run second = new(Deck());
        PreservedPartCopier images = second.Collect(static (owner, r) => !(r.Type == Odr + "image" && owner is { } name && name.Value is Slide1 or Data1));
        AssertSequence([Image1, Private], images.Parts.Select(static p => p.Name.Value));
        AssertSequence([PartKind.Image, PartKind.Image], images.Parts.Select(static p => p.Kind));
        AssertSequence(
            [Slide1 + "|rId1|" + Image1, Data1 + "|rId2|" + Image1, Data1 + "|rId3|" + Private],
            images.Links.Select(static l => l.Owner!.Value.Value + "|" + l.Relationship.Id + "|" + l.Relationship.ResolvedTarget!.Value.Value));
        AssertVia(Get(images, Image1), Slide1, "rId1");
        AssertVia(Get(images, Private), Data1, "rId3");
    }

    [TestMethod]
    public void Collect_ExternalRelationshipThatNoReaderClaims_IsKeptAsALinkWithoutAPart()
    {
        // By default the readers of the owner keep external targets; a predicate that leaves the "note" type unclaimed keeps it as written.
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect(static (_, r) => r.Type != Vendor + "note");

        Assert.AreEqual(0, copier.Parts.Length, "the vendor relationships are claimed here, so data1 is owned");
        PreservedLink link = copier.Links.Single();
        Assert.AreEqual(Main, link.Owner!.Value.Value);
        Assert.AreEqual("rId3", link.Relationship.Id);
        Assert.AreEqual(TargetMode.External, link.Relationship.TargetMode);
        Assert.AreEqual("https://example.com/n", link.Relationship.Target);
        Assert.IsNull(link.Relationship.ResolvedTarget);
    }

    [TestMethod]
    public void Collect_LongChainWithACycle_VisitsEachPartOnceWithoutRecursion()
    {
        const int Count = 2000;
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", "<p/>").AddRelationship(Vendor + "chain", "chain/c0.xml", OpcTargetMode.Internal, "rId1"));
        for (int i = 0; i < Count; i++)
        {
            // Each part points to the next one; the last one points back to the first, which closes the cycle.
            int next = (i + 1) % Count;
            builder.AddPart(new BuilderPart("/ppt/chain/c" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml", VendorType, "<c/>")
                .AddRelationship(Vendor + "chain", "c" + next.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml", OpcTargetMode.Internal, "rId1"));
        }

        using Run run = new(builder);
        PreservedPartCopier copier = run.Collect();

        Assert.AreEqual(Count, copier.Parts.Length);
        for (int i = 0; i < Count; i++)
        {
            Assert.AreEqual("/ppt/chain/c" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml", copier.Parts[i].Name.Value);
        }

        // Each part was found through its predecessor, the first through the presentation; the closing relationship found nothing new.
        Assert.AreEqual(Main, copier.Parts[0].Via.Owner!.Value.Value);
        Assert.AreEqual("/ppt/chain/c1499.xml", copier.Parts[1500].Via.Owner!.Value.Value);
        Assert.AreEqual(1, copier.Links.Length);
    }

    [TestMethod]
    public void Collect_DispatchWithoutAPartOfTheGraph_IsRejected()
    {
        using Run run = new(Deck());

        var incomplete = run.Dispatched.Where(static d => d.Node.Name.Value != Data1).ToList();
        Assert.ThrowsExactly<ArgumentException>(() => PreservedPartCopier.Collect(run.Graph, incomplete, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PreservedPartCopier.Collect(null!, run.Dispatched, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PreservedPartCopier.Collect(run.Graph, null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => PreservedPartCopier.Collect(run.Graph, run.Dispatched, null!));
    }

    // ---- relinking ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Relink_NoRenames_KeepsEveryNameAndRelationship()
    {
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect();

        PreservedPartPlan plan = copier.Relink();

        AssertSequence([Data1, Sub, Private, Data2], plan.Entries.Select(static e => e.Name.Value));
        AssertSequence([PartKind.Unknown, PartKind.Unknown, PartKind.Image, PartKind.Unknown], plan.Entries.Select(static e => e.Kind));
        Assert.IsTrue(plan.Entries.All(static e => e.ElementRef is null));
        Assert.IsTrue(plan.Entries.All(e => e.Part.Source == e.Name), "each entry names its source part, so that an unchanged part is copied verbatim");
        AssertSequence(
            ["rId1>" + Sub, "rId2>" + Image1, "rId3>" + Private, "rId4>" + Data1],
            plan.Entries[0].Part.Relationships.Select(static r => r.Id + ">" + r.ResolvedTarget!.Value.Value));
        Assert.AreEqual(1, plan.GetLinks(PartName.Parse(Slide1)).Length);
        Assert.AreEqual(0, plan.GetLinks(null).Length);
        Assert.IsTrue(plan.TryGetPart(PartName.Parse(Data1), out _));
        Assert.IsFalse(plan.TryGetPart(PartName.Parse(Main), out _));
    }

    [TestMethod]
    public void Relink_RenamedTargets_AreRelinkedInPreservedPartsAndLinks()
    {
        // The save renames the model's image to image9, and the preserved part data1 to data5 (as a save that normalizes names might).
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect();
        var renames = new Dictionary<PartName, PartName>
        {
            [PartName.Parse(Image1)] = PartName.Parse(Image9),
            [PartName.Parse(Data1)] = PartName.Parse(Data5),
        };

        PreservedPartPlan plan = copier.Relink(renames);

        // data1 is data5 in the saved package and still comes from data1; its relationships follow both renames, identifiers and order unchanged.
        PartPlanEntry data = plan.Entries[0];
        Assert.AreEqual(Data5, data.Name.Value);
        Assert.AreEqual(Data1, data.Part.Source!.Value.Value);
        AssertSequence(
            ["rId1>" + Sub, "rId2>" + Image9, "rId3>" + Private, "rId4>" + Data5],
            data.Part.Relationships.Select(static r => r.Id + ">" + r.ResolvedTarget!.Value.Value));
        Assert.AreEqual(VendorType, data.Part.ContentType);

        // The links of the owners lead to data5; the owner is still asked for by its name in the source.
        Relationship fromMain = plan.GetLinks(PartName.Parse(Main)).Single();
        Assert.AreEqual("rId2", fromMain.Id);
        Assert.AreEqual(Data5, fromMain.ResolvedTarget!.Value.Value);
        Assert.AreEqual(Data5, plan.GetLinks(PartName.Parse(Slide1)).Single().ResolvedTarget!.Value.Value);

        // The preserved part is found by its saved name only.
        Assert.IsTrue(plan.TryGetPart(PartName.Parse(Data5), out PreservedPart? found));
        Assert.AreEqual(Data1, found!.Name.Value);
        Assert.IsFalse(plan.TryGetPart(PartName.Parse(Data1), out _));

        // The copier itself is unchanged: relinking is a view for one save.
        Assert.AreEqual(Data1, copier.Links[0].Relationship.ResolvedTarget!.Value.Value);
        Assert.AreEqual(Image1, copier.Parts[0].Relationships[1].ResolvedTarget!.Value.Value);
    }

    [TestMethod]
    public void Relink_TwoPartsRenamedToOneName_IsRejected()
    {
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect();
        var renames = new Dictionary<PartName, PartName> { [PartName.Parse(Data2)] = PartName.Parse(Data1) };

        Assert.ThrowsExactly<ArgumentException>(() => copier.Relink(renames));
    }

    [TestMethod]
    public void ReserveNames_TakesTheNamesOfThePreservedParts()
    {
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect();
        var allocator = new PartNameAllocator();

        copier.ReserveNames(allocator);

        foreach (string name in new[] { Data1, Sub, Private, Data2 })
        {
            Assert.IsTrue(allocator.Contains(PartName.Parse(name)), name);
        }

        Assert.IsFalse(allocator.Contains(PartName.Parse(Image1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => copier.ReserveNames(null!));
    }

    // ---- the save planner --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Plan_UnchangedDeck_CopiesPreservedPartsAndTheirRelationshipsVerbatim()
    {
        using Run run = new(Deck(dangling: false));
        PreservedPartCopier copier = run.Collect();
        PreservedPartPlan relinked = copier.Relink();

        DirtyPartPlan plan = run.Plan(copier, relinked, null);

        foreach (PartPlanEntry entry in relinked.Entries)
        {
            Assert.IsTrue(Decision(plan, entry.Name).Content.IsVerbatim, entry.Name.Value);
            Assert.AreEqual(entry.Name.Value[1..], Decision(plan, entry.Name).Content.SourceItemName, entry.Name.Value);
        }

        Assert.AreEqual(EntryDecision.Verbatim("ppt/vendor/_rels/data1.xml.rels"), Decision(plan, PartName.Parse(Data1)).Relationships);
        Assert.AreEqual(EntryDecision.Verbatim("ppt/vendor/extra/_rels/sub.bin.rels"), Decision(plan, PartName.Parse(Sub)).Relationships);
        Assert.IsNull(Decision(plan, PartName.Parse(Private)).Relationships);
        Assert.IsTrue(Decision(plan, PartName.Parse(Main)).Content.IsVerbatim, "the owner, which holds the preserved link, is unchanged too");
        Assert.AreEqual(EntryDecision.Verbatim("ppt/_rels/presentation.xml.rels"), Decision(plan, PartName.Parse(Main)).Relationships);
        Assert.IsTrue(plan.ContentTypes.IsVerbatim);
    }

    [TestMethod]
    public void Plan_RenamedTarget_RewritesOnlyThePartsThatLeadToIt_AndWriteGivesTheOriginalBytes()
    {
        OpcBuilder builder = Deck(dangling: false);
        using Run run = new(builder);
        PreservedPartCopier copier = run.Collect();
        var renames = new Dictionary<PartName, PartName> { [PartName.Parse(Image1)] = PartName.Parse(Image9) };
        PreservedPartPlan relinked = copier.Relink(renames);

        DirtyPartPlan plan = run.Plan(copier, relinked, renames);

        // data1 relates to the renamed image, so it and its relationships part are written from the plan; the other preserved parts are copied.
        PartDecision data1 = Decision(plan, PartName.Parse(Data1));
        Assert.AreEqual(RewriteReason.RelationshipTargetRenamed, data1.Content.Reason);
        Assert.AreEqual(RewriteReason.PartRewritten, data1.Relationships!.Value.Reason);
        Assert.IsTrue(Decision(plan, PartName.Parse(Sub)).Content.IsVerbatim);
        Assert.IsTrue(Decision(plan, PartName.Parse(Sub)).Relationships!.Value.IsVerbatim);
        Assert.IsTrue(Decision(plan, PartName.Parse(Private)).Content.IsVerbatim);
        Assert.IsTrue(Decision(plan, PartName.Parse(Data2)).Content.IsVerbatim);
        Assert.IsTrue(Decision(plan, PartName.Parse(Main)).Content.IsVerbatim, "the presentation does not lead to the image");
        Assert.AreEqual(RewriteReason.DependsOnRenamedPart, plan.ContentTypes.Reason);

        // The writer asks the plan for the content of a part that the planner writes; it is the bytes of the source, whatever the relationships are.
        PartPlanEntry entry = relinked.Entries[0];
        using var output = new MemoryStream();
        Assert.IsTrue(relinked.Write(entry, output));
        CollectionAssert.AreEqual(builder.Parts.Single(static p => p.PartName == Data1).Data, output.ToArray());

        // A relationships part that is written names the new target, relative to the preserved part.
        using var rels = new MemoryStream();
        _ = RelationshipPartWriter.Write(entry.Part.Relationships, entry.Name, rels);
        string xml = System.Text.Encoding.UTF8.GetString(rels.ToArray());
        StringAssert.Contains(xml, "Id=\"rId2\"");
        StringAssert.Contains(xml, "Target=\"../media/image9.png\"");
        Assert.IsFalse(xml.Contains("image1.png", StringComparison.Ordinal), "the old name is gone");
    }

    [TestMethod]
    public void Write_AnEntryThatIsNotAPreservedPart_WritesNothing()
    {
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect();
        PreservedPartPlan relinked = copier.Relink();
        var other = new PartPlanEntry(new PlannedPart(PartName.Parse(Slide1), Pml + "slide+xml", []), PartKind.Slide);
        using var output = new MemoryStream();

        Assert.IsFalse(relinked.Write(other, output));
        Assert.AreEqual(0, output.Length);
        Assert.ThrowsExactly<ArgumentNullException>(() => relinked.Write(null!, output));
        Assert.ThrowsExactly<ArgumentNullException>(() => relinked.Write(other, null!));
    }

    // ---- content outliving the package -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Pin_MovesTheContentIntoABlobStore_SoThePartsOutliveThePackage()
    {
        OpcBuilder builder = Deck();
        PreservedPartCopier copier;
        using var blobs = new BlobStore();
        using (Run run = new(builder))
        {
            copier = run.Collect();
            Assert.IsFalse(copier.Parts[0].IsPinned);
            copier.Pin(blobs);
            copier.Pin(blobs);
        }

        // The package and its operation are disposed; the content comes from the store.
        foreach (PreservedPart part in copier.Parts)
        {
            Assert.IsTrue(part.IsPinned, part.Name.Value);
            using var copy = new MemoryStream();
            part.CopyTo(copy);
            CollectionAssert.AreEqual(builder.Parts.Single(p => p.PartName == part.Name.Value).Data, copy.ToArray(), part.Name.Value);
            Assert.AreEqual((long?)copy.Length, part.Length, part.Name.Value);
        }

        Assert.AreEqual(4, blobs.Count, "four parts of different content");
        Assert.ThrowsExactly<ArgumentNullException>(() => copier.Pin(null!));
    }

    // ---- references inside preserved payloads (FR-PPTX-108) ----------------------------------------------------------------------------------

    [TestMethod]
    public void RemapReferences_RenumberedOwner_EveryRecordedReferenceLeadsToTheSameTarget()
    {
        // The slide of the deck relates through an image (given the identifier rId4 here), the preserved link to data1 (rId2) and an external rId9. The
        // save renumbers it from rId1 in the order image, link, external: the identifiers become rId1, rId2 and rId3, so rId4 and rId9 move and rId2 stays.
        using Run run = new(Deck());
        PreservedPartCopier copier = run.Collect();
        PreservedPartPlan relinked = copier.Relink();
        PartGraphNode slide = run.Graph.GetNode(PartName.Parse(Slide1))!;
        var modelled = new List<Relationship>();
        foreach (Relationship relationship in slide.Part.Relationships)
        {
            if (relationship.Type == Odr + "image")
            {
                modelled.Add(relationship with { Id = "rId4" });
            }
        }

        modelled.Add(new Relationship("rId9", Vendor + "note", "https://example.com/n", TargetMode.External));
        List<Relationship> owner = [.. modelled.Take(1), .. relinked.GetLinks(PartName.Parse(Slide1)), .. modelled.Skip(1)];
        AssertSequence(["rId4", "rId2", "rId9"], owner.Select(static r => r.Id));
        RelationshipRenumbering renumbering = RelationshipIdAllocator.Normalize(owner);

        const string Text = "<p14:ext xmlns:p14=\"urn:test:p14\" xmlns:r=\"" + RNamespace + "\" r:embed=\"rId4\" r:id=\"rId2\" r:link=\"rId9\" note=\"rId4\">rId9</p14:ext>";
        PreservedPayload payload = Payload(Text, Ref(Text, "r:embed"), Ref(Text, "r:id"), Ref(Text, "r:link"));

        PreservedPayload remapped = PreservedPartCopier.RemapReferences(payload, renumbering);

        // Only the three recorded places change; the note attribute and the text content that happen to hold the same strings stay.
        Assert.AreEqual(
            "<p14:ext xmlns:p14=\"urn:test:p14\" xmlns:r=\"" + RNamespace + "\" r:embed=\"rId1\" r:id=\"rId2\" r:link=\"rId3\" note=\"rId4\">rId9</p14:ext>",
            remapped.Text);
        AssertSequence(["rId1", "rId2", "rId3"], remapped.RelationshipReferences.Select(remapped.GetRelationshipId));

        // Every recorded reference leads, in the renumbered relationships, to the part that the old identifier led to.
        var before = owner.ToDictionary(static r => r.Id, static r => r.TargetMode == TargetMode.External ? r.Target : r.ResolvedTarget!.Value.Value);
        var after = renumbering.Relationships.ToDictionary(static r => r.Id, static r => r.TargetMode == TargetMode.External ? r.Target : r.ResolvedTarget!.Value.Value);
        for (int i = 0; i < payload.RelationshipReferences.Count; i++)
        {
            string oldId = payload.GetRelationshipId(payload.RelationshipReferences[i]);
            string newId = remapped.GetRelationshipId(remapped.RelationshipReferences[i]);
            Assert.AreEqual(before[oldId], after[newId], oldId + " -> " + newId);
        }

        Assert.AreEqual(Image1, after["rId1"]);
        Assert.AreEqual(Data1, after["rId2"]);
        Assert.AreEqual("https://example.com/n", after["rId3"]);
    }

    [TestMethod]
    public void RemapReferences_PayloadsOfANode_ReturnsOnlyTheOnesThatChanged()
    {
        const string Changed = "<p14:a xmlns:p14=\"urn:test:p14\" xmlns:r=\"" + RNamespace + "\" r:embed=\"rId3\"/>";
        const string Same = "<p14:b xmlns:p14=\"urn:test:p14\" xmlns:r=\"" + RNamespace + "\" r:id=\"rId2\"/>";
        const string None = "<p14:c xmlns:p14=\"urn:test:p14\">rId3</p14:c>";
        PreservedPayload changed = Payload(Changed, Ref(Changed, "r:embed"));
        PreservedPayload same = Payload(Same, Ref(Same, "r:id"));
        PreservedPayload none = Payload(None);
        RelationshipRenumbering renumbering = RelationshipIdAllocator.Normalize(
        [
            new Relationship("rId3", Odr + "image", "../media/image1.png", TargetMode.Internal),
            new Relationship("rId2", Odr + "image", "../media/image2.png", TargetMode.Internal),
        ]);

        // rId3 becomes rId1 and rId2 stays rId2.
        IReadOnlyDictionary<PreservedPayload, PreservedPayload> result = PreservedPartCopier.RemapReferences([changed, same, none], renumbering);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(Changed.Replace("rId3", "rId1", StringComparison.Ordinal), result[changed].Text);
        Assert.IsFalse(result.ContainsKey(same), "rId2 keeps its identifier");
        Assert.IsFalse(result.ContainsKey(none), "the identifier in text content is not a recorded reference");
    }

    // ---- helpers -----------------------------------------------------------------------------------------------------------------------------

    private static PreservedPayload Payload(string text, params PreservedRelationshipReference[] references)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:test:p14",
            "x",
            text,
            "p14",
            [new PreservedNamespace("r", RNamespace)],
            null,
            references,
            null);
    }

    // The reference at the first occurrence of `attribute="..."`, with the offsets computed from the text.
    private static PreservedRelationshipReference Ref(string text, string attribute)
    {
        string needle = attribute + "=\"";
        int at = text.IndexOf(needle, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, at, "fixture: attribute not found");
        int start = at + needle.Length;
        return new PreservedRelationshipReference(attribute, start, text.IndexOf('"', start) - start);
    }

    private static PreservedPart Get(PreservedPartCopier copier, string name)
    {
        Assert.IsTrue(copier.TryGetPart(PartName.Parse(name), out PreservedPart? part), name);
        return part!;
    }

    private static void AssertVia(PreservedPart part, string owner, string id)
    {
        Assert.AreEqual(owner, part.Via.Owner!.Value.Value, part.Name.Value);
        Assert.AreEqual(id, part.Via.Relationship.Id, part.Name.Value);
        Assert.AreEqual(part.Name, part.Via.Relationship.ResolvedTarget, part.Name.Value);
    }

    private static PartDecision Decision(DirtyPartPlan plan, PartName name)
    {
        Assert.IsTrue(plan.TryGetPart(name, out PartDecision? decision), name.Value);
        return decision!;
    }

    private static void AssertSequence<T>(IReadOnlyList<T> expected, IEnumerable<T> actual, string? message = null)
    {
        T[] items = [.. actual];
        Assert.IsTrue(expected.SequenceEqual(items), (message ?? "Sequence") + ": expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", items) + "].");
    }

    // A presentation with a slide and the unknown parts around it (graph order: presentation, slide1, data1, image1, sub.bin, private.png, data2):
    //   package        officeDocument -> presentation
    //   presentation   rId1 slide -> slide1; rId2 vendor -> data1; rId3 external note
    //   slide1         rId1 image -> image1; rId2 vendor -> data1
    //   data1          rId1 vendor -> sub.bin; rId2 image -> image1; rId3 image -> private.png; rId4 vendor -> data1 (itself); rId5 vendor -> missing (dangling)
    //   sub.bin        rId1 vendor -> data2
    private static OpcBuilder Deck(bool dangling = true)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", "<p:presentation/>")
            .AddRelationship(Odr + "slide", "slides/slide1.xml", OpcTargetMode.Internal, "rId1")
            .AddRelationship(Vendor + "vendor", "vendor/data1.xml", OpcTargetMode.Internal, "rId2")
            .AddRelationship(Vendor + "note", "https://example.com/n", OpcTargetMode.External, "rId3"));
        builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", "<p:sld/>")
            .AddRelationship(Odr + "image", "../media/image1.png", OpcTargetMode.Internal, "rId1")
            .AddRelationship(Vendor + "vendor", "../vendor/data1.xml", OpcTargetMode.Internal, "rId2"));
        BuilderPart data1 = new BuilderPart(Data1, VendorType, "<v:data xmlns:v=\"urn:example:vendor\" id=\"1\"/>")
            .AddRelationship(Vendor + "vendor", "extra/sub.bin", OpcTargetMode.Internal, "rId1")
            .AddRelationship(Odr + "image", "../media/image1.png", OpcTargetMode.Internal, "rId2")
            .AddRelationship(Odr + "image", "../media/private.png", OpcTargetMode.Internal, "rId3")
            .AddRelationship(Vendor + "vendor", "data1.xml", OpcTargetMode.Internal, "rId4");
        if (dangling)
        {
            _ = data1.AddRelationship(Vendor + "vendor", "missing.xml", OpcTargetMode.Internal, "rId5");
        }

        builder.AddPart(data1);
        builder.AddPart(new BuilderPart(Image1, "image/png", [1, 2, 3, 4]));
        builder.AddPart(new BuilderPart(Sub, BlobType, [9, 8, 7, 6, 5]).AddRelationship(Vendor + "vendor", "../data2.xml", OpcTargetMode.Internal, "rId1"));
        builder.AddPart(new BuilderPart(Private, "image/png", [10, 20, 30]));
        builder.AddPart(new BuilderPart(Data2, VendorType, "<v:more xmlns:v=\"urn:example:vendor\"/>"));
        return builder;
    }

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Dispatched = PartDispatcher.DispatchAll(Graph, Scope);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public IReadOnlyList<DispatchedPart> Dispatched { get; }

        public PreservedPartCopier Collect(Func<PartName?, Relationship, bool>? isModelled = null)
        {
            return PreservedPartCopier.Collect(Graph, Dispatched, Scope, isModelled);
        }

        // Plans a save of the unchanged deck, or of the deck with the renames: the parts of the model keep the relationships they were read with except
        // for the renamed targets, plus the preserved links that the plan gives back; the preserved parts are the plan's entries.
        public DirtyPartPlan Plan(PreservedPartCopier copier, PreservedPartPlan relinked, Dictionary<PartName, PartName>? renames)
        {
            var tracker = SourcePartTracker.RegisterGraph(Graph);
            var parts = new List<PlannedPart>();
            foreach (PartGraphNode node in Graph.Nodes)
            {
                if (copier.TryGetPart(node.Name, out _))
                {
                    continue;
                }

                ImmutableArray<Relationship>.Builder relationships = ImmutableArray.CreateBuilder<Relationship>();
                foreach (Relationship relationship in node.Part.Relationships)
                {
                    if (relationship.TargetMode == TargetMode.External || PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? _))
                    {
                        relationships.Add(relationship);
                    }
                }

                relationships.AddRange(relinked.GetLinks(node.Name));
                PartName name = renames is not null && renames.TryGetValue(node.Name, out PartName renamed) ? renamed : node.Name;
                ImmutableArray<Relationship> relinkedModelled = relationships.ToImmutable();
                if (renames is not null)
                {
                    var moved = relinkedModelled.ToBuilder();
                    for (int i = 0; i < moved.Count; i++)
                    {
                        if (moved[i].TargetMode == TargetMode.Internal && moved[i].ResolvedTarget is { } target && renames.TryGetValue(target, out PartName to))
                        {
                            moved[i] = moved[i] with { ResolvedTarget = to };
                        }
                    }

                    relinkedModelled = moved.ToImmutable();
                }

                parts.Add(new PlannedPart(name, node.Part.ContentType, relinkedModelled) { Source = node.Name });
            }

            parts.AddRange(relinked.Entries.Select(static e => e.Part));
            return DirtyPartPlanner.Plan(tracker, parts, [.. Package.Relationships]);
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }
}
