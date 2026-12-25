// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Binding;
using PowerSharp.Enhancements;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The operation <c>bindTemplate</c> and the typed call that runs it (T40.09.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-053")]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-903")]
[Requirement("FR-ENH-904")]
public sealed class BindTemplateOperationTests
{
    private static readonly byte[] s_template = Template();
    private static readonly string s_data = BindingTemplateBuilder.ReportData.Replace("$LOGO", BindingDecks.Png, StringComparison.Ordinal);

    private static byte[] Template()
    {
        using Presentation deck = BindingTemplateBuilder.Report();
        return BindingDecks.Save(deck);
    }

    private static Presentation Deck()
    {
        return Presentation.Load(s_template);
    }

    private static string Request(string members)
    {
        return "{ \"ops\": [ { \"op\": \"bindTemplate\", \"data\": " + s_data + members + " } ] }";
    }

    private static OpError Error(string json)
    {
        using Presentation deck = Deck();
        byte[] before = BindingDecks.Save(deck);
        ApplyResult result = DocumentOps.Engine.ApplyJson(deck, json);
        Assert.AreNotEqual(ApplyStatus.Applied, result.Status);
        CollectionAssert.AreEqual(before, BindingDecks.Save(deck), "A refused operation changed the deck.");
        return result.Errors[0];
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(", \"unresolved\": \"blank\", \"fit\": \"cover\"")]
    public void TheOperationAndTheTypedCall_SaveTheSameBytes(string members)
    {
        BindOptions options = members.Length == 0
            ? new BindOptions { InPlace = true }
            : new BindOptions { InPlace = true, Unresolved = UnresolvedPolicy.Blank, PictureFit = BindingPictureFit.Cover };
        using Presentation byJson = Deck();
        using Presentation typed = Deck();
        using Presentation template = Deck();

        ApplyResult result = DocumentOps.Engine.ApplyJson(byJson, Request(members));
        _ = typed.Bind(JsonElement.Parse(s_data), options);
        using Presentation copy = template.Bind(JsonElement.Parse(s_data), options with { InPlace = false }).Presentation;

        Assert.AreEqual(ApplyStatus.Applied, result.Status, DocumentOps.ErrorText(result));
        byte[] saved = BindingDecks.Save(byJson);
        CollectionAssert.AreEqual(saved, BindingDecks.Save(typed));
        CollectionAssert.AreEqual(saved, BindingDecks.Save(copy));
        CollectionAssert.AreEqual(s_template, BindingDecks.Save(template));
    }

    [TestMethod]
    public void TheCulture_FormatsNumbersAndDates()
    {
        TestGlobalization.RequireCultureData();
        using Presentation byJson = Deck();
        using Presentation typed = Deck();

        _ = DocumentOps.Engine.ApplyJson(byJson, Request(", \"culture\": \"de-DE\""));
        _ = typed.Bind(JsonElement.Parse(s_data), new BindOptions { InPlace = true, Culture = CultureInfo.GetCultureInfo("de-DE") });

        Assert.Contains("As of 31 März 2026/Paid: 1.234,50", BindingDecks.SlidesOf(byJson));
        CollectionAssert.AreEqual(BindingDecks.Save(typed), BindingDecks.Save(byJson));
    }

    [TestMethod]
    public void TheResult_HasTheRefsOfWhatChanged()
    {
        using Presentation deck = Deck();
        string repeated = ElementRef.Of(deck.Slides[2]).ToString();
        string removed = ElementRef.Of(deck.Slides[3]).ToString();

        OperationResult result = DocumentOps.Engine.ApplyJson(deck, Request(", \"schema\": { \"type\": \"object\" }")).Operations.Single();

        string[] created = [.. deck.Slides.Skip(2).Select(static slide => ElementRef.Of(slide).ToString())];
        Assert.HasCount(2, created);
        Assert.IsEmpty(created.Except(result.Created.Select(static item => item.ToString())));
        CollectionAssert.IsSubsetOf((string[])[repeated, removed], result.Deleted.Select(static item => item.ToString()).ToArray());
        JsonElement data = result.Data!.Value;
        Assert.AreEqual("2 2 0 notMeasured", string.Join(' ', data.GetProperty("createdSlides"), data.GetProperty("removedSlides"), data.GetProperty("unresolvedCount"), data.GetProperty("overflow")));
    }

