// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.Objects;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectFixture;
using static PowerSharp.Tests.Agent.Operations.Objects.ObjectKit;

namespace PowerSharp.Tests.Agent.Operations.Objects;

/// <summary>Tests of addOleObject, replaceOleData and setOleDisplay (T15.18.01, FR-MED-414).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-414")]
[Requirement("TR-MED-011")]
public sealed class OleOperationTests
{
    private static AddOleObjectOperation Add(ObjectFixture deck, OleSourceJson? source = null)
    {
        return new AddOleObjectOperation
        {
            Parent = deck.Parent,
            Bounds = Box(100, 200, 914400, 914400),
            Source = source ?? new OleSourceJson { File = TextSource("hello"), FileName = "notes.txt" },
        };
    }

    [TestMethod]
    public void Add_File_EmbedsAPackage()
    {
        var deck = new ObjectFixture();

        _ = Kit.Apply(deck.Presentation, Add(deck) with { Label = "My notes" }).Applied();

        OleObjectFrame frame = deck.Single<OleObjectFrame>();
        Assert.AreEqual("Package", frame.ProgId);
        Assert.AreEqual("My notes", frame.ObjectName);
        Assert.IsTrue(frame.DisplayAsIcon);
        Assert.IsNotNull(frame.Preview);
    }

    [TestMethod]
    public void Add_Link_WebAddress()
    {
        var deck = new ObjectFixture();

        _ = Kit.Apply(deck.Presentation, Add(deck, new OleSourceJson { Link = "https://example.com/a.xlsx", ProgId = "Excel.Sheet.12" })).Applied();

        Assert.IsInstanceOfType<LinkedOle>(deck.Single<OleObjectFrame>().Source);
    }

    [TestMethod]
    [DataRow(@"C:\data\a.xlsx", "PSA1506")]
    [DataRow(@"\\server\share\a.xlsx", "PSA1506")]
    [DataRow("file:///tmp/a.xlsx", "PSA1506")]
    public void Add_LocalLink_IsRefused(string link, string code)
    {
        var deck = new ObjectFixture();

        Assert.AreEqual(code, deck.SingleError(Add(deck, new OleSourceJson { Link = link, ProgId = "Excel.Sheet.12" })).Code);
    }

    [TestMethod]
    public void Add_Errors()
    {
        var deck = new ObjectFixture();

        Assert.AreEqual("PSA1505", deck.SingleError(Add(deck, new OleSourceJson())).Code);
        Assert.AreEqual("PSA1505", deck.SingleError(Add(deck, new OleSourceJson { File = TextSource("x") })).Code);
        Assert.AreEqual("PSA1505", deck.SingleError(Add(deck, new OleSourceJson { Document = TextSource("x"), ContentType = "text/plain" })).Code);
        Assert.AreEqual("PSA1502", deck.SingleError(Add(deck, new OleSourceJson { File = new MediaSourceSpecJson { Path = "a.txt" }, FileName = "a.txt" })).Code);
    }

    [TestMethod]
    public void Replace_KeepsThePreviewAndWarns()
    {
        var deck = new ObjectFixture();
        _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
        OleObjectFrame frame = deck.Single<OleObjectFrame>();

        ApplyResult result = Kit.Apply(deck.Presentation, new ReplaceOleDataOperation
        {
            Target = ElementRef.Of(frame).ToString(),
            Source = new OleSourceJson { File = TextSource("other"), FileName = "other.txt" },
        }).Applied().Result;

        Assert.IsTrue(result.Operations.SelectMany(static o => o.Diagnostics).Any(static d => d.Code == "PSA1516"), string.Join(",", result.Operations.SelectMany(static o => o.Diagnostics).Select(static d => d.Code)));
        Assert.IsTrue(frame.IsPreviewStale);
    }

    [TestMethod]
    public void Replace_ImageNeedsTheImage()
    {
        var deck = new ObjectFixture();
        _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
        string target = ElementRef.Of(deck.Single<OleObjectFrame>()).ToString();
        var source = new OleSourceJson { File = TextSource("other"), FileName = "other.txt" };

        Assert.AreEqual("PSA1505", deck.SingleError(new ReplaceOleDataOperation { Target = target, Source = source, Preview = OlePreviewChoice.Image }).Code);
    }

    [TestMethod]
    public void Display_ChangeWithoutRenderer_Warns()
    {
        var deck = new ObjectFixture();
        _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
        OleObjectFrame frame = deck.Single<OleObjectFrame>();
        string target = ElementRef.Of(frame).ToString();

        ApplyResult result = Kit.Apply(deck.Presentation, new SetOleDisplayOperation { Target = target, DisplayAsIcon = false }).Applied().Result;

        Assert.IsFalse(frame.DisplayAsIcon);
        Assert.IsTrue(result.Operations.SelectMany(static o => o.Diagnostics).Any(static d => d.Code == "PSA1516"));
        _ = Kit.Apply(deck.Presentation, new SetOleDisplayOperation { Target = target, DisplayAsIcon = true, Icon = Picture }).Applied();
        Assert.IsFalse(frame.IsPreviewStale);
    }

    [TestMethod]
    public void WrongTarget_IsPsa1514()
    {
        var deck = new ObjectFixture();
        _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
        _ = Kit.Apply(deck.Presentation, new AddZoomOperation { Parent = deck.Parent, Kind = ZoomKind.Slide, Target = System.Text.Json.JsonElement.Parse("\"" + ElementRef.Of(deck.Other) + "\""), Bounds = Box(0, 0, 100, 100) }).Applied();

        OpError error = deck.SingleError(new SetOleDisplayOperation { Target = ElementRef.Of(deck.Single<SlideZoomFrame>()).ToString(), DisplayAsIcon = false });

        Assert.AreEqual("PSA1514", error.Code);
    }

    [TestMethod]
    public void Apply_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck => Add(deck));
    }

    [TestMethod]
    public void Change_DryRunUndoRollback()
    {
        DryRunUndoAndRollback(static deck =>
        {
            _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
            return new ReplaceOleDataOperation { Target = ElementRef.Of(deck.Single<OleObjectFrame>()).ToString(), Source = new OleSourceJson { Link = "https://example.com/b.docx", ProgId = "Word.Document.12" } };
        });
        DryRunUndoAndRollback(static deck =>
        {
            _ = Kit.Apply(deck.Presentation, Add(deck)).Applied();
            return new SetOleDisplayOperation { Target = ElementRef.Of(deck.Single<OleObjectFrame>()).ToString(), DisplayAsIcon = false, Label = "x" };
        });
    }
}
