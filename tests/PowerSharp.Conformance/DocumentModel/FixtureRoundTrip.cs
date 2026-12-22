// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// The fixtures of the document model tests and their round trips with the harness of chapter 36: once as loaded, and once after every slide was touched, so that the writers of the
/// slide parts run too.
/// </summary>
internal static class FixtureRoundTrip
{
    private static readonly IRoundTripSubject s_asLoaded = RoundTripSubject.Create("pptx", Load, static (presentation, output) => presentation.Save(output, DocumentFormat.Pptx));

    private static readonly IRoundTripSubject s_touched = RoundTripSubject.Create(
        "pptx",
        Load,
        static (presentation, output) =>
        {
            foreach (Slide slide in presentation.Slides)
            {
                string? name = slide.Name;
                slide.Name = "touched";
                slide.Name = name;
            }

            // The counts of docProps/app.xml would be recomputed for a modified presentation, which is not what this compares.
            presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Statistics = StatisticsPolicy.Preserve });
        });

    public static Presentation Load(Stream input)
    {
        return Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx });
    }

    public static Presentation Load(byte[] package)
    {
        return Load(new MemoryStream(package, writable: false));
    }

    public static byte[] Save(Presentation presentation, SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, options);
        return output.ToArray();
    }

    public static void AssertNoSemanticDiff(string name, byte[] package)
    {
        foreach (IRoundTripSubject subject in new[] { s_asLoaded, s_touched })
        {
            RoundTripFileResult result = new RoundTripHarness(subject).RunFile(name, package);
            Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, name + (subject == s_touched ? " (touched): " : ": ") + result.SkipReason + string.Join("\n", result.Failures));
        }
    }

    /// <summary>The PowerPoint fixtures of a manual tag; the test ends inconclusive when the corpus does not hold them.</summary>
    public static CorpusFile[] PowerPointFixtures(string tag)
    {
        CorpusFile[] files = [.. CorpusApi.Query("format:pptx and " + tag).Where(static f => f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no PowerPoint fixture tagged " + tag + " (not added to the manifests, or corpus fetch has not run).");
        }

        return files;
    }

    public static string Part(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static OpcPart Replace(OpcBuilder builder, string name, string old, string replacement)
    {
        OpcPart part = builder.Parts.Single(candidate => candidate.PartName == name);
        string xml = part.Xml!;
        Assert.IsTrue(xml.Contains(old, StringComparison.Ordinal), name + " has no " + old + ".");
        var changed = new OpcPart(name, part.ContentType, xml.Replace(old, replacement, StringComparison.Ordinal));
        foreach (OpcRelationship relationship in part.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        builder.Parts[builder.Parts.IndexOf(part)] = changed;
        return changed;
    }
}
