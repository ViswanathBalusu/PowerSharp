// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Agent.Scenarios;

/// <summary>The starting decks that code makes, for states that neither an outline nor an operation can bring about, such as a damaged link.</summary>
internal static class ScenarioDecks
{
    // A lossy image of 33 x 41 pixels.
    private const string SmallWebP =
        "UklGRgoBAABXRUJQVlA4IP4AAACQBwCdASohACkAP5nI22a5MSwI4oDwDMJbACsMoRzD7z5m4UB8vEdjHcFXJgLfx1QMGepFwmGMbOMUvMCJmtwTxd9gAA/ujb1IRThuqY" +
        "JHDKB8MAN8tDKdmR54sOvq3KESnBtpgLiHGtWcEAbk8At1AyB80ZaUA4FdwSkZbG5T1XqQSKI0AcbdxNqSPdfUNgFYHuneB5nO1faNpuVqewJd7yz8fzLN6UkGdxk/TvqA" +
        "wRWrFn9nkttTMaeWaFPtLGr/4dkYA6KPz9FkcHllvl/j96d/XM3AWQFUtQqwBcrQzvjgALsCJxI37XgC7Dry4nmiGZhTEILpiEkEAA==";

    // What is changed in a saved part, for damage that the model does not let anybody do.
    private static readonly Dictionary<string, (string Part, Func<byte[], byte[]> Change)[]> s_damage = new(StringComparer.Ordinal)
    {
        ["damaged"] =
        [
            ("ppt/slides/slide1.xml", static part => Replace(part, "<a:stCxn id=\"3\"", "<a:stCxn id=\"999\"")),
            ("ppt/slides/slide1.xml", static part => Replace(part, "spid=\"5\"", "spid=\"99\"")),
        ],

        // The embedding permission of the header of an embedded font: 2 is restricted.
        ["restricted-font"] = [("ppt/fonts/font1.fntdata", static part => [.. part[..32], 2, 0, .. part[34..]])],
    };

