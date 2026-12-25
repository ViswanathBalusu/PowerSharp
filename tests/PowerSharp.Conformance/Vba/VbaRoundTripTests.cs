// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Vba;

/// <summary>
/// Decks with macros (T33.10.03, TR-VBA-002, TR-VBA-004): the project of a deck that nobody edits is written back byte for byte, in PPTM and in PPT, and a save to a format without macros
/// leaves nothing of it. The decks are those of the corpus that have a project, and one that the test makes, because the corpus has none that PowerPoint made yet.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-VBA-002")]
[Requirement("TR-VBA-004")]
public sealed class VbaRoundTripTests
{
    private const string MadeDeck = "made: all that the model can add";

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Files()
    {
        IEnumerable<string> corpus = CorpusApi.Query("not hostile and not malformed").Where(static file => file.IsCached && file.Format is "pptm" or "potm" or "ppsm" or "ppt" or "pps" or "pot" && !file.Tags.Contains("encrypted"))
            .Where(static file =>
            {
                using var presentation = Presentation.Load(file.ReadAllBytes());
                return presentation.VbaProject is not null;
            })
            .Select(static file => file.Id);
        return [MadeDeck, .. corpus];
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void ProjectOfAnUneditedDeck_IsWrittenByteForByteAndDroppedWithoutARest(string id)
    {
        byte[] deck = id == MadeDeck ? Make() : CorpusApi.Default.Get(id).ReadAllBytes();
        using var source = Presentation.Load(deck);
        byte[] project = source.VbaProject!.ToBinary();
        Report(source.VbaProject);

        foreach (DocumentFormat format in new[] { DocumentFormat.Pptm, DocumentFormat.Ppsm, DocumentFormat.Potm, DocumentFormat.Ppt })
        {
            using var again = Presentation.Load(Save(source, format));
            CollectionAssert.AreEqual(project, again.VbaProject!.ToBinary(), format + " changed the project.");
            CollectionAssert.AreEqual(project, Presentation.Load(Save(again, DocumentFormat.Pptm)).VbaProject!.ToBinary(), format + " to PPTM changed the project.");
        }

        foreach (DocumentFormat format in new[] { DocumentFormat.Pptx, DocumentFormat.Ppsx, DocumentFormat.Potx, DocumentFormat.Odp })
        {
            var sink = new CollectingDiagnosticsSink();
            Assert.ThrowsExactly<FeatureNotSupportedException>(() => Save(source, format, new SaveOptions { Vba = new VbaWriteOptions { OnMacroFreeFormat = VbaRemovalPolicy.Fail } }), format.ToString());
            byte[] saved = Save(source, format, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
            Assert.AreEqual(1, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS3306"), format.ToString());
            using var clean = Presentation.Load(saved);
            Assert.IsNull(clean.VbaProject, format.ToString());
            using var zip = new ZipArchive(new MemoryStream(saved));
            Assert.IsFalse(zip.Entries.Any(static entry => entry.FullName.Contains("vba", StringComparison.OrdinalIgnoreCase)), format + " has a part of the project.");
        }
    }

    private void Report(VbaProject project)
    {
        TestContext.WriteLine($"{project.Name}, code page {project.CodePage}, locked {project.IsLocked}");
        TestContext.WriteLine("modules: " + string.Join(", ", project.Modules.Select(static module => module.Name + " " + module.Kind)));
        TestContext.WriteLine("references: " + string.Join(", ", project.References.Select(static reference => reference.Name + " " + reference.GetType().Name)));
        TestContext.WriteLine("signatures: " + string.Join(", ", project.Signatures.Select(static signature => signature.Scheme)));
        TestContext.WriteLine("findings: " + MacroRiskReport.Analyze(project).Summary.FindingCount);
    }

    private static byte[] Make()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        VbaProject project = presentation.EnsureVbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode += "Sub Start()\r\n    MsgBox \"Gr\u00F6\u00DFe\"\r\nEnd Sub\r\n";
        project.Modules.AddClassModule("Class1").SourceCode += "' \u00DCbersicht\r\nPublic Name As String\r\n";
        _ = project.References.AddRegistered("stdole", "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\system32\\stdole2.tlb#OLE Automation");
        _ = project.References.AddProject("Other", "*\\CC:\\Decks\\other.pptm", "*\\Cother.pptm");
        return Save(presentation, DocumentFormat.Pptm);
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format, SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format, options);
        return output.ToArray();
    }
}
