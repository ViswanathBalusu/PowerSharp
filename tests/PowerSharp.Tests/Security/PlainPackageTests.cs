// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Builder;
using PowerSharp.DeckAsCode;
using PowerSharp.Diffing;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Privacy;
using PowerSharp.RichText;
using PowerSharp.Sanitization;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Security;
using PowerSharp.Tests.DeckMerge;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security;

/// <summary>What the library writes to memory for itself has no encryption, and what it gives to the caller is as protected as the deck was (FR-SEC-060, FR-ODP-349).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-058")]
[Requirement("FR-SEC-060")]
[Requirement("FR-ODP-349")]
public sealed class PlainPackageTests
{
    private const string Address = "somebody@example.com";

    private static Presentation Open(DeckProtection protection, Action<Presentation>? change = null)
    {
        using Presentation start = MergeDecks.Start();
        Presentation deck = ProtectedDecks.Open(start, protection);
        change?.Invoke(deck);
        return deck;
    }

    private static string TextOf(Presentation deck)
    {
        return string.Join('|', deck.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<AutoShape>().Select(static shape => shape.TextBody?.GetPlainText()));
    }

    private static void SetEnd(Presentation deck, string text)
    {
        deck.Slides[^1].Shapes.Descendants().OfType<AutoShape>().First().TextBody!.SetText(text);
    }

    [TestMethod]
    [DataRow(DeckProtection.Password)]
    [DataRow(DeckProtection.OpenPgp)]
    public void Merge_TakesBothSides_AndTheResultIsAsProtectedAsOurs(DeckProtection protection)
    {
        using Presentation start = Open(protection);
        using Presentation ours = Open(protection, static deck => deck.Properties.Core.Title = "Ours");
        using Presentation theirs = Open(protection, static deck => SetEnd(deck, "Theirs"));

        MergeResult result = Presentation.Merge(start, ours, theirs, new PowerSharp.Diffing.MergeOptions { Policy = MergePolicy.PreferOurs });
        using Presentation merged = result.Merged!;

        Assert.AreEqual("Ours", merged.Properties.Core.Title);
        Assert.Contains("Theirs", TextOf(merged));
        Assert.IsTrue(ProtectedDecks.IsProtected(merged, protection));
        Assert.IsTrue(ProtectedDecks.IsProtected(ours, protection));
        Assert.AreEqual(ours.Security.Encryption, merged.Security.Encryption);
    }

    [TestMethod]
    public void Merge_OfAPlainDeckWithAProtectedOne_StaysPlain()
    {
        using Presentation start = MergeDecks.Start();
        using Presentation ours = MergeDecks.Copy(start);
        using Presentation theirs = ProtectedDecks.Open(start, DeckProtection.Password);

        using Presentation merged = Presentation.Merge(start, ours, theirs).Merged!;

        Assert.IsFalse(merged.Security.HasPassword);
    }

    [TestMethod]
    [DataRow(DeckProtection.Password)]
    [DataRow(DeckProtection.OpenPgp)]
    public void DeckAsCode_GivesTheText(DeckProtection protection)
    {
        using Presentation deck = Open(protection);

        string json = DeckAsCodeExporter.ToSingleFile(deck, SingleFileMedia.Inline).Json;

        Assert.Contains("The end", json);
        Assert.IsTrue(ProtectedDecks.IsProtected(deck, protection), "The deck keeps its protection.");
    }

    [TestMethod]
    [DataRow(DeckProtection.Password)]
    [DataRow(DeckProtection.OpenPgp)]
    public void Template_GivesItsLayouts_AndItsProtection(DeckProtection protection)
    {
        using Presentation template = Open(protection, static deck => deck.Masters[0].Layouts[0].Name = "House style");
        var outline = new DeckOutline { Slides = [new OutlineSlide { Title = "a", Body = "b" }] };

        using Presentation built = DeckBuilder.Build(outline, new BuildOptions { Template = template }).Presentation!;

        Assert.IsTrue(built.Masters[0].Layouts.Any(static layout => layout.Name == "House style"));
        Assert.IsTrue(ProtectedDecks.IsProtected(built, protection));
        Assert.IsTrue(ProtectedDecks.IsProtected(template, protection));
        built.Security.RemovePassword();
        using Presentation plain = MergeDecks.Copy(built);
        Assert.HasCount(1, plain.Slides);
    }

    [TestMethod]
    [DataRow(DeckProtection.Password)]
    [DataRow(DeckProtection.OpenPgp)]
    public void Redaction_SearchesTheContent_NotTheContainer(DeckProtection protection)
    {
        using Presentation deck = Open(protection, static deck => SetEnd(deck, Address));

        PiiReport found = Redactor.Redact(deck);

        Assert.IsTrue(found.IsVerified, string.Join("; ", found.NotCovered.Select(static place => place.Reason)));
        Assert.DoesNotContain(Address, TextOf(deck));
        Assert.IsTrue(ProtectedDecks.IsProtected(deck, protection));
    }

    [TestMethod]
    [DataRow(DeckProtection.Password)]
    [DataRow(DeckProtection.OpenPgp)]
    public void Sanitizing_ChecksTheContent_NotTheContainer(DeckProtection protection)
    {
        using Presentation deck = Open(protection, static deck => deck.Properties.Core.Creator = "Somebody");

        _ = deck.Sanitize(new SanitizeOptions { Categories = [SanitizeCategory.PersonalDocumentProperties] });

        Assert.AreNotEqual("Somebody", deck.Properties.Core.Creator);
        Assert.IsTrue(ProtectedDecks.IsProtected(deck, protection));
    }

    // A merge read the files that a save writes, and that save would have made the signature.
    [TestMethod]
    [Requirement("FR-SEC-140")]
    public void SignatureOfTheNextSave_IsNotForAFileInMemory()
    {
        using Presentation deck = MergeDecks.Start();
        deck.Security.Signatures.Add(new SignatureRequest(RsaCertificate));

        _ = DeckAsCodeExporter.ToSingleFile(deck, SingleFileMedia.Inline);
        using Presentation merged = Presentation.Merge(deck, deck, deck).Merged!;

        Assert.HasCount(1, deck.Security.Signatures.Queued);
        Assert.IsEmpty(merged.Security.Signatures);
        using Presentation signed = MergeDecks.Copy(deck);
        Assert.DoesNotContain(SignatureProblemKind.SignatureValueInvalid, signed.Security.Signatures.Single().Problems.Select(static problem => problem.Kind));
    }

    [TestMethod]
    [DataRow(DeckProtection.Password)]
    [DataRow(DeckProtection.OpenPgp)]
    public void PlainPackage_ChangesNothing_AndIsReadWithoutAKey(DeckProtection protection)
    {
        using Presentation deck = Open(protection);
        long version = deck.Version;
        using var stream = new MemoryStream();

        deck.WritePlainPackage(stream, DocumentFormat.Pptx);

        using var copy = Presentation.Load(stream.ToArray());
        Assert.AreEqual(TextOf(deck), TextOf(copy));
        Assert.IsNull(copy.Security.Encryption);
        copy.Security.TakeProtectionOf(deck.ExistingSecurity);
        Assert.IsTrue(ProtectedDecks.IsProtected(copy, protection));
        Assert.AreEqual(version, deck.Version);
        Assert.IsTrue(ProtectedDecks.IsProtected(deck, protection));
    }
}
