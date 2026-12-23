// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Themes;

/// <summary>The shape of the theme API (IR-THM-001, IR-THM-002) and what the renderer draws from a theme (RR-THM-004, 005 and 007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ThemeSurfaceTests
{
    [TestMethod]
    [Requirement("IR-THM-001")]
    public void ThemeClasses_AreSealed_AndThereIsNoThemeManager()
    {
        Type[] types = [.. typeof(Presentation).Assembly.GetExportedTypes().Where(static type => type.Namespace == "PowerSharp.Themes")];

        Assert.IsNotEmpty(types);
        Assert.IsEmpty(types.Where(static type => type.IsClass && !type.IsSealed && !type.IsAbstract));
        Assert.IsEmpty(types.Where(static type => type.Name.Contains("Manager", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("IR-THM-002")]
    [DataRow(typeof(ThemeFont))]
    [DataRow(typeof(ScriptFont))]
    [DataRow(typeof(CustomColor))]
    [DataRow(typeof(StyleMatrixReference))]
    [DataRow(typeof(FontReference))]
    public void ValueTypes_AreReadonlyRecordStructs(Type type)
    {
        Assert.IsTrue(type.IsValueType, type.Name);
        Assert.IsTrue(type.IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute), inherit: false), type.Name);
        Assert.IsNotNull(type.GetMethod("Equals", [type]), type.Name);
    }

    [TestMethod]
    [Requirement("IR-THM-002")]
    [DataRow(typeof(EffectStyle))]
    [DataRow(typeof(ThemeFamily))]
    public void ReferenceValues_AreSealedRecords(Type type)
    {
        Assert.IsTrue(type.IsClass && type.IsSealed, type.Name);
        Assert.IsNotNull(type.GetMethod("<Clone>$"), type.Name);
    }

    [TestMethod]
    [Requirement("RR-THM-004")]
    [Requirement("RR-THM-005")]
    [Requirement("SR-THM-043")]
    public void TextOfAShapeStyle_TakesItsColorAndItsThemeFont_AndTheTokenStaysAsWritten()
    {
        using Presentation presentation = Deck();
        AutoShape shape = Box(presentation.Slides[0], "Styled");
        shape.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Minor, ColorSpec.FromSrgb(0, 128, 0)) };
        var run = (Run)shape.TextBody!.Paragraphs[0].Items[0];

        EffectiveRunProperties effective = run.GetEffective();

        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0, 128, 0)), effective.Fill);
        Assert.AreEqual(presentation.Slides[0].GetEffectiveTheme().Fonts.Minor.Latin.Typeface, effective.Latin.Typeface);
        run.Properties.Latin = new TextFont("+mj-lt");
        Assert.AreEqual("+mj-lt", run.Properties.Latin!.Typeface);
        Assert.AreEqual(presentation.Slides[0].GetEffectiveTheme().Fonts.Major.Latin.Typeface, run.GetEffective().Latin.Typeface);
    }

    [TestMethod]
    [Requirement("RR-THM-007")]
    public void NotesAndHandoutPages_UseTheThemesOfTheirMasters()
    {
        using Presentation presentation = Deck();
        NotesMaster notes = presentation.EnsureNotesMaster();
        HandoutMaster handout = presentation.EnsureHandoutMaster();
        NotesSlide page = presentation.Slides[0].EnsureNotes();
        notes.Theme.Colors.Accent1 = ColorSpec.FromSrgb(10, 20, 30);
        handout.Theme.Colors.Accent1 = ColorSpec.FromSrgb(40, 50, 60);

        Assert.AreEqual(ColorSpec.FromSrgb(10, 20, 30), page.GetEffectiveTheme().Colors.Accent1);
        Assert.AreEqual(ColorSpec.FromSrgb(40, 50, 60), handout.GetEffectiveTheme().Colors.Accent1);
        Assert.AreNotEqual(ColorSpec.FromSrgb(10, 20, 30), presentation.Slides[0].GetEffectiveTheme().Colors.Accent1);
    }
}
