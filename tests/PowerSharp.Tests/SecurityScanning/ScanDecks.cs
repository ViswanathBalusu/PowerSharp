// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.SecurityScanning;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>Small decks for the security scan, and one check of them.</summary>
internal static class ScanDecks
{
    public static Rect2D Box => new(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(200), Length.FromPoints(60));

    public static Presentation Create()
    {
        var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[^1]);
        return deck;
    }

    /// <summary>A deck with one text box, whose text is a link.</summary>
    public static Presentation WithLink(string text, string url)
    {
        Presentation deck = Create();
        AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(Box, text);
        ((Run)box.TextBody!.Paragraphs[0].Items[0]).Properties.ClickHyperlink = Hyperlink.ToUrl(url, allowUnsafeScheme: true);
        return deck;
    }

    /// <summary>A deck with one packaged file.</summary>
    public static Presentation WithFile(byte[] data, string fileName)
    {
        Presentation deck = Create();
        _ = deck.Slides[0].Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(data, fileName), Box);
        return deck;
    }

    public static SecurityScanReport Scan(this Presentation deck, SecurityCheck check)
    {
        return deck.ScanSecurity(new ScanOptions { Checks = [check] });
    }

    /// <summary>The rules of a check, one per finding.</summary>
    public static string[] Rules(this Presentation deck, SecurityCheck check)
    {
        return [.. deck.Scan(check).Findings.Select(static finding => finding.RuleId)];
    }

    public static void AssertRules(this Presentation deck, SecurityCheck check, params string[] expected)
    {
        Assert.AreEqual(string.Join(' ', expected), string.Join(' ', deck.Rules(check)));
    }

    public static string Value(this SecurityFinding finding, string name)
    {
        return finding.Values.Single(value => value.Name == name).ToString();
    }
}
