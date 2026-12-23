// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Localization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Localization;

/// <summary>The entry of the child processes of <see cref="CultureMatrixTests"/>; without a job it does nothing.</summary>
[TestClass]
public sealed class CultureMatrixChildTests
{
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Child_HashesTheOutputsUnderItsCultures()
    {
        if (Environment.GetEnvironmentVariable(CultureMatrixTests.JobVariable) is { Length: > 0 } job)
        {
            CultureMatrixTests.RunJob(job);
        }
    }
}

/// <summary>
/// The culture matrix (T35.14.01, NFR-NFR-230, TR-NFR-005): the localization corpus is saved, exported as XLIFF and described under en-US,
/// de-DE, tr-TR, ar-SA, ja-JP and th-TH with the culture data of the machine, and once with invariant globalization; every output hash must
/// be the same. Test projects run with invariant globalization and the mode is fixed at startup, so each mode is a child process of this
/// assembly with its own runtime configuration.
/// </summary>
/// <remarks>
/// The localization corpus is a deck built here with text of several scripts, plus the team-authored PPTX decks of the corpus that are
/// cached. The view shows the present value of date and time fields, some with seconds, so every deck is loaded with the same standing clock:
/// the runs of the cultures follow each other, and only the culture may differ between them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-NFR-230")]
[Requirement("TR-NFR-005")]
public sealed class CultureMatrixTests
{
    internal const string JobVariable = "POWERSHARP_CULTURE_JOB";

    private const string InvariantSwitch = "System.Globalization.Invariant";

    private static readonly string[] s_cultures = ["en-US", "de-DE", "tr-TR", "ar-SA", "ja-JP", "th-TH"];

    private static readonly (string Language, string Text)[] s_texts =
    [
        ("en-US", "Revenue 1,234,567.89 on 3/4/2026"),
        ("de-DE", "Straße, Übergrößen: 1.234,56"),
        ("tr-TR", "İstanbul'da ışık: i I ı İ"),
        ("ar-SA", "العربية ١٢٣ (ABC)"),
        ("ja-JP", "日本語の題名ﾃｽﾄ\U00020BB7"),
        ("th-TH", "ภาษาไทย ๒๕๖๙"),
        ("en-US", "e\u0301 \U0001F469\u200D\U0001F4BB"),
    ];

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void LocalizationCorpus_GivesTheSameHashesUnderEveryCultureAndGlobalizationMode()
    {
        DirectoryInfo work = Directory.CreateTempSubdirectory("powersharp-cultures-");
        try
        {
            string[] reference = RunInChild(work.FullName, invariant: true);
            string[] cultured = RunInChild(work.FullName, invariant: false);

            // Lines are "culture|deck|output|hash"; the invariant run has the one culture "".
            Dictionary<string, string> expected = reference.ToDictionary(Key, Hash, StringComparer.Ordinal);
            Assert.IsTrue(expected.Count >= 3, "The invariant run produced too few outputs.");
            Assert.AreEqual(expected.Count * s_cultures.Length, cultured.Length);
            string[] differences = [.. cultured.Where(line => expected[Key(line)] != Hash(line))];
            Assert.AreEqual(0, differences.Length, "Outputs that differ from invariant globalization:\n" + string.Join('\n', differences));
        }
        finally
        {
            work.Delete(recursive: true);
        }

        static string Key(string line)
        {
            return line[(line.IndexOf('|', StringComparison.Ordinal) + 1)..line.LastIndexOf('|')];
        }

        static string Hash(string line)
        {
            return line[(line.LastIndexOf('|') + 1)..];
        }
    }

