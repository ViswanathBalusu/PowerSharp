// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Themes;

namespace PowerSharp.Conformance.Themes;

/// <summary>
/// The theme and theme override parts that PowerSharp writes are valid (T08.11.03, TR-THM-002): from a deck whose themes hold every component of the model, with an
/// override of each kind of page and each set of components, and from the theme decks of the corpus after an edit.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-THM-002")]
public sealed class ThemeSchemaTests
{
    private const string Tag = "feature:fixture-theme";

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    public void ThemesAndOverridesOfTheModel_AreValid(OoxmlConformance conformance)
    {
        using Presentation presentation = Build();

        // The master, the notes master and the handout master have a theme each; the layout, three slides and the notes page have an override each.
        IsValid("built", presentation, conformance, themes: 3, overrides: 5, known: []);
    }

    // The themes get edited, so that they are written from the model and not copied.
    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    public void ThemeFixtures_AfterAnEdit_AreValid(OoxmlConformance conformance)
    {
        foreach (PowerSharp.Testing.Corpus.CorpusFile file in FixtureRoundTrip.PowerPointFixtures(Tag))
        {
            byte[] package = file.ReadAllBytes();
            HashSet<SchemaFindingKey> known = [.. new SchemaValidator(PackageSchemaTests.RequireAllSchemas()).Validate(new MemoryStream(package)).Findings.Select(SchemaFindingKey.Of)];
            using Presentation presentation = FixtureRoundTrip.Load(package);
            foreach (SlideMaster master in presentation.Masters)
            {
                master.Theme.Name = "Edited & more";
                master.Theme.Colors.Accent1 = ColorSpec.FromSrgb(1, 2, 3);
                master.Theme.Fonts.Major.SetScriptFont("Jpan", "Meiryo");
                master.Theme.Formats.Name = "Edited";
            }

            // The overrides of the other pages stay as they are.
            int overrides = Overrides(package) + (presentation.Slides[0].ThemeOverride is null ? 1 : 0);
            presentation.Slides[0].ThemeOverride = new ThemeOverride { Colors = new ColorScheme { Name = "Override" } };

            IsValid(file.Id, presentation, conformance, presentation.Masters.Count, overrides, known);
        }
    }

    /// <summary>An error in a theme part is found, and the finding names the part.</summary>
    [TestMethod]
    [DataRow("ppt/theme/theme1.xml")]
    [DataRow("ppt/theme/themeOverride1.xml")]
    public void ErrorInAPart_IsFound(string part)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        using Presentation presentation = Build();
        byte[] changed = SmartArt.SmartArtDecks.Change(
            FixtureRoundTrip.Save(presentation), part, static root => root.Descendants().First(static element => element.Name.LocalName == "accent1").RemoveNodes());

        SchemaFinding[] findings = [.. new SchemaValidator(sets).Validate(new MemoryStream(changed)).Findings];