    [TestMethod]
    [Requirement("FR-ENH-900")]
    public void ADryRun_SaysTheSameAndChangesNothing()
    {
        IReadOnlyList<DeckOperation> operations = RequestReader.Read(Request(string.Empty), OperationRegistry.Core, null).Request!.Operations;

        _ = DocumentOps.Kit.DryRunEqualsRealRun(Deck, ApplyOptions.Default, [.. operations]);
    }

    [TestMethod]
    public void UndoAndRedo_GiveTheFilesBack()
    {
        using Presentation bound = Deck();
        using Presentation deck = Deck();
        _ = deck.EnableHistory(HistoryOptions.Default);

        _ = bound.Bind(JsonElement.Parse(s_data), new BindOptions { InPlace = true });
        _ = deck.Bind(JsonElement.Parse(s_data), new BindOptions { InPlace = true });
        Assert.IsNotNull(deck.History!.Undo());
        Assert.AreEqual(DocumentOps.Describe(s_template), DocumentOps.Describe(BindingDecks.Save(deck)));

        Assert.IsNotNull(deck.History.Redo());
        Assert.AreEqual(DocumentOps.Describe(BindingDecks.Save(bound)), DocumentOps.Describe(BindingDecks.Save(deck)));
    }

    [TestMethod]
    public void Errors_ChangeNothingAndSayWhere()
    {
        OpError limit = Error(Request(", \"maxGeneratedSlides\": 1"));
        Assert.AreEqual("PSA4002", limit.Code);
        Assert.Contains("MaxGeneratedSlides", limit.Message);

        OpError missing = Error("""{ "ops": [ { "op": "bindTemplate", "data": {}, "unresolved": "error" } ] }""");
        Assert.AreEqual("PSA4003 /ops/0/data", missing.Code + " " + missing.JsonPointer);
        Assert.IsNotNull(missing.Target);
        Assert.IsFalse(string.IsNullOrEmpty(missing.Hint));

        Assert.AreEqual("PSA4003", Error("""{ "ops": [ { "op": "bindTemplate", "data": {}, "schema": { "type": "object", "required": [ "title" ] } } ] }""").Code);
    }

    [TestMethod]
    public void WrongRequests_AreRefusedBeforeAnythingIsBound()
    {
        Assert.EndsWith("/culture", Error(Request(", \"culture\": \"no such culture\"")).JsonPointer);
        Assert.EndsWith("/maxGeneratedSlides", Error(Request(", \"maxGeneratedSlides\": 1001")).JsonPointer);
        Assert.EndsWith("/maxGeneratedParagraphs", Error(Request(", \"maxGeneratedParagraphs\": 0")).JsonPointer);
        Assert.EndsWith("/maxNestingDepth", Error(Request(", \"maxNestingDepth\": 17")).JsonPointer);
        Assert.StartsWith("/ops/0", Error("""{ "ops": [ { "op": "bindTemplate" } ] }""").JsonPointer);
        Assert.IsNotNull(Error("""{ "ops": [ { "op": "bindTemplate", "data": { "a": "\ud800" } } ] }""").Code);
        Assert.StartsWith("/ops/0", Error("""{ "ops": [ { "op": "bindTemplate", "data": "text" } ] }""").JsonPointer);
        Assert.StartsWith("/ops/0", Error("""{ "ops": [ { "op": "bindTemplate", "data": {}, "unresolved": "ignore" } ] }""").JsonPointer);
    }

    [TestMethod]
    public void AFailureLaterInTheBatch_UndoesTheBinding()
    {
        Assert.AreEqual(PsaCodes.UnknownTarget, Error("{ \"ops\": [ { \"op\": \"bindTemplate\", \"data\": " + s_data + " }, { \"op\": \"setRotation\", \"target\": \"slide:999/shape:1\", \"degrees\": 1 } ] }").Code);
    }

    [TestMethod]
    public void UnresolvedPaths_AreWarnings()
    {
        using Presentation deck = Deck();

        OperationResult result = DocumentOps.Engine.ApplyJson(deck, """{ "ops": [ { "op": "bindTemplate", "data": { "title": "T" } } ] }""").Operations.Single();

        Assert.IsTrue(result.Diagnostics.Any(static diagnostic => diagnostic.Code == "PSA4003" && diagnostic.Message.Contains("'logo'", StringComparison.Ordinal)));
        Assert.IsGreaterThan(3, result.Data!.Value.GetProperty("unresolvedCount").GetInt32());
    }

