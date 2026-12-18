// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The <c>pptx</c> step (T21.19.05, NFR-PPTX-006): the PPTX reader and writer must work in a NativeAOT image with full trimming and zero
/// AOT and trim warnings. For each of the three markup families the step creates a presentation, saves it, checks the markup of the file
/// with <see cref="ZipArchive"/> or text, loads it, edits it, saves it again and loads the result:
/// Transitional PPTX, Strict PPTX (<see cref="OoxmlConformance.Strict"/>) and flat OPC XML (<see cref="DocumentFormat.PptxFlatXml"/>, the
/// <c>.xml</c> extension). The warnings themselves come from the publish of the host (<c>IlcTreatWarningsAsErrors</c>,
/// <c>TrimmerSingleWarn=false</c>): this step makes sure the code paths of the reader and the writer are reachable, so that the compiler analyzes
/// them.
/// </summary>
/// <remarks>
/// Until the presentation-level mapping of E21 has landed, the first save raises <see cref="FeatureNotSupportedException"/>. The step then prints
/// <c>SMOKE pptx SKIP</c> with the reason and passes, so that the smoke job keeps checking the other steps; once the first save works, every later
/// failure, including a <see cref="FeatureNotSupportedException"/>, fails the step.
/// </remarks>
internal static class PptxSteps
{
    private const string OriginalTitle = "PowerSharp smoke";

    private const string EditedTitle = "PowerSharp smoke, edited";

    private const string EditedSlideName = "smoke-edited";

    private const string TransitionalMain = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private const string StrictMain = "http://purl.oclc.org/ooxml/presentationml/main";

    private const string FlatPackageNamespace = "http://schemas.microsoft.com/office/2006/xmlPackage";

    /// <summary>Creates the step.</summary>
    /// <returns>The step.</returns>
    internal static SmokeStep Create()
    {
        return new SmokeStep("pptx", Run);
    }

    private static void Run(ISmokeHost host)
    {
        Variant[] variants =
        [
            new("transitional", "smoke-transitional.pptx", null, ExpectedMarkup.Transitional),
            new("strict", "smoke-strict.pptx", OoxmlConformance.Strict, ExpectedMarkup.Strict),
            new("flat", "smoke-flat.xml", null, ExpectedMarkup.Flat),
        ];

        for (int i = 0; i < variants.Length; i++)
        {
            Variant variant = variants[i];
            string created = Path.Combine(host.TemporaryDirectory, variant.FileName);
            string edited = Path.Combine(host.TemporaryDirectory, "edited-" + variant.FileName);
            try
            {
                SaveNew(variant, created);
            }
            catch (FeatureNotSupportedException exception) when (i == 0)
            {
                host.WriteLine("SMOKE pptx SKIP " + exception.Message);
                return;
            }

            CheckMarkup(variant, created);
            using (var loaded = Presentation.Load(created))
            {
                CheckTitle(variant, "loaded", loaded, OriginalTitle);
                Edit(loaded);
                loaded.Save(edited);
            }

            // The edit is saved in the conformance class of the loaded file (FR-PPTX-182), so the markup is the same one.
            CheckMarkup(variant, edited);
            using var reloaded = Presentation.Load(edited);
            CheckTitle(variant, "edited", reloaded, EditedTitle);
            if (reloaded.Slides.Count > 0)
            {
                SmokeFailureException.ThrowUnless(
                    string.Equals(reloaded.Slides[0].Name, EditedSlideName, StringComparison.Ordinal),
                    $"The {variant.Name} file lost the edited name of slide 1: '{reloaded.Slides[0].Name}'.");
            }
        }
    }

    private static void SaveNew(Variant variant, string path)
    {
        using var presentation = Presentation.Create();
        presentation.Properties.Core.Title = OriginalTitle;
        SaveOptions options = variant.Conformance is { } conformance
            ? new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance } }
            : new SaveOptions();
        presentation.Save(path, options);
    }

    private static void Edit(Presentation presentation)
    {
        presentation.Properties.Core.Title = EditedTitle;
        if (presentation.Slides.Count > 0)
        {
            presentation.Slides[0].Name = EditedSlideName;
        }
    }

    private static void CheckTitle(Variant variant, string stage, Presentation presentation, string expected)
    {
        string? title = presentation.Properties.Core.Title;
        SmokeFailureException.ThrowUnless(
            string.Equals(title, expected, StringComparison.Ordinal),
            $"The {stage} {variant.Name} presentation has the title '{title}', expected '{expected}'.");
    }

    private static void CheckMarkup(Variant variant, string path)
    {
        switch (variant.Markup)
        {
            case ExpectedMarkup.Flat:
                string text = File.ReadAllText(path, Encoding.UTF8);
                SmokeFailureException.ThrowUnless(
                    text.Contains(FlatPackageNamespace, StringComparison.Ordinal) && text.Contains("pkg:package", StringComparison.Ordinal),
                    $"The {variant.Name} file '{Path.GetFileName(path)}' is not a flat OPC package.");
                break;
            default:
                CheckPackageNamespace(variant, path);
                break;
        }
    }

    private static void CheckPackageNamespace(Variant variant, string path)
    {
        string expected = variant.Markup == ExpectedMarkup.Strict ? StrictMain : TransitionalMain;
        using ZipArchive archive = ZipFile.OpenRead(path);
        ZipArchiveEntry? entry = archive.GetEntry("ppt/presentation.xml");
        SmokeFailureException.ThrowUnless(entry is not null, $"The {variant.Name} file '{Path.GetFileName(path)}' has no ppt/presentation.xml.");
        using StreamReader reader = new(entry!.Open(), Encoding.UTF8);
        string xml = reader.ReadToEnd();
        SmokeFailureException.ThrowUnless(
            xml.Contains(expected, StringComparison.Ordinal),
            string.Format(
                CultureInfo.InvariantCulture,
                "The {0} presentation part does not use the namespace {1}.",
                variant.Name,
                expected));
    }

    private enum ExpectedMarkup
    {
        Transitional,
        Strict,
        Flat,
    }

    private sealed record Variant(string Name, string FileName, OoxmlConformance? Conformance, ExpectedMarkup Markup);
}
