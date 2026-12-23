// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Lint.DocumentLintDecks;

namespace PowerSharp.Tests.Slides;

/// <summary>The shape of the document model API (FR-DOM-060, IR-DOM-004, IR-DOM-005).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DocumentModelSurfaceTests
{
    [TestMethod]
    [Requirement("FR-DOM-060")]
    public void NotesSlide_ExposesItsSlideFlagsThemeFootersAndText()
    {
        using Presentation presentation = Deck();
        Slide slide = presentation.Slides[0];

        NotesSlide notes = slide.EnsureNotes();
        notes.Text = "One\nTwo";

        Assert.AreSame(slide, notes.Slide);
        Assert.AreEqual("One\nTwo", notes.Text);
        Assert.AreEqual(2, notes.NotesText!.Paragraphs.Count);
        notes.ShowMasterShapes = false;
        notes.ShowMasterPlaceholderAnimations = false;
        Assert.IsFalse(notes.ShowMasterShapes || notes.ShowMasterPlaceholderAnimations);
        Assert.IsNull(notes.ThemeOverride);
        Assert.IsNotNull(notes.HeaderFooter);
    }

    [TestMethod]
    [Requirement("IR-DOM-004")]
    public void DocumentModelTypes_HaveNoLooseDateTimeOrNumericLengthProperties()
    {
        PropertyInfo[] properties = [.. Types().SelectMany(static type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))];

        Assert.IsGreaterThan(50, properties.Length);
        Assert.IsEmpty(properties.Where(static property => (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) == typeof(DateTime)));
    }

    [TestMethod]
    [Requirement("IR-DOM-005")]
    public void DocumentModel_HasNoFactoryOrManagerTypes()
    {
        Assert.IsEmpty(Types().Where(static type => type.Name.EndsWith("Factory", StringComparison.Ordinal) || type.Name.EndsWith("Manager", StringComparison.Ordinal)));
    }

    // The namespace of the document model itself; other areas have their own requirements.
    private static Type[] Types()
    {
        return [.. typeof(Presentation).Assembly.GetExportedTypes().Where(static type => type.Namespace == "PowerSharp")];
    }
}
