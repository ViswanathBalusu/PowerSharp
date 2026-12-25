// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.RichText;

/// <summary>The fill, outline, effect and underline members of run properties (T11.28.01, FR-TXT-086, FR-TXT-088, SR-TXT-097).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-086")]
[Requirement("FR-TXT-088")]
public sealed class RunFormattingSlotTests
{
    private static readonly SolidFill s_red = Fill.Solid(ColorSpec.FromHex("FF0000"));
    private static readonly LineProperties s_line = new(new Length(12_700), fill: s_red);
    private static readonly EffectList s_glow = new(Glow: new Glow(ColorSpec.FromHex("00FF00"), new Length(63_500)));

    [TestMethod]
    public void EveryMember_DeclaresInheritsAndIsCleared()
    {
        RunProperties properties = Declared();

        Assert.AreEqual(s_red, properties.Fill);
        Assert.AreEqual(s_line, properties.Outline);
        Assert.AreEqual(s_glow, properties.Effects);
        Assert.AreEqual(new UnderlineLine.Explicit(s_line), properties.UnderlineLine);
        Assert.AreEqual(new UnderlineFill.FollowText(), properties.UnderlineFill);

        properties.ClearAll();

        Assert.IsTrue(RunPropertiesComparer.Ignoring([]).Equals(properties, new RunProperties()));
    }

    [TestMethod]
    public void Set_RecordsOneMutation_AndTheSameValueNone()
    {
        using Presentation presentation = NewPresentation();
        RunProperties run = AddRun(presentation);
        long before = presentation.VersionStamp.Current;

        run.Fill = s_red;
        Assert.AreEqual(before + 1, presentation.VersionStamp.Current);

        run.Fill = Fill.Solid(ColorSpec.FromHex("FF0000"));
        Assert.AreEqual(before + 1, presentation.VersionStamp.Current);
    }

    [TestMethod]
    public void Comparer_SeesEveryMember()
    {
        Assert.IsTrue(RunPropertiesComparer.Default.Equals(Declared(), Declared()));
        foreach (Action<RunProperties> change in new Action<RunProperties>[]
        {
            static p => p.Fill = Fill.None,
            static p => p.Outline = null,
            static p => p.Effects = EffectList.Empty,
            static p => p.UnderlineLine = new UnderlineLine.FollowText(),
            static p => p.UnderlineFill = new UnderlineFill.Explicit(s_red),
        })
        {
            RunProperties other = Declared();
            change(other);
            Assert.IsFalse(RunPropertiesComparer.Default.Equals(Declared(), other));
        }
    }

    [TestMethod]
    public void PictureFills_AreUsesOfTheirImage_AndFollowAReplacement()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage old = presentation.Images.Add(Png(4));
        PresentationImage next = presentation.Images.Add(Png(5));
        RunProperties run = AddRun(presentation);
        run.Fill = new PictureFill(new Blip(old.Reference));
        run.UnderlineFill = new UnderlineFill.Explicit(new PictureFill(new Blip(old.Reference)));

        Assert.HasCount(2, old.Usages);
        Assert.IsTrue(old.Usages.All(usage => usage.Kind == ImageUsageKind.TextFill && usage.Node is AutoShape));

        presentation.Images.ReplaceEverywhere(old, next);

        Assert.IsEmpty(old.Usages);
        Assert.AreEqual(next.Reference, ((PictureFill)run.Fill!).Blip.Image);
        Assert.AreEqual(next.Reference, ((PictureFill)((UnderlineFill.Explicit)run.UnderlineFill!).Fill).Blip.Image);
    }

    [TestMethod]
    public void CopyFormat_ToAnotherPresentation_TakesTheImageAlong()
    {
        using Presentation source = NewPresentation();
        using Presentation target = NewPresentation();
        RunProperties from = AddRun(source);
        from.Fill = new PictureFill(new Blip(source.Images.Add(Png(6)).Reference));
        from.Outline = s_line;
        _ = AddRun(target);
        TextBody body = ((AutoShape)target.Slides[0].Shapes.Shapes[^1]).TextBody!;

        body.GetRange(0, 3).CopyFormatFrom(((AutoShape)source.Slides[0].Shapes.Shapes[^1]).TextBody!.GetRange(0, 3));

        RunProperties copy = ((Run)body.Paragraphs[0].Items[0]).Properties;
        ImageReference image = ((PictureFill)copy.Fill!).Blip.Image!.Value;
        CollectionAssert.AreEqual(Png(6), target.Images.Find(image)!.ReadAllBytes().ToArray());
        Assert.AreEqual(s_line, copy.Outline);
    }

    [TestMethod]
    public void Materialize_DeclaresWhatTheListStyleGives()
    {
        using Presentation presentation = NewPresentation();
        RunProperties run = AddRun(presentation);
        TextBody body = ((AutoShape)presentation.Slides[0].Shapes.Shapes[^1]).TextBody!;
        RunProperties level = body.ListStyle.GetOrCreateLevel(0).DefaultRunProperties;
        var gradient = new GradientFill([new GradientStop(Ratio.Zero, ColorSpec.FromHex("FF0000")), new GradientStop(Ratio.One, ColorSpec.FromHex("0000FF"))], null, null, TileFlip.None, null);
        level.Fill = gradient;
        level.Outline = s_line;
        level.Effects = s_glow;
        level.UnderlineLine = new UnderlineLine.Explicit(s_line);
        level.UnderlineFill = new UnderlineFill.Explicit(s_red);

        body.Materialize();

        Assert.AreEqual(gradient, run.Fill);
        Assert.AreEqual(s_line, run.Outline);
        Assert.AreEqual(s_glow, run.Effects);
        Assert.AreEqual(new UnderlineLine.Explicit(s_line), run.UnderlineLine);
        Assert.AreEqual(new UnderlineFill.Explicit(s_red), run.UnderlineFill);
    }

    private static RunProperties Declared()
    {
        return new RunProperties
        {
            Fill = s_red,
            Outline = s_line,
            Effects = s_glow,
            UnderlineLine = new UnderlineLine.Explicit(s_line),
            UnderlineFill = new UnderlineFill.FollowText(),
        };
    }

    // The signature and header of a PNG, told apart by its width.
    private static byte[] Png(byte width)
    {
        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, width, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
        ];
    }

    private static RunProperties AddRun(Presentation presentation)
    {
        Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : AddSlide(presentation);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new(new Length(0), new Length(0), new Length(914_400), new Length(914_400)), "abc");
        return ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Properties;
    }
}
