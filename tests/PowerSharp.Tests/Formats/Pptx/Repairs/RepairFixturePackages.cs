// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using static PowerSharp.Tests.Formats.Pptx.Repairs.RepairDeck;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcContentTypeRegistration = PowerSharp.Testing.Builders.OpcContentTypeRegistration;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// The packages of the repair fixtures (T21.11.04): for each fixture identifier of <c>corpus/fixtures/repairs/manifest.json</c>, the bytes of the deck of <see cref="RepairDeck"/> with
/// one damage written into it. The packages are not committed (FR-TST-040, as for <c>corpus/damaged</c> and <c>corpus/bombs</c>): the tests build them in memory and check their size and
/// SHA-256 against the manifest. This file uses only the independent OPC builder of the test utilities and <see cref="RepairDeck"/>, no type of the library, so that the Conformance
/// project, which sees no internals (FR-TST-010), compiles it in with <see cref="RepairDeck"/>, as <c>PowerSharp.Tests</c> does. The builder writes stored entries with fixed
/// timestamps, so the bytes are the same on every run and platform.
/// </summary>
internal static class RepairFixturePackages
{
    private const string Odr = R + "/";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Unknown = "urn:powersharp:fixture:unknown";
    private const string Orphan = "/ppt/orphan.xml";
    private const string Outside = "../../../outside.xml";

    private const string Tree = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>";

    // The deck's presentation part with one more entry in p:sldIdLst: id 258 names rId5, the target of the entry with id 256.
    private const string RepeatingIdList = "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/>"
        + "<p:sldMasterId id=\"2147483652\" r:id=\"rId2\"/></p:sldMasterIdLst><p:notesMasterIdLst><p:notesMasterId r:id=\"rId3\"/></p:notesMasterIdLst>"
        + "<p:handoutMasterIdLst><p:handoutMasterId r:id=\"rId4\"/></p:handoutMasterIdLst><p:sldIdLst><p:sldId id=\"256\" r:id=\"rId5\"/>"
        + "<p:sldId id=\"257\" r:id=\"rId6\"/><p:sldId id=\"258\" r:id=\"rId5\"/></p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>";

    private const string UnknownContentSlide = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:u=\"" + Unknown + "\"><p:cSld>" + Tree + "</p:cSld><u:Thing flag=\"1\"/></p:sld>";

    private const string UnresolvedAlternateContentSlide = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:u=\"" + Unknown + "\"><p:cSld>"
        + "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
        + "<mc:AlternateContent><mc:Choice Requires=\"u\"><p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Unresolved\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Choice></mc:AlternateContent>"
        + "</p:spTree></p:cSld></p:sld>";

    /// <summary>Builds the package of a fixture.</summary>
    /// <param name="id">The identifier of the fixture, as the manifest lists it.</param>
    /// <returns>The bytes of the package.</returns>
    /// <exception cref="ArgumentException">There is no fixture of that identifier.</exception>
    public static byte[] Build(string id)
    {
        return id switch
        {
            "ps2101-part-without-content-type" => Package(static builder => Part(builder, Slide2).Registration = OpcContentTypeRegistration.None),
            "ps2102-content-type-mismatch" => Package(static builder => Part(builder, Slide2).ContentType = "application/vnd.openxmlformats-officedocument.theme+xml"),
            "ps2103-slide" => Package(null, new RepairDeck().With(Slide1, Broken("sld"))),
            "ps2103-notes-slide" => Package(null, new RepairDeck().With(Notes1, Broken("notes"))),
            "ps2103-layout" => Package(null, new RepairDeck().With(Layout1, Broken("sldLayout"))),
            "ps2103-master-unused" => Package(null, new RepairDeck().With(Master2, Broken("sldMaster"))),
            "ps2103-master-with-slides" => Package(null, new RepairDeck().With(Master1, Broken("sldMaster"))),
            "ps2103-theme" => Package(null, new RepairDeck().With(Theme1, "<a:theme xmlns:a=\"" + A + "\" name=\"One\"><a:themeElements></a:theme>")),
            "ps2103-other-part" => Package(null, new RepairDeck().With(Tags1, "<p:tagLst xmlns:p=\"" + P + "\"><p:tag></p:tagLst>")),
            "ps2104-relationship-target-missing" => Package(static builder => _ = builder.Parts.Remove(Part(builder, Tags1))),
            "ps2105-part-names-equal-ignoring-case" => Package(static builder => builder.AddPart(
                new BuilderPart("/ppt/slides/Slide1.xml", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml", "<p:sldLayout xmlns:p=\"" + P + "\"/>") { Registration = OpcContentTypeRegistration.None })),
            "ps2106-duplicate-relationship-id" => Package(static builder => _ = Part(builder, Slide2).AddRelationship(Odr + "tags", "../tags/tag1.xml", id: "rId2")),
            "ps2107-relationship-target-invalid" => Package(static builder => _ = Part(builder, Slide2).AddRelationship(Odr + "tags", Outside, id: "rId3")),
            "ps2108-unexpected-root-element" => Package(null, new RepairDeck().With(Tags1, "<p:cmLst xmlns:p=\"" + P + "\"/>")),
            "ps2108-main-part-not-a-presentation" => Package(null, new RepairDeck().With(Main, "<p:sld xmlns:p=\"" + P + "\"/>")),
            "ps2109-id-list-repeats-a-target" => Package(null, new RepairDeck().With(Main, RepeatingIdList)),
            "ps2110-non-ignorable-unknown-content" => Package(null, new RepairDeck().With(Slide2, UnknownContentSlide)),
            "ps2111-alternate-content-unresolved" => Package(null, new RepairDeck().With(Slide2, UnresolvedAlternateContentSlide)),
            "ps2113-unreachable-part" => Package(static builder => builder.AddPart(new BuilderPart(Orphan, "application/xml", "<x/>"))),
            "ps2114-settings-parts-missing" => Package(null, new RepairDeck { Settings = false }),
            "ps2118-variant-mismatch" => Package(static builder => Part(builder, Main).ContentType = "application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml"),
            "ps2119-slide-not-listed" => Package(null, new RepairDeck { UnlistedSlide = true }),
            "ps2120-layout-not-listed" => Package(null, new RepairDeck { Slide2Layout = Layout4 }),
            "ps2121-master-without-layouts" => Package(null, new RepairDeck { Master2ListsLayout3 = false }),
            _ => throw new ArgumentException("There is no repair fixture " + id + ".", nameof(id)),
        };
    }

    // The package of a deck, with a change to the builder before it is built.
    private static byte[] Package(Action<OpcBuilder>? change, RepairDeck? deck = null)
    {
        OpcBuilder builder = (deck ?? new RepairDeck()).Build();
        change?.Invoke(builder);
        return builder.Build();
    }

    private static BuilderPart Part(OpcBuilder builder, string name)
    {
        return builder.Parts.Single(p => string.Equals(p.PartName, name, StringComparison.Ordinal));
    }
}
