// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>The controls of a slide and their parts (T15.09.02). The markup has the form that PowerPoint writes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MED-040")]
[Requirement("SR-MED-041")]
public sealed class ActiveXControlMappingTests
{
    private const string ControlPart = "ppt/activeX/activeX1.xml";
    private const string ControlType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/control";
    private const string Ax = "http://schemas.microsoft.com/office/2006/activeX";
    private const string Player = "{6BF52A52-394A-11D3-B153-00C04F79FAA6}";
    private const string Bag =
        "<ax:ocxPr ax:name=\"URL\" ax:value=\"a.wmv\"/><!--kept--><ax:ocxPr ax:name=\"Font\"><ax:font ax:persistence=\"persistPropertyBag\"/></ax:ocxPr><ax:ocxPr ax:name=\"rate\" ax:value=\"1\" x:y=\"z\" xmlns:x=\"urn:x\"/>";

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly byte[] s_binary = [9, 8, 7];

    internal static string Ocx(string properties, string persistence = "persistPropertyBag", string extra = "", string classId = Player)
    {
        return $"<ax:ocx ax:classid=\"{classId}\" ax:persistence=\"{persistence}\"{extra} xmlns:ax=\"{Ax}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">{properties}</ax:ocx>";
    }

    internal static byte[] Deck(string ocx, byte[]? binary = null)
    {
        const string open = "<p:control name=\"Player1\" r:id=\"rIdOcx\" imgW=\"500\" imgH=\"600\" foo:bar=\"1\" xmlns:foo=\"urn:foo\">";
        const string controls =
            "<p:controls><mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice xmlns:v=\"urn:schemas-microsoft-com:vml\" Requires=\"v\">" + open + "</p:control></mc:Choice>"
            + "<mc:Fallback>" + open + "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"Player1\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdPic\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic></p:control></mc:Fallback></mc:AlternateContent></p:controls>";
        string relationships = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + ObjectDecks.Relationship("rId1", "http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary", "activeX1.bin") + "</Relationships>";
        return ObjectDecks.Edit(
            ObjectDecks.Plain(out _, out _),
            slide => slide.Replace("</p:spTree>", "</p:spTree>" + controls, StringComparison.Ordinal),
            ObjectDecks.Relationship("rIdOcx", ControlType, "../activeX/activeX1.xml") + ObjectDecks.Relationship("rIdPic", ObjectDecks.ImageType, "../media/ocx1.png"),
            (ControlPart, "application/vnd.ms-office.activeX+xml", Encoding.UTF8.GetBytes(ocx)),
            ("ppt/activeX/activeX1.bin", "application/vnd.ms-office.activeX", binary ?? s_binary),
            ("ppt/activeX/_rels/activeX1.xml.rels", string.Empty, Encoding.UTF8.GetBytes(relationships)),
            ("ppt/media/ocx1.png", "image/png", ObjectDecks.Png));
    }

    private static string Describe(ActiveXControl control)
    {
        return string.Join(';', control.Properties.Select(static property => property.Name + "=" + property.Value + (property.IsReadOnly ? "!" : string.Empty)));
    }

    [TestMethod]
    public void PropertyBagControl_IsReadWithItsPropertiesAndPicture()
    {
        ActiveXControl control = ObjectDecks.Load(Deck(Ocx(Bag))).Slides[0].Controls.Single();

        Assert.AreEqual("Player1", control.Name);
        Assert.AreEqual(ActiveXClassIds.WindowsMediaPlayer, control.ClassId);
        Assert.AreEqual(ActiveXPersistence.PropertyBag, control.Persistence);
        Assert.AreEqual("URL=a.wmv;Font=!;rate=1", Describe(control));
        Assert.AreEqual((1000L, 2000L, 3000L, 4000L), (control.Frame.X.Emu, control.Frame.Y.Emu, control.Frame.Width.Emu, control.Frame.Height.Emu));
        Assert.IsNotNull(control.Fallback?.Blip.Image);
        Assert.IsNull(control.BinaryData);
    }

    [TestMethod]
    [DataRow("persistStream", ActiveXPersistence.Stream)]
    [DataRow("persistStreamInit", ActiveXPersistence.StreamInit)]
    [DataRow("persistStorage", ActiveXPersistence.Storage)]
    [DataRow("other", ActiveXPersistence.Unknown)]
    public void BinaryControl_HasItsData(string persistence, ActiveXPersistence expected)
    {
        ActiveXControl control = ObjectDecks.Load(Deck(Ocx(string.Empty, persistence, " r:id=\"rId1\""))).Slides[0].Controls.Single();

        Assert.AreEqual(expected, control.Persistence);
        Assert.AreEqual(BlobId.Compute(s_binary), control.BinaryData);
    }

