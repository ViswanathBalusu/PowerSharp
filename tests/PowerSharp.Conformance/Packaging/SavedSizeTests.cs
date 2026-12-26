// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Conformance.Robustness;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Packaging;

/// <summary>
/// A PPTX file that PowerSharp saves is about as large as the one that PowerPoint saved with the same content (T35.08.05). The budget is <c>savedFiles</c> of <c>eng/size-budgets.json</c>; the
/// decks are those of the corpus whose properties name PowerPoint as the program that wrote them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[TestCategory(TestCategories.Slow)]
[Requirement("NFR-NFR-145")]
public sealed class SavedSizeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SavedDecks_StayWithinTheBudget()
    {
        using var budgets = JsonDocument.Parse(File.ReadAllText(Path.Combine(Corpus.Default.RepositoryRoot, "eng", "size-budgets.json")));
        int maxPercent = budgets.RootElement.GetProperty("savedFiles").GetProperty("maxPercent").GetInt32();
        var problems = new List<string>();
        long before = 0;
        long after = 0;
        int count = 0;
        foreach (CorpusFile file in RobustnessDecks.Valid.Where(static file => file.Format == "pptx"))
        {
            byte[] original = file.ReadAllBytes();
            if (!IsFromPowerPoint(original))
            {
                continue;
            }

            long saved;
            try
            {
                using var deck = Presentation.Load(original, RobustnessDecks.LoadOptionsOf(file));
                using var output = new MemoryStream();
                deck.Save(output, DocumentFormat.Pptx);
                saved = output.Length;
            }
            catch (PowerSharpException)
            {
                // CorpusRobustnessTests counts what does not load.
                continue;
            }

            count++;
            before += original.Length;
            after += saved;
            if (saved * 100 > original.Length * (long)maxPercent)
            {
                problems.Add(FormattableString.Invariant($"{file.Id}: {original.Length} bytes became {saved}, {100.0 * saved / original.Length:F1}%"));
            }
        }

        if (count == 0)
        {
            Assert.Inconclusive("The decks of the corpus are not in the cache; run: " + Corpus.FetchCommand);
        }

        TestContext.WriteLine(FormattableString.Invariant($"{count} decks, {100.0 * after / before:F1}% of the size"));
        Assert.IsEmpty(problems, string.Join('\n', problems));
    }

    private static bool IsFromPowerPoint(byte[] file)
    {
        try
        {
            using var package = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
            if (package.GetEntry("docProps/app.xml") is not { } properties)
            {
                return false;
            }

            using var reader = new StreamReader(properties.Open(), Encoding.UTF8);
            return reader.ReadToEnd().Contains("<Application>Microsoft Office PowerPoint</Application>", StringComparison.Ordinal);
        }
        catch (InvalidDataException)
        {
            // An encrypted deck is no archive.
            return false;
        }
    }
}
