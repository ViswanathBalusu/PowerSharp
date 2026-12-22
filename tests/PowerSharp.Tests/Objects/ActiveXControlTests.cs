// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-130")]
[Requirement("IR-MED-003")]
public sealed class ActiveXControlTests
{
    private static ActiveXControl Control(ActiveXPersistence persistence, params ActiveXProperty[] properties)
    {
        var frame = new ShapeFrame(new Length(1), new Length(2), new Length(3), new Length(4), default(Angle), false, false);
        return new ActiveXControl("Player1", ActiveXClassIds.WindowsMediaPlayer, persistence, frame, properties);
    }

    [TestMethod]
    public void Controls_HoldTheControlsOfTheSlide()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        Assert.IsEmpty(slide.Controls);
        ActiveXControl control = Control(ActiveXPersistence.PropertyBag);
        long version = presentation.Version;

        slide.Controls.Add(control);

        Assert.AreSame(control, slide.Controls.Single());
        Assert.AreSame(slide, control.Parent);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(new Guid("6BF52A52-394A-11D3-B153-00C04F79FAA6"), control.ClassId);
        Assert.AreEqual(new Length(3), control.Frame.Width);
        Assert.IsNull(control.BinaryData);
        Assert.IsNull(control.Fallback);
    }

    [TestMethod]
    public void SetProperty_SetsAddsAndRemoves()
    {
        ActiveXControl control = Control(ActiveXPersistence.PropertyBag, new ActiveXProperty("URL", "a", false), new ActiveXProperty("Font", null, true));

        control.SetProperty("URL", "b");
        control.SetProperty("rate", "1");

        Assert.AreEqual("URL=b;Font=;rate=1", string.Join(";", control.Properties.Select(p => p.Name + "=" + p.Value)));
        control.SetProperty("URL", null);
        Assert.AreEqual("Font;rate", string.Join(";", control.Properties.Select(p => p.Name)));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => control.SetProperty("Font", "x"));
    }

    [TestMethod]
    public void SetProperty_OnBinaryPersistence_Throws()
    {
        ActiveXControl control = Control(ActiveXPersistence.Stream);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => control.SetProperty("URL", "x"));
    }
}