    [TestMethod]
    [DataRow("<ax:ocx")]
    [DataRow("<other/>")]
    [DataRow("<!DOCTYPE x [<!ENTITY e \"e\">]><ax:ocx xmlns:ax=\"" + Ax + "\" ax:classid=\"" + Player + "\"/>")]
    [DataRow("<ax:ocx xmlns:ax=\"" + Ax + "\" ax:classid=\"nothing\"/>")]
    public void InvalidPart_IsReportedAndKept(string ocx)
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] deck = Deck(ocx);
        Presentation presentation = ObjectDecks.Load(deck, sink);

        ActiveXControl control = presentation.Slides[0].Controls.Single();

        Assert.AreEqual((Guid.Empty, ActiveXPersistence.Unknown, "Player1"), (control.ClassId, control.Persistence, control.Name));
        Assert.ContainsSingle(sink.Diagnostics.Where(static item => item.Code.ToString() == "PS1506"));
        control.Name = "Renamed";
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, ControlPart), ObjectDecks.Part(ObjectDecks.Save(presentation), ControlPart));
    }

    [TestMethod]
    public void MissingPart_IsReported()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] deck = ObjectDecks.Edit(Deck(Ocx(Bag)), static slide => slide.Replace("rIdOcx", "rIdGone", StringComparison.Ordinal));

        Assert.AreEqual(Guid.Empty, ObjectDecks.Load(deck, sink).Slides[0].Controls.Single().ClassId);
        Assert.ContainsSingle(sink.Diagnostics.Where(static item => item.Code.ToString() == "PS1506"));
    }

    [TestMethod]
    public void UneditedControl_IsWrittenAsItWas_WhenItsSlideChanges()
    {
        byte[] deck = Deck(Ocx(Bag));
        Presentation presentation = ObjectDecks.Load(deck);
        presentation.Slides[0].Name = "Changed";

        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, s_p + "controls"), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, s_p + "controls"));
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, ControlPart), ObjectDecks.Part(saved, ControlPart));
        CollectionAssert.AreEqual(s_binary, ObjectDecks.Part(saved, "ppt/activeX/activeX1.bin"));
    }

    [TestMethod]
    public void EditedProperties_ChangeTheControlPartAlone()
    {
        byte[] deck = Deck(Ocx(Bag));
        Presentation presentation = ObjectDecks.Load(deck);
        ActiveXControl control = presentation.Slides[0].Controls.Single();
        control.SetProperty("URL", "b.wmv");
        control.SetProperty("volume", "50");

        byte[] saved = ObjectDecks.Save(presentation);

        string part = ObjectDecks.Text(saved, ControlPart);
        Assert.Contains("<!--kept-->", part);
        Assert.Contains("x:y=\"z\"", part);
        Assert.Contains("<ax:font ax:persistence=\"persistPropertyBag\"", part);
        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, s_p + "controls"), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, s_p + "controls"));
        Presentation again = ObjectDecks.Load(saved);
        ActiveXControl read = again.Slides[0].Controls.Single();
        Assert.AreEqual("URL=b.wmv;Font=!;rate=1;volume=50", Describe(read));

        read.SetProperty("URL", null);
        read.SetProperty("URL", "c");
        Assert.AreEqual("Font=!;rate=1;volume=50;URL=c", Describe(ObjectDecks.Load(ObjectDecks.Save(again)).Slides[0].Controls.Single()));
    }

    [TestMethod]
    public void EditedNameAndFrame_ArePatchedInBothBranches()
    {
        byte[] deck = Deck(Ocx(Bag));
        Presentation presentation = ObjectDecks.Load(deck);
        ActiveXControl control = presentation.Slides[0].Controls.Single();
        control.Name = "New";
        control.Frame = new ShapeFrame(new Length(5), new Length(6), new Length(7), new Length(8), default, false, false);

        byte[] saved = ObjectDecks.Save(presentation);

        XElement[] controls = [.. ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_p + "control")];
        Assert.AreEqual("New New", string.Join(' ', controls.Select(static element => element.Attribute("name")!.Value)));
        Assert.AreEqual("1 1", string.Join(' ', controls.Select(static element => element.Attribute(XName.Get("bar", "urn:foo"))!.Value)));
        Assert.IsNull(controls[0].Element(s_p + "pic"));
        Assert.AreEqual("7", controls[1].Descendants(s_a + "ext").Single().Attribute("cx")!.Value);
        CollectionAssert.AreEqual(ObjectDecks.Part(deck, ControlPart), ObjectDecks.Part(saved, ControlPart));
        ActiveXControl again = ObjectDecks.Load(saved).Slides[0].Controls.Single();
        Assert.AreEqual(control.Frame, again.Frame);
        Assert.IsNotNull(again.Fallback?.Blip.Image);
    }

    [TestMethod]
    public void TooManyProperties_AreReadOnly()
    {
        string bag = string.Concat(Enumerable.Repeat("<ax:ocxPr ax:name=\"a\" ax:value=\"b\"/>", ActiveXControlMapping.MaxProperties + 1));

        ActiveXControl control = ObjectDecks.Load(Deck(Ocx(bag))).Slides[0].Controls.Single();

        Assert.HasCount(ActiveXControlMapping.MaxProperties, control.Properties);
        Assert.IsTrue(control.Properties.All(static property => property.IsReadOnly));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void DeckOfPowerPoint_IsReadAndKept()
    {
        byte[] deck = ObjectDecks.Fixture("activex-controls");
        Presentation presentation = ObjectDecks.Load(deck);
        ActiveXControl[] controls = [.. presentation.Slides[0].Controls];

        Assert.AreEqual("CommandButton1 TextBox1 CheckBox1", string.Join(' ', controls.Select(static control => control.Name)));
        Assert.AreEqual(new Guid("D7053240-CE69-11CD-A777-00DD01143C57"), controls[0].ClassId);
        Assert.IsTrue(Array.TrueForAll(controls, static control => control.Persistence == ActiveXPersistence.Storage && control.BinaryData is not null && control.Fallback is not null));

        controls[1].Name = "Answer";
        byte[] saved = ObjectDecks.Save(presentation);
        foreach (string name in ObjectDecks.PartNames(deck).Where(static name => name.Contains("activeX", StringComparison.Ordinal)))
        {
            CollectionAssert.AreEqual(ObjectDecks.Part(deck, name), ObjectDecks.Part(saved, name), name);
        }

        Assert.AreEqual("CommandButton1 Answer CheckBox1", string.Join(' ', ObjectDecks.Load(saved).Slides[0].Controls.Select(static control => control.Name)));
    }
}