        Assert.IsNotEmpty(findings);
        Assert.IsTrue(findings.All(finding => finding.Part == "/" + part), string.Join('\n', findings.AsEnumerable()));
    }

    private static int Overrides(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return zip.Entries.Count(static entry => entry.FullName.StartsWith("ppt/theme/themeOverride", StringComparison.Ordinal) && entry.Name.EndsWith(".xml", StringComparison.Ordinal));
    }

    private static void IsValid(string name, Presentation presentation, OoxmlConformance conformance, int themes, int overrides, HashSet<SchemaFindingKey> known)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] written = FixtureRoundTrip.Save(presentation, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = true } });

        SchemaValidationResult result = new SchemaValidator(sets).Validate(new MemoryStream(written));

        Assert.AreEqual(conformance == OoxmlConformance.Strict ? ConformanceClass.Strict : ConformanceClass.Transitional, result.Conformance);
        string[] parts = [.. result.ValidatedParts.Where(static part => part.StartsWith("/ppt/theme/theme", StringComparison.Ordinal))];
        int overrideParts = parts.Count(static part => part.StartsWith("/ppt/theme/themeOverride", StringComparison.Ordinal));
        Assert.AreEqual(overrides, overrideParts, name + ": " + string.Join(' ', parts));
        Assert.IsGreaterThanOrEqualTo(themes, parts.Length - overrideParts, name + ": " + string.Join(' ', parts));
        string[] errors = [.. result.Findings.Where(finding => finding.Part.StartsWith("/ppt/theme/", StringComparison.Ordinal) && !known.Contains(SchemaFindingKey.Of(finding))).Select(static finding => finding.ToString())];
        Assert.IsEmpty(errors, name + " as " + conformance + ":\n" + string.Join('\n', errors.Take(20)));
    }

    private static Presentation Build()
    {
        var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        for (int i = 0; i < 3; i++)
        {
            _ = presentation.Slides.Add(layout);
        }

        Fill(presentation.Masters[0].Theme);
        Fill(presentation.EnsureNotesMaster().Theme);
        Fill(presentation.EnsureHandoutMaster().Theme);
        presentation.Masters[0].Theme.Family = new ThemeFamily("Team", new Guid("5D3C9F0E-52A7-4C5B-9D1C-3C1B7E0F1A2B"), new Guid("6D3C9F0E-52A7-4C5B-9D1C-3C1B7E0F1A2B"));

        var colors = new ColorScheme { Name = "Override", Hyperlink = ColorSpec.FromSystem(SystemColor.HotLight, new Rgb24(0, 102, 204)) };
        var fonts = new FontScheme { Name = "Override" };
        fonts.Minor.Latin = new ThemeFont("Consolas", "020B0609020204030204", 49, 0);
        FormatScheme formats = presentation.Masters[0].Theme.Formats;
        layout.ThemeOverride = new ThemeOverride { Colors = colors.Clone(), Fonts = fonts.Clone(), Formats = formats.Clone() };
        presentation.Slides[0].ThemeOverride = new ThemeOverride { Colors = colors.Clone() };
        presentation.Slides[1].ThemeOverride = new ThemeOverride { Fonts = fonts.Clone() };
        presentation.Slides[2].ThemeOverride = new ThemeOverride { Formats = formats.Clone() };
        presentation.Slides[0].EnsureNotes().ThemeOverride = new ThemeOverride { Colors = colors.Clone(), Formats = formats.Clone() };
        return presentation;
    }

    private static void Fill(Theme theme)
    {
        theme.Name = "Team <1> & more";
        theme.Colors.Name = "Colors";
        theme.Colors.Dark1 = ColorSpec.FromSystem(SystemColor.WindowText, new Rgb24(0, 0, 0));
        theme.Colors.Accent2 = ColorSpec.FromSrgb(9, 8, 7).AddTransform(new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000));
        theme.Colors.Accent3 = ColorSpec.FromHsl(new Primitives.Angle(14_400_000), new Primitives.Ratio(50_000), new Primitives.Ratio(33_333));
        theme.Fonts.Name = "Fonts";
        theme.Fonts.Major.Latin = new ThemeFont("Georgia", "02040502050405020303", 18, 0);
        theme.Fonts.Major.EastAsian = new ThemeFont("Meiryo");
        theme.Fonts.Minor.ComplexScript = new ThemeFont("Arial");
        theme.Fonts.Minor.SetScriptFont("Hans", "SimSun");
        var placeholder = ColorSpec.FromScheme(SchemeColor.PlaceholderColor);
        theme.Formats.Name = "Formats";
        theme.Formats.AddFillStyle(new SolidFill(placeholder.WithAlpha(new Primitives.Ratio(50_000))));
        theme.Formats.AddBackgroundFillStyle(new SolidFill(placeholder));
        theme.Formats.AddLineStyle(theme.Formats.LineStyles[0]);
        theme.Formats.AddEffectStyle(theme.Formats.EffectStyles[^1]);
        theme.CustomColors.Add(new CustomColor("Brand", ColorSpec.FromSrgb(1, 2, 3)));
        theme.CustomColors.Add(new CustomColor(null, ColorSpec.FromPreset(PresetColor.CornflowerBlue)));
        _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "Dark" }, new ColorMap { Background1 = ThemeColorSlot.Dark1, Text1 = ThemeColorSlot.Light1 });
        _ = theme.ExtraColorSchemes.Add(new ColorScheme { Name = "Without a map" });
    }
}
