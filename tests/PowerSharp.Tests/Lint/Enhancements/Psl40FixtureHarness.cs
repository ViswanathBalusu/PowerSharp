// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Disclosure;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Brand.Fixtures;
using PowerSharp.Tests.Disclosure;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Lint.Enhancements;

/// <summary>
/// The generated decks of the enhancement rules PSL4001 to PSL4099 (T40.36.04): for each a deck that is reported and one that is not. A rule registers its fixture with a line in <see cref="All"/>;
/// <see cref="Psl40FixtureTests"/> fails for a rule without one. The tests of each rule have the cases in between.
/// </summary>
internal static class Psl40FixtureHarness
{
    /// <summary>Gets the fixtures.</summary>
    public static IReadOnlyList<LintFixture> All { get; } =
    [
        Brand("PSL4001", new BrandKit(["Aptos"], [], Length.Zero, Length.Zero, [], []), static slide => Run(Box(slide)).Properties.Latin = new TextFont("Comic Sans MS"), static slide => Run(Box(slide)).Properties.Latin = new TextFont("Aptos")),
        Brand("PSL4002", new BrandKit([], [ColorSpec.FromSrgb(255, 0, 0)], Length.Zero, Length.Zero, [], []), static slide => Fill(slide, 0, 255, 0), static slide => Fill(slide, 255, 0, 0)),

        // Which picture is the logo and where it goes is for a person to do.
        Brand("PSL4003", new BrandKit([], [], Length.Zero, Length.Zero, [BrandDeckBuilder.Logo()], []), static _ => { }, static slide => slide.Shapes.Shapes.Add(BrandDeckBuilder.Picture(slide.Presentation!, BrandDeckBuilder.Points(610, 10, 40, 20)))) with { SuggestsFix = false },
        Brand("PSL4004", new BrandKit([], [], Length.Zero, Length.FromPoints(10), [], []), static slide => Place(slide, 101), static slide => Place(slide, 100)),
        Brand("PSL4005", new BrandKit([], [], Length.Zero, Length.Zero, [], [new TitleRule(LayoutName(), BrandDeckBuilder.Points(50, 40, 600, 80))]), static slide => PlaceTitle(slide, 610), static slide => PlaceTitle(slide, 600)),
        Sanitized("PSL4011", static deck => Text(deck, "The results of the\u000bfirst quarter"), static deck => Text(deck, "The results of the first quarter")),
        new() { RuleId = "PSL4020", Positive = ProvenanceDecks.Generated, Negative = Disclosed, Options = new LintOptions { AiDisclosure = AiDisclosurePolicy.VisibleText }, SuggestsFix = true },
        Sanitized("PSL4030", static deck => Macro(deck, "Auto_Open"), static deck => Macro(deck, "Work")),
        new() { RuleId = "PSL4031", Positive = static () => ScanDecks.WithFile([0x4D, 0x5A, 0, 0], "a.bin"), Negative = static () => ScanDecks.WithFile("text"u8.ToArray(), "a.txt"), SuggestsFix = true },
        Sanitized("PSL4032", static deck => LinkedObject(deck, "http://example.com/a.xlsx"), static deck => LinkedObject(deck, "https://example.com/a.xlsx")),
        new() { RuleId = "PSL4033", Positive = static () => ScanDecks.WithLink("Click", "javascript:alert(1)"), Negative = static () => ScanDecks.WithLink("Click", "https://example.com/"), SuggestsFix = true },
        new() { RuleId = "PSL4034", Positive = static () => ScanDecks.WithLink("www.example.com", "https://evil.test/"), Negative = static () => ScanDecks.WithLink("www.example.com", "https://example.com/a"), SuggestsFix = true },
        Sanitized("PSL4040", static deck => Text(deck, "Old").IsHidden = true, static deck => Text(deck, "Shown")),
        Sanitized("PSL4041", static deck => deck.Slides[0].Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(-400, 50, 200, 50), "Old"), static deck => Text(deck, "Shown")),
        Sanitized("PSL4042", static deck => deck.Properties.Core.Creator = "Somebody", static deck => deck.Properties.Core.Title = "Plan"),
        Sanitized("PSL4043", static deck => deck.Slides[0].Comments.Add(deck.CommentAuthors.Add("Reviewer", "R"), "Check"), static deck => Text(deck, "Shown")),
        Sanitized("PSL4044", static deck => Text(deck, "Write to someone@example.com"), static deck => Text(deck, "Write to us")),
    ];

    /// <summary>Runs a rule over its decks, applies what it suggests and checks that the finding is gone.</summary>
    /// <param name="fixture">The fixture.</param>
    public static void Verify(LintFixture fixture)
    {
        var kit = LintTestKit.For();
        kit.Verify(fixture);
        if (!fixture.SuggestsFix)
        {
            return;
        }

        // The kit accepts fewer findings. Here none may be left once every suggestion is applied.
        using Presentation deck = fixture.Positive();
        LintOptions options = fixture.Options ?? LintOptions.Default;
        for (int round = 0; Find() is { } finding; round++)
        {
            Assert.IsLessThan(20, round, fixture.RuleId + " still finds: " + finding);
            Assert.IsTrue(kit.Engine.Apply(deck, finding.SuggestedOps, new ApplyOptions(Lint: false)).Succeeded);
        }

        LintFinding? Find()
        {
            return kit.Linter.Lint(deck, options).Findings.FirstOrDefault(finding => finding.RuleId == fixture.RuleId);
        }
    }

    private static LintFixture Brand(string rule, BrandKit kit, Action<Slide> positive, Action<Slide> negative)
    {
        return new LintFixture { RuleId = rule, Positive = () => Made(positive), Negative = () => Made(negative), Options = new LintOptions { BrandKit = kit }, SuggestsFix = true };

        static Presentation Made(Action<Slide> change)
        {
            (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
            change(slide);
            return presentation;
        }
    }

    private static LintFixture Sanitized(string rule, Action<Presentation> positive, Action<Presentation> negative)
    {
        return new LintFixture { RuleId = rule, Positive = () => Made(positive), Negative = () => Made(negative), SuggestsFix = true };

        static Presentation Made(Action<Presentation> change)
        {
            Presentation presentation = ScanDecks.Create();
            change(presentation);
            return presentation;
        }
    }

    private static Presentation Disclosed()
    {
        Presentation deck = ProvenanceDecks.Generated();
        _ = DisclosureStamper.Stamp(deck);
        return deck;
    }

    private static AutoShape Box(Slide slide)
    {
        return slide.Shapes.Shapes.AddTextBox(BrandDeckBuilder.Points(100, 200, 200, 50), "Text");
    }

    private static Run Run(AutoShape shape)
    {
        return (Run)shape.TextBody!.Paragraphs[0].Items[0];
    }

    private static void Fill(Slide slide, byte r, byte g, byte b)
    {
        AutoShape shape = Box(slide);
        shape.Format.Fill = new SolidFill(ColorSpec.FromSrgb(r, g, b));
        Run(shape).Properties.Fill = new SolidFill(ColorSpec.FromSrgb(255, 0, 0));
    }

    private static void Place(Slide slide, long x)
    {
        PlaceTitle(slide, 600);
        BrandDeckBuilder.Place(Box(slide), BrandDeckBuilder.Points(x, 200, 200, 50));
    }

    private static void PlaceTitle(Slide slide, long width)
    {
        BrandDeckBuilder.Place(BrandDeckBuilder.Title(slide), BrandDeckBuilder.Points(50, 40, width, 80));
    }

    private static string LayoutName()
    {
        (Presentation presentation, Slide slide) = BrandDeckBuilder.NewDeck();
        using (presentation)
        {
            return slide.Layout!.Name!;
        }
    }

    private static AutoShape Text(Presentation deck, string text)
    {
        return deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, text);
    }

    private static void Macro(Presentation deck, string name)
    {
        deck.EnsureVbaProject().Modules.AddStandardModule("Start").SourceCode = "Sub " + name + "()\r\nEnd Sub";
    }

    private static void LinkedObject(Presentation deck, string address)
    {
        deck.Slides[0].Shapes.Shapes.Add(new OleObjectFrame(new LinkedOle(new Uri(address), false)) { ProgId = "Excel.Sheet.12" });
    }
}