    private static readonly Dictionary<string, Action<Presentation>> s_decks = new(StringComparer.Ordinal)
    {
        // A connector and an effect whose shapes are gone, as other programs leave them.
        ["damaged"] = static deck =>
        {
            const string Ops = """
                { "ops": [
                  { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "First" } },
                  { "op": "addShape", "parent": "slide:256", "kind": "autoShape", "preset": "rect", "bounds": { "x": "1in", "y": "2in", "width": "2in", "height": "1in" }, "text": "From", "as": "from" },
                  { "op": "addShape", "parent": "slide:256", "kind": "connector", "start": { "shape": "$from", "site": 3 }, "end": { "x": "6in", "y": "2.5in" } },
                  { "op": "addShape", "parent": "slide:256", "kind": "autoShape", "preset": "rect", "bounds": { "x": "1in", "y": "4in", "width": "2in", "height": "1in" }, "text": "Next" },
                  { "op": "setAnimation", "target": "slide:256/shape:5", "effect": "fade", "class": "entrance", "trigger": "onClick" }
                ] }
                """;
            Apply(deck, Ops);
        },

        // An attached file without a picture, which addOleObject always makes.
        ["ole-without-preview"] = static deck =>
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            OleObjectFrame frame = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1, 2, 3 }, "notes.txt"), Box(1, 2));
            frame.Preview = null;
            frame.DisplayAsIcon = false;
        },

        // An embedded font that does not allow embedding, which embedFont refuses.
        ["restricted-font"] = static deck =>
        {
            _ = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            Apply(deck, "{ \"ops\": [ { \"op\": \"embedFont\", \"data\": \"data:font/ttf;base64," + Convert.ToBase64String(ScenarioFonts.Create("Contoso Sans")) + "\" } ] }");
        },

        // A picture of 900 by 900 pixels that no format makes small, shown in one inch, and a whole font of which three characters are used.
        ["heavy"] = static deck =>
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            _ = slide.Shapes.Shapes.AddPicture(deck.Images.Add(ScenarioImages.Noise(900)).Reference, new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(1), Length.FromInches(1)));
            AutoShape text = slide.Shapes.Shapes.AddTextBox(Box(4, 2), "abc");
            Apply(deck, "{ \"ops\": [ { \"op\": \"formatText\", \"target\": \"" + ElementRef.Of(text) + "/text\", \"format\": { \"font\": \"Contoso Sans\" } }, "
                + "{ \"op\": \"embedFont\", \"scope\": \"allCharacters\", \"data\": \"data:font/ttf;base64," + Convert.ToBase64String(ScenarioFonts.Create("Contoso Sans")) + "\" } ] }");
        },

        // A second master without slides that is not marked to be kept.
        ["spare-master"] = static deck =>
        {
            _ = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            deck.Masters.AddClone(deck.Masters[0]).Preserve = false;
        },

        // A table with the ID of a style that neither the file nor PowerPoint has.
        ["unknown-table-style"] = static deck =>
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            slide.Shapes.Shapes.AddTable(2, 2, Box(1, 2)).Style = new TableStyleIdReference(new Guid(1, 2, 3, [4, 5, 6, 7, 8, 9, 10, 11]));
        },

        // A WebP image, which addPicture would write as PNG.
        ["webp-picture"] = static deck =>
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            _ = slide.Shapes.Shapes.AddPicture(deck.Images.Add(Convert.FromBase64String(SmallWebP)).Reference, Box(1, 2));
        },

        // A branch style in a layout that has no branches.
        ["stray-branch-style"] = static deck =>
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            var options = new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("Plan"), new SmartArtNodeSpec("Build")] };
            slide.Shapes.Shapes.AddSmartArt(Box(1, 2), SmartArtLayout.BasicProcess, options).Diagram.Nodes[0].SetBranchStyle(OrgChartBranchStyle.BothHanging);
        },

        // Two slides on masters of different colors and fonts, as after pasting from another deck.
        ["two-themes"] = static deck =>
        {
            SlideMaster second = deck.Masters.AddClone(deck.Masters[0]);
            second.Theme.Colors[ThemeColorSlot.Accent1] = ColorSpec.FromSrgb(1, 2, 3);
            second.Theme.Fonts.Minor.Latin = new ThemeFont("Arial");
            _ = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            _ = deck.Slides.Add(second.Layouts[5]);
            _ = deck.Slides.Add(deck.Masters[0].Layouts[5]);
        },

        // A signature of a certificate that nobody trusts. No operation makes one without the certificates of a host.
        ["signed"] = static deck =>
        {
            _ = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            deck.Security.Signatures.Add(new SignatureRequest(TestCertificate()));
        },

        // A macro that starts on its own, an attached program, an object that is linked without encryption and two links that deceive.
        ["active-content"] = static deck =>
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[5]);
            deck.EnsureVbaProject().Modules.AddStandardModule("Start").SourceCode = "Sub Auto_Open()\r\nEnd Sub";
            _ = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 0x4D, 0x5A, 0, 0 }, "setup.exe"), Box(1, 2));
            _ = slide.Shapes.Shapes.AddOleObject(new Uri("http://example.com/data.xlsx"), "Excel.Sheet.12", Box(4, 2));
            slide.Shapes.Shapes.AddTextBox(Box(1, 4), "Run").ClickAction = Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true);
            AutoShape text = slide.Shapes.Shapes.AddTextBox(Box(4, 4), "www.example.com");
            ((Run)text.TextBody!.Paragraphs[0].Items[0]).Properties.ClickHyperlink = Hyperlink.ToUrl("https://evil.test/");
        },
    };

    /// <summary>Makes a deck.</summary>
    /// <param name="name">Its name in <c>start.deck</c>.</param>
    /// <param name="options">The options of the presentation.</param>
    /// <returns>The file of the deck.</returns>
    /// <exception cref="ScenarioFormatException">There is no such deck.</exception>
    internal static byte[] Create(string name, CreateOptions options)
    {
        if (!s_decks.TryGetValue(name, out Action<Presentation>? fill))
        {
            throw new ScenarioFormatException("/start/deck", "There is no deck '" + name + "'; ScenarioDecks has " + string.Join(", ", s_decks.Keys) + ".");
        }

        using var deck = Presentation.Create(options);
        fill(deck);
        byte[] file = Save(deck);
        return s_damage.TryGetValue(name, out (string Part, Func<byte[], byte[]> Change)[]? edits) ? Damage(file, edits) : file;
    }

    internal static byte[] Save(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, deck.VbaProject is null ? DocumentFormat.Pptx : DocumentFormat.Pptm, new SaveOptions { Layout = ScenarioFonts.Layout });
        return stream.ToArray();
    }

    private static void Apply(Presentation deck, string request)
    {
        ApplyRequest read = RequestReader.Read(request, OperationRegistry.Core).Request!;
        ApplyResult made = new OperationEngine(OperationRegistry.Core).Apply(deck, read.Operations, read.Options with { Layout = ScenarioFonts.Layout });
        if (!made.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", made.Errors));
        }
    }

    private static X509Certificate2 TestCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new CertificateRequest("CN=Scenario", key, HashAlgorithmName.SHA256).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
    }

    private static Rect2D Box(double x, double y)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(2), Length.FromInches(1));
    }

    private static byte[] Damage(byte[] file, (string Part, Func<byte[], byte[]> Change)[] edits)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach ((string part, Func<byte[], byte[]> change) in edits)
            {
                using Stream entry = zip.GetEntry(part)!.Open();
                using var before = new MemoryStream();
                entry.CopyTo(before);
                entry.SetLength(0);
                entry.Write(change(before.ToArray()));
            }
        }

        return stream.ToArray();
    }

    private static byte[] Replace(byte[] part, string from, string to)
    {
        string text = Encoding.UTF8.GetString(part);
        return text.Contains(from, StringComparison.Ordinal)
            ? Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal))
            : throw new InvalidOperationException("The part has no " + from + ": " + text);
    }
}
