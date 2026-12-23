// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Defaults;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>Notes and handout pages take the theme and color map of their own masters (T08.10.05, RR-THM-007).</summary>
[TestClass]
public sealed class NotesThemeContextTests
{
    [TestMethod]
    public void NotesPagesAndHandouts_ResolveWithTheirOwnMasters()
    {
        using var scene = new TestSceneEnvironment();
        Slide slide = scene.AddSlide();
        NotesMaster notes = DefaultTemplate.EnsureNotesMaster(scene.Presentation);
        HandoutMaster handout = DefaultTemplate.EnsureHandoutMaster(scene.Presentation);
        slide.Layout!.Master!.Theme.Colors.Accent1 = ColorSpec.FromSrgb(255, 0, 0);
        notes.Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 255, 0);
        handout.Theme.Colors.Accent1 = ColorSpec.FromSrgb(0, 0, 255);
        var accent = ColorSpec.FromScheme(SchemeColor.Accent1);

        ColorF onNotes = new PageColorContext(slide.EnsureNotes()).Resolve(accent);
        ColorF onHandout = new PageColorContext(handout).Resolve(accent);
        ColorF onSlide = new PageColorContext(slide).Resolve(accent);

        Assert.AreEqual(new ColorF(0, 1, 0, 1), onNotes);
        Assert.AreEqual(new ColorF(0, 0, 1, 1), onHandout);
        Assert.AreEqual(new ColorF(1, 0, 0, 1), onSlide);
    }
}