    [TestMethod]
    public void ANewDeck_LeavesTheTemplate()
    {
        using Presentation template = Deck();
        long version = template.Version;
        Presentation? kept = null;
        var operation = new BindTemplateOperation { Data = JsonElement.Parse(s_data) };

        NewDeckResult result = BindTemplateOperation.RunAsNewDeck("t", operation, handle => handle == "t" ? template : null, Keep);

        using Presentation bound = kept!;
        Assert.AreEqual("new", result.Deck, result.ErrorMessage);
        Assert.AreEqual(version, template.Version);
        CollectionAssert.AreEqual(bound.Slides.Select(static slide => ElementRef.Of(slide)).ToArray(), result.Created.ToArray());
        Assert.AreEqual(2, JsonElement.Parse(result.Report!).GetProperty("createdSlides").GetInt32());

        using Presentation typed = Deck();
        _ = typed.Bind(JsonElement.Parse(s_data), new BindOptions { InPlace = true });
        CollectionAssert.AreEqual(BindingDecks.Save(typed), BindingDecks.Save(bound));

        string Keep(Presentation deck)
        {
            kept = deck;
            return "new";
        }
    }

    [TestMethod]
    public void ANewDeckThatCannotBeMade_IsAnError()
    {
        using Presentation template = Deck();
        long version = template.Version;

        NewDeckResult closed = Run(new BindTemplateOperation { Data = JsonElement.Parse("{}") }, "other");
        NewDeckResult missing = Run(new BindTemplateOperation { Data = JsonElement.Parse("{}"), Unresolved = UnresolvedPolicy.Error });
        NewDeckResult broken = Run(new BindTemplateOperation { Data = JsonElement.Parse("""{ "a": "\ud800" }""") });
        NewDeckResult limit = Run(new BindTemplateOperation { Data = JsonElement.Parse(s_data) }, options: new BindOptions { Limits = new EnhancementLimits { MaxGeneratedSlides = 1 } });
        NewDeckResult raised = Run(new BindTemplateOperation { Data = JsonElement.Parse(s_data), MaxGeneratedSlides = 2 }, options: new BindOptions { Limits = new EnhancementLimits { MaxGeneratedSlides = 1 } });

        Assert.AreEqual("PSA4010 /template", closed.ErrorCode + " " + closed.JsonPointer);
        Assert.AreEqual("PSA4003 /data", missing.ErrorCode + " " + missing.JsonPointer);
        Assert.AreEqual("PSA4003 /data", broken.ErrorCode + " " + broken.JsonPointer);
        Assert.IsGreaterThan(3, JsonElement.Parse(missing.Report!).GetProperty("errors").GetArrayLength());
        Assert.AreEqual("PSA4002", limit.ErrorCode);
        Assert.AreEqual("/maxGeneratedSlides", raised.JsonPointer);
        Assert.AreEqual(version, template.Version);

        NewDeckResult Run(BindTemplateOperation operation, string handle = "t", BindOptions? options = null)
        {
            return BindTemplateOperation.RunAsNewDeck(handle, operation, name => name == "t" ? template : null, static _ => throw new AssertFailedException("Nothing was made."), options);
        }
    }

    [TestMethod]
    [Requirement("FR-SEC-008")]
    [DataRow(false)]
    [DataRow(true)]
    public void ATemplateWithAPassword_GivesADeckWithTheSamePassword(bool asNewDeck)
    {
        using Presentation template = Deck();
        using var password = SecretValue.FromChars("bind-test");
        template.Security.SetPassword(password, new EncryptionSettings { SpinCount = 10_000 });
        long version = template.Version;
        Presentation? kept = null;
        if (asNewDeck)
        {
            NewDeckResult result = BindTemplateOperation.RunAsNewDeck("t", new BindTemplateOperation { Data = JsonElement.Parse(s_data) }, _ => template, Keep);
            Assert.AreEqual("new", result.Deck, result.ErrorMessage);
        }
        else
        {
            kept = template.Bind(JsonElement.Parse(s_data)).Presentation;
        }

        using Presentation bound = kept!;
        Assert.AreNotSame(template, bound);
        Assert.IsTrue(bound.Security.HasPassword);
        Assert.AreEqual(template.Security.Encryption, bound.Security.Encryption);
        Assert.IsTrue(template.Security.HasPassword);
        Assert.AreEqual(version, template.Version);

        byte[] file = BindingDecks.Save(bound);
        CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, file[..4]);
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(file));
        using var read = Presentation.Load(file, new LoadOptions { Password = password });
        Assert.HasCount(bound.Slides.Count, read.Slides);

        string Keep(Presentation deck)
        {
            kept = deck;
            return "new";
        }
    }
}
