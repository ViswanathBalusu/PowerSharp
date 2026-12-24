// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>
/// Tests of the hidden formatting of T10.01.07: <c>a14:hiddenFill</c>, <c>a14:hiddenLine</c>, <c>a14:hiddenEffects</c>,
/// <c>a14:hiddenScene3d</c> and <c>a14:hiddenSp3d</c> of <c>p:spPr/a:extLst</c> stay preserved with their extension URIs and are
/// exposed read-only through <see cref="ShapeFormat.Hidden"/> (FR-FMT-004, SR-FMT-110).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-004")]
[Requirement("SR-FMT-110")]
[Requirement("SR-FMT-111")]
public sealed class HiddenFormattingTests
{
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";

    // The extension URIs that spec 21 section 5.6 lists for the three hidden elements it observed in PowerPoint files.
    private const string FillUri = "{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}";
    private const string LineUri = "{91240B29-F687-4F45-9708-019B960494DF}";
    private const string EffectsUri = "{AF507438-7753-43E0-B8FC-AC1667EBCBE1}";

    private static PreservedPayload Ext(string uri, string childXml, string extAttributes = "", IEnumerable<PreservedNamespace>? outer = null)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            DrawingMl,
            "ext",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"" + uri + "\"" + extAttributes + ">" + childXml + "</a:ext>",
            prefix: "a",
            namespaces: outer,
            extensionUri: uri);
    }

    private static PreservedPayload Hidden(string uri, string localName, string content = "")
    {
        return Ext(uri, "<a14:" + localName + " xmlns:a14=\"" + A14 + "\">" + content + "</a14:" + localName + ">");
    }

    private static ShapeFormat NewFormat(params PreservedPayload[] payloads)
    {
        var shape = new AutoShape();
        foreach (PreservedPayload payload in payloads)
        {
            shape.Format.Preserved.Add(payload);
        }

        return shape.Format;
    }

    // ---- The five elements ----

    [TestMethod]
    public void ShapeWithoutPreservedContent_HasNoHiddenFormatting()
    {
        Assert.IsNull(new AutoShape().Format.Hidden);
        Assert.IsNull(new Connector().Format.Hidden);
    }

    [TestMethod]
    public void EachHiddenElement_IsExposedAsItsOwnMember_WithItsUri()
    {
        PreservedPayload fill = Hidden(FillUri, "hiddenFill", "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>");
        PreservedPayload line = Hidden(LineUri, "hiddenLine", "<a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill></a:ln>");
        PreservedPayload effects = Hidden(EffectsUri, "hiddenEffects", "<a:effectLst/>");
        PreservedPayload scene = Hidden("{C572A759-6A51-4108-AA02-DFA0A04FC94B}", "hiddenScene3d");
        PreservedPayload shape3D = Hidden("{AAAAAAAA-0000-0000-0000-000000000004}", "hiddenSp3d");
        ShapeFormat format = NewFormat(fill, line, effects, scene, shape3D);

        HiddenFormatting? hidden = format.Hidden;

        Assert.IsNotNull(hidden);
        Assert.AreSame(fill, hidden.Fill);
        Assert.AreSame(line, hidden.Line);
        Assert.AreSame(effects, hidden.Effects);
        Assert.AreSame(scene, hidden.Scene3D);
        Assert.AreSame(shape3D, hidden.Shape3D);
        Assert.AreEqual(FillUri, hidden.Fill!.ExtensionUri);
        Assert.AreEqual(LineUri, hidden.Line!.ExtensionUri);
        Assert.AreEqual(EffectsUri, hidden.Effects!.ExtensionUri);
        CollectionAssert.AreEqual(new[] { fill, line, effects, scene, shape3D }, hidden.Payloads.ToArray());
    }

    [TestMethod]
    public void OnlyThePresentKinds_AreMembers()
    {
        PreservedPayload line = Hidden(LineUri, "hiddenLine");
        ShapeFormat format = NewFormat(line);

        HiddenFormatting? hidden = format.Hidden;

        Assert.IsNotNull(hidden);
        Assert.IsNull(hidden.Fill);
        Assert.AreSame(line, hidden.Line);
        Assert.IsNull(hidden.Effects);
        Assert.IsNull(hidden.Scene3D);
        Assert.IsNull(hidden.Shape3D);
        Assert.AreEqual(1, hidden.Payloads.Count);
    }

    [TestMethod]
    public void HiddenPayloads_AreTheSameObjectsAsThePreservedContent()
    {
        PreservedPayload fill = Hidden(FillUri, "hiddenFill");
        ShapeFormat format = NewFormat(fill);

        Assert.AreSame(format.Preserved[0], format.Hidden!.Fill);
        Assert.AreEqual(PreservedKind.Extension, format.Hidden.Fill!.Kind);
        Assert.AreEqual(PreservedAnchor.ExtensionList, format.Hidden.Fill.Anchor);
    }

    // ---- Order and mixing with other extensions ----

    [TestMethod]
    public void HiddenAndUnknownExtensions_KeepOneSharedOrder()
    {
        PreservedPayload unknown1 = Ext("{AAAAAAAA-0000-0000-0000-000000000005}", "<x:one xmlns:x=\"urn:x\"/>");
        PreservedPayload fill = Hidden(FillUri, "hiddenFill");
        PreservedPayload unknown2 = Ext("{AAAAAAAA-0000-0000-0000-000000000006}", "<x:two xmlns:x=\"urn:x\"/>");
        PreservedPayload line = Hidden(LineUri, "hiddenLine");
        PreservedPayload unknown3 = Ext("{AAAAAAAA-0000-0000-0000-000000000007}", "<x:three xmlns:x=\"urn:x\"/>");
        ShapeFormat format = NewFormat(unknown1, fill, unknown2, line, unknown3);

        PreservedPayload[] expected = [unknown1, fill, unknown2, line, unknown3];
        Assert.AreEqual(5, format.Preserved.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreSame(expected[i], format.Preserved[i]);
        }

        CollectionAssert.AreEqual(new[] { fill, line }, format.Hidden!.Payloads.ToArray());
    }

    [TestMethod]
    public void RepeatedKind_FirstIsTheMember_AndEveryOneIsListed()
    {
        PreservedPayload first = Hidden(FillUri, "hiddenFill", "<a:noFill/>");
        PreservedPayload second = Hidden("{AAAAAAAA-0000-0000-0000-000000000008}", "hiddenFill", "<a:solidFill><a:srgbClr val=\"000000\"/></a:solidFill>");
        ShapeFormat format = NewFormat(first, second);

        HiddenFormatting hidden = format.Hidden!;

        Assert.AreSame(first, hidden.Fill);
        CollectionAssert.AreEqual(new[] { first, second }, hidden.Payloads.ToArray());
    }

    // ---- Recognition ----

    [TestMethod]
    public void ElementIsRecognizedByNameAndNamespace_NotByUri()
    {
        PreservedPayload other = Hidden("{00000000-0000-0000-0000-000000000000}", "hiddenEffects");
        PreservedPayload lowerCase = Hidden("{909e8e84-426e-40dd-afc4-6f175d3dccd1}", "hiddenFill");
        PreservedPayload noBraces = Hidden("909E8E84-426E-40DD-AFC4-6F175D3DCCD1", "hiddenLine");

        HiddenFormatting hidden = NewFormat(other, lowerCase, noBraces).Hidden!;

        Assert.AreSame(other, hidden.Effects);
        Assert.AreSame(lowerCase, hidden.Fill);
        Assert.AreSame(noBraces, hidden.Line);
    }

    [TestMethod]
    public void ElementWithAnyPrefix_OrTheDefaultNamespace_IsRecognized()
    {
        PreservedPayload prefixed = Ext(FillUri, "<q:hiddenFill xmlns:q=\"" + A14 + "\"/>");
        PreservedPayload defaulted = Ext(LineUri, "<hiddenLine xmlns=\"" + A14 + "\"><a:ln xmlns:a=\"" + DrawingMl + "\"/></hiddenLine>");
        PreservedPayload single = Ext(EffectsUri, "<a14:hiddenEffects xmlns:a14='" + A14 + "'/>");

        HiddenFormatting hidden = NewFormat(prefixed, defaulted, single).Hidden!;

        Assert.AreSame(prefixed, hidden.Fill);
        Assert.AreSame(defaulted, hidden.Line);
        Assert.AreSame(single, hidden.Effects);
    }

    [TestMethod]
    public void NamespaceDeclaredOnTheExtElement_OrOutsideThePayload_IsFound()
    {
        var onExt = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            DrawingMl,
            "ext",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" xmlns:m=\"" + A14 + "\" uri=\"" + FillUri + "\"><m:hiddenFill/></a:ext>",
            prefix: "a",
            extensionUri: FillUri);
        PreservedPayload outside = Ext(LineUri, "<z:hiddenLine/>", outer: [new PreservedNamespace("z", A14)]);

        HiddenFormatting hidden = NewFormat(onExt, outside).Hidden!;

        Assert.AreSame(onExt, hidden.Fill);
        Assert.AreSame(outside, hidden.Line);
    }

    [TestMethod]
    public void NamespaceNearestTheElement_Wins()
    {
        // The prefix is rebound on the child to a foreign namespace, so the element is not a hidden fill.
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            DrawingMl,
            "ext",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" xmlns:m=\"" + A14 + "\" uri=\"" + FillUri + "\"><m:hiddenFill xmlns:m=\"urn:other\"/></a:ext>",
            prefix: "a",
            extensionUri: FillUri);

        Assert.IsNull(NewFormat(payload).Hidden);
    }

    [TestMethod]
    public void SameLocalNameInAnotherNamespace_IsNotHiddenFormatting()
    {
        PreservedPayload foreign = Ext(FillUri, "<x:hiddenFill xmlns:x=\"urn:not-a14\"/>");
        PreservedPayload undeclared = Ext(LineUri, "<u:hiddenLine/>");
        PreservedPayload noNamespace = Ext(EffectsUri, "<hiddenEffects/>");

        Assert.IsNull(NewFormat(foreign, undeclared, noNamespace).Hidden);
    }

    [TestMethod]
    public void OtherA14Extensions_AreNotHiddenFormatting()
    {
        PreservedPayload shadow = Ext("{53640926-AAD7-44D8-BBD7-CCE9431645EC}", "<a14:shadowObscured xmlns:a14=\"" + A14 + "\"/>");
        PreservedPayload similar = Ext(FillUri, "<a14:hiddenFillX xmlns:a14=\"" + A14 + "\"/>");
        PreservedPayload wrongCase = Ext(LineUri, "<a14:HiddenLine xmlns:a14=\"" + A14 + "\"/>");

        Assert.IsNull(NewFormat(shadow, similar, wrongCase).Hidden);
    }

    [TestMethod]
    public void CommentsAndInstructions_BeforeTheChild_AreSkipped()
    {
        PreservedPayload payload = Ext(
            FillUri,
            "  <!-- a > comment --><?pi data?>\n  <a14:hiddenFill xmlns:a14=\"" + A14 + "\"/>");

        Assert.AreSame(payload, NewFormat(payload).Hidden!.Fill);
    }

    [TestMethod]
    public void AngleBracketInAnAttributeValue_DoesNotEndTheStartTag()
    {
        PreservedPayload onExt = Ext(
            FillUri,
            "<a14:hiddenFill xmlns:a14=\"" + A14 + "\"/>",
            extAttributes: " note=\"a>b\"");
        PreservedPayload onChild = Ext(LineUri, "<a14:hiddenLine note='x>y' xmlns:a14=\"" + A14 + "\"/>");

        HiddenFormatting hidden = NewFormat(onExt, onChild).Hidden!;

        Assert.AreSame(onExt, hidden.Fill);
        Assert.AreSame(onChild, hidden.Line);
    }

    [TestMethod]
    public void DamagedOrEmptyExtensionText_IsNotHiddenFormatting()
    {
        string[] texts =
        [
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"/>",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"></a:ext>",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\">text only</a:ext>",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"><a14:hiddenFill",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"><a14:hiddenFill xmlns:a14=\"" + A14,
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"><!-- never closed <a14:hiddenFill xmlns:a14=\"" + A14 + "\"/>",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"><?pi never closed <a14:hiddenFill/>",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"><a14:hiddenFill xmlns:a14>",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"{X}\"><a14:hiddenFill xmlns:a14=>",
            "<a:ext uri=\"{X}\">",
            "<a:ext",
            "<",
            "x",
        ];

        foreach (string text in texts)
        {
            var payload = PreservedPayload.CreateXml(
                PreservedFormat.Ooxml,
                PreservedKind.Extension,
                PreservedAnchor.ExtensionList,
                DrawingMl,
                "ext",
                text,
                prefix: "a",
                extensionUri: "{X}");

            Assert.IsNull(NewFormat(payload).Hidden, text);
        }
    }

    [TestMethod]
    public void PayloadsThatAreNotOoxmlExtensions_AreIgnored()
    {
        var element = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            A14,
            "hiddenFill",
            "<a:ext xmlns:a=\"" + DrawingMl + "\"><a14:hiddenFill xmlns:a14=\"" + A14 + "\"/></a:ext>");
        var odf = PreservedPayload.CreateXml(
            PreservedFormat.Odf,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            DrawingMl,
            "ext",
            "<a:ext xmlns:a=\"" + DrawingMl + "\"><a14:hiddenFill xmlns:a14=\"" + A14 + "\"/></a:ext>",
            extensionUri: "{X}");
        var record = PreservedPayload.CreateRecord(PreservedAnchor.AfterChild(0), "RT_HiddenFill", [1, 2, 3]);

        ShapeFormat format = NewFormat(element, odf, record);

        Assert.IsNull(format.Hidden);
        Assert.AreEqual(3, format.Preserved.Count, "Payloads that are not hidden formatting stay preserved.");
    }

    // ---- Read-only view ----

    [TestMethod]
    public void HiddenFormatting_HasNoPublicSetter_AndNoMutatorButRestore()
    {
        Type type = typeof(HiddenFormatting);

        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            Assert.IsNull(property.SetMethod, property.Name);
        }

        string[] methods = [.. type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName).Select(m => m.Name)];
        CollectionAssert.AreEqual(new[] { nameof(HiddenFormatting.Restore) }, methods);
        Assert.AreEqual(0, type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length);
        Assert.IsNull(typeof(ShapeFormat).GetProperty(nameof(ShapeFormat.Hidden))!.SetMethod);
    }

    [TestMethod]
    public void Hidden_IsASnapshot_ThatFollowsThePreservedContentOnTheNextRead()
    {
        ShapeFormat format = NewFormat();
        Assert.IsNull(format.Hidden);

        PreservedPayload fill = Hidden(FillUri, "hiddenFill");
        format.Preserved.Add(fill);
        HiddenFormatting? afterAdd = format.Hidden;

        Assert.IsNotNull(afterAdd);
        Assert.AreSame(fill, afterAdd.Fill);

        PreservedPayload line = Hidden(LineUri, "hiddenLine");
        format.Preserved.Add(line);

        Assert.IsNull(afterAdd.Line, "The snapshot taken before the second extension does not change.");
        Assert.AreSame(line, format.Hidden!.Line);
    }

    // ---- Interaction with editing ----

    [TestMethod]
    public void EditingTheDeclaredFill_LeavesHiddenFormattingUntouched()
    {
        PreservedPayload fill = Hidden(FillUri, "hiddenFill", "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>");
        ShapeFormat format = NewFormat(fill);

        format.Fill = Fill.None;
        format.Fill = null;

        Assert.AreSame(fill, format.Hidden!.Fill);
        Assert.AreEqual(1, format.Preserved.Count);
    }

    [TestMethod]
    public void Rollback_KeepsHiddenFormatting()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("3c1f6a52-2c7e-4f5d-9b8a-1d2e3f405162") });
        using (presentation)
        {
            var tree = new ShapeTree();
            tree.AttachTo(presentation);
            var shape = new AutoShape { Id = 2 };
            tree.Shapes.AttachLast(shape);
            PreservedPayload fill = Hidden(FillUri, "hiddenFill");
            PreservedPayload other = Ext("{AAAAAAAA-0000-0000-0000-000000000009}", "<x:foo xmlns:x=\"urn:x\"/>");
            shape.Format.Preserved.Add(fill);
            shape.Format.Preserved.Add(other);

            using (var transaction = DeckTransaction.Begin(presentation))
            {
                shape.Format.Fill = Fill.None;
                transaction.Rollback();
            }

            Assert.IsNull(shape.Format.Fill);
            Assert.AreSame(fill, shape.Format.Hidden!.Fill);
            Assert.AreSame(fill, shape.Format.Preserved[0]);
            Assert.AreSame(other, shape.Format.Preserved[1]);
        }
    }

    [TestMethod]
    public void Connector_ExposesHiddenFormattingToo()
    {
        var connector = new Connector();
        PreservedPayload line = Hidden(LineUri, "hiddenLine");
        connector.Format.Preserved.Add(line);

        Assert.AreSame(line, connector.Format.Hidden!.Line);
    }
}