    /// <summary>Does the job of a child: hashes every output under every culture of its mode and writes the lines to the job file.</summary>
    internal static void RunJob(string jobFile)
    {
        bool invariant = AppContext.TryGetSwitch(InvariantSwitch, out bool value) && value;
        CultureInfo[] cultures = invariant
            ? [CultureInfo.InvariantCulture]
            : [.. s_cultures.Select(static name => CultureInfo.GetCultureInfo(name))];
        if (!invariant)
        {
            // Without real culture data the run would prove nothing.
            Assert.AreEqual("İ", CultureInfo.GetCultureInfo("tr-TR").TextInfo.ToUpper("i"), "The child has no Turkish casing rules.");
        }

        var lines = new List<string>();
        foreach (CultureInfo culture in cultures)
        {
            CultureInfo.DefaultThreadCurrentCulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            // The decks are built under the culture too: authoring must not depend on it either.
            foreach ((string deck, byte[] data) in Decks())
            {
                foreach ((string output, byte[] bytes) in Outputs(data))
                {
                    lines.Add(string.Join('|', culture.Name, deck, output, Convert.ToHexString(SHA256.HashData(bytes))));
                }
            }
        }

        File.WriteAllLines(jobFile, lines);
    }

    private static IEnumerable<(string Name, byte[] Data)> Decks()
    {
        yield return ("multilingual", Multilingual());
        foreach (PowerSharp.Testing.Corpus.CorpusFile file in CorpusApi.Query("format:pptx and not malformed and not hostile and not encrypted")
            .Where(static f => f.IsCached && f.Id.StartsWith("team-authored/", StringComparison.Ordinal)))
        {
            yield return (file.Id, file.ReadAllBytes());
        }
    }

    private static byte[] Multilingual()
    {
        using Presentation presentation = Load(MinimalPptx.Transitional());
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        for (int i = 0; i < s_texts.Length; i++)
        {
            var bounds = new Rect2D(new Length(457_200), new Length(457_200 + (i * 600_000L)), new Length(8_000_000), new Length(500_000));
            AutoShape box = shapes.AddTextBox(bounds);
            box.Name = "Text " + s_texts[i].Language;
            _ = box.TextBody!.Paragraphs[0].AppendRun(s_texts[i].Text, new RunProperties { Language = s_texts[i].Language });
        }

        return Save(presentation);
    }

    private static IEnumerable<(string Name, byte[] Data)> Outputs(byte[] data)
    {
        using Presentation presentation = Load(data);
        yield return ("pptx", Save(presentation));

        using var xliff = new MemoryStream();
        presentation.ExportXliff(xliff, XliffOptions.Default with { SourceLanguage = "en-US", TargetLanguage = "tr-TR" });
        yield return ("xliff", xliff.ToArray());

        yield return ("deckview", Encoding.UTF8.GetBytes(presentation.Describe().ToJson()));
    }

    private static Presentation Load(byte[] data)
    {
        return Presentation.Load(new MemoryStream(data, writable: false), new LoadOptions { Format = DocumentFormat.Pptx, TimeProvider = new TestClock() });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    // Runs CultureMatrixChildTests of this assembly with the given globalization mode and returns the lines it wrote.
    private static string[] RunInChild(string work, bool invariant)
    {
        string assembly = typeof(CultureMatrixTests).Assembly.Location;
        string name = Path.ChangeExtension(assembly, null);
        JsonNode configuration = JsonNode.Parse(File.ReadAllText(name + ".runtimeconfig.json"))!;
        JsonObject options = configuration["runtimeOptions"]!.AsObject();
        options["configProperties"] ??= new JsonObject();
        options["configProperties"]![InvariantSwitch] = invariant;

        string mode = invariant ? "invariant" : "cultures";
        string runtimeConfiguration = Path.Combine(work, mode + ".runtimeconfig.json");
        File.WriteAllText(runtimeConfiguration, configuration.ToJsonString());
        string job = Path.Combine(work, mode + ".txt");

        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = work,
        };
        foreach (string argument in new[]
        {
            "exec", "--runtimeconfig", runtimeConfiguration, "--depsfile", name + ".deps.json", assembly,
            "--filter", "FullyQualifiedName~CultureMatrixChildTests", "--results-directory", Path.Combine(work, mode),
        })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment[JobVariable] = job;
        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> error = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeSpan.FromMinutes(5)))
        {
            child.Kill(entireProcessTree: true);
            Assert.Fail("The child process of the " + mode + " run did not end.");
        }

        Assert.AreEqual(0, child.ExitCode, output.Result + error.Result);
        return File.ReadAllLines(job);
    }
}
