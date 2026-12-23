// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Lint.Shapes;

namespace PowerSharp.Tests.Agent.Lint.FontRules;

/// <summary>PSL1203, PSL1204 and PSL1207 (T12.20.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-456")]
public sealed class CoreFontRuleTests
{
    [TestMethod]
    [DataRow(0x0000, false, null)]
    [DataRow(0x0002, false, "restricted")]
    [DataRow(0x0004, false, null)]
    [DataRow(0x0008, false, null)]
    [DataRow(0x0200, false, "bitmapOnly")]
    [DataRow(0x0208, false, "bitmapOnly")]
    [DataRow(0x0002, true, "restricted")]
    [DataRow(0x0100, true, null)]
    [DataRow(0x0200, true, "bitmapOnly")]
    public void EmbeddedFont_IsJudgedByItsPermissions(int rights, bool sfnt, string? expected)
    {
        using var deck = new ShapeLintDeck();
        Embed(deck, "Lato", sfnt ? Sfnt((ushort)rights) : Eot((ushort)rights));

        LintFinding[] findings = deck.Findings("PSL1203");

        Assert.HasCount(expected is null ? 0 : 1, findings);
        if (expected is not null)
        {
            Assert.AreEqual((ElementRef.Deck, DiagnosticSeverity.Warning), (findings[0].Ref, findings[0].Severity));
            StringAssert.Contains(findings[0].Message, "The permission of Lato is " + expected + ".");
            Assert.AreEqual("Lato", ((RemoveEmbeddedFontOperation)deck.FixAndRecheck("PSL1203").SuggestedOps.Single()).Typeface);
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(20)]
    [DataRow(30)]
    public void FontDataThatIsCut_IsNotJudged(int length)
    {
        using var deck = new ShapeLintDeck();
        Embed(deck, "Lato", Sfnt(2)[..length]);

        Assert.IsEmpty(deck.Findings("PSL1203"));
    }

    [TestMethod]
    public void MoreThanThreeFonts_AreReplacedByTheMostUsed()
    {
        using var deck = new ShapeLintDeck();
        Text(deck, "A", 40);
        Text(deck, "B", 30);
        Text(deck, "C", 20);
        Assert.IsEmpty(deck.Findings("PSL1204"), "Three are allowed.");
        Text(deck, "D", 10);
        Text(deck, "E", 5);

        LintFinding finding = deck.FixAndRecheck("PSL1204");

        StringAssert.Contains(finding.Message, "The slides use 5 typefaces: A, B, C, D, E.");
        CollectionAssert.AreEqual(new[] { ("D", "A"), ("E", "A") }, finding.SuggestedOps.Cast<ReplaceFontOperation>().Select(static fix => (fix.From, fix.To)).ToArray());
    }

    [TestMethod]
    public void UsedFontThatIsNotEmbedded_IsReportedOnlyWhenFontsAreEmbedded()
    {
        using var deck = new ShapeLintDeck();
        Text(deck, "Lato", 4);
        Text(deck, "Roboto", 7);
        Embed(deck, "lato", Eot(0));
        deck.Presentation.Fonts.EmbedTrueTypeFonts = false;
        Assert.IsEmpty(deck.Findings("PSL1207"));

        deck.Presentation.Fonts.EmbedTrueTypeFonts = true;
        LintFinding finding = deck.Findings("PSL1207").Single();

        Assert.AreEqual((ElementRef.Deck, DiagnosticSeverity.Info), (finding.Ref, finding.Severity));
        StringAssert.Contains(finding.Message, "Roboto draws 7 characters and is not embedded.");
        Assert.AreEqual("Roboto", ((EmbedFontOperation)finding.SuggestedOps.Single()).Typeface);
    }

    private static void Text(ShapeLintDeck deck, string font, int characters)
    {
        TextBody body = deck.Rectangle(10, 10, text: new string('x', characters)).TextBody!;
        body.Paragraphs[0].Items.OfType<Run>().Single().Properties.Latin = new TextFont(font);
    }

    private static void Embed(ShapeLintDeck deck, string font, byte[] data)
    {
        IBlobSource blob = deck.Presentation.Blobs.Get(deck.Presentation.Blobs.Add(data));
        deck.Presentation.Fonts.AttachEmbeddedFont(new EmbeddedFont(new TextFont(font), blob));
    }

    // The fixed part of an EOT header: fsType is at byte 32, the magic number 0x504C at byte 34.
    private static byte[] Eot(ushort rights)
    {
        byte[] data = new byte[120];
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(32), rights);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(34), 0x504C);
        return data;
    }

    // A directory with one table, OS/2 at byte 40, whose fsType is at byte 8.
    private static byte[] Sfnt(ushort rights)
    {
        byte[] data = new byte[60];
        BinaryPrimitives.WriteUInt32BigEndian(data, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), 1);
        _ = Encoding.ASCII.GetBytes("OS/2", data.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), 40);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(24), 20);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(48), rights);
        return data;
    }
}
