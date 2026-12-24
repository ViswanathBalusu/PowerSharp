// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>The animation settings for PowerPoint 97 (T22.21.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LegacyAnimationWriterTests
{
    [TestMethod]
    [Requirement("FR-PPT-327")]
    public void EachRowOfTheTable_IsFoundAgain()
    {
        int count = 0;
        for (int effect = 0; effect <= byte.MaxValue; effect++)
        {
            for (int direction = 0; direction <= byte.MaxValue; direction++)
            {
                if (!LegacyEffectTable.TryGet((byte)effect, (byte)direction, out LegacyEffect row) || row.PresetId == 0)
                {
                    continue;
                }

                Assert.IsTrue(LegacyEffectTable.TryFind(row.PresetId, row.Subtype, row.Duration, out byte foundEffect, out byte foundDirection), $"{effect}, {direction}");
                Assert.IsTrue(LegacyEffectTable.TryGet(foundEffect, foundDirection, out LegacyEffect again));
                Assert.AreEqual(row, again, $"{effect}, {direction}");
                count++;
            }
        }

        Assert.IsGreaterThan(50, count);
        Assert.IsFalse(LegacyEffectTable.TryFind(53, 0, 500, out _, out _));
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    public void Entrances_HaveAtoms_AndOtherEffectsHaveNone()
    {
        Presentation presentation = Create(out Shape first, out Shape second, out Shape third);
        AnimationSequence sequence = presentation.Slides[0].GetOrCreateTiming().MainSequence;
        _ = sequence.AddEffect(second, new EffectPresetKey(EffectClass.Entrance, 22, 1), EffectTrigger.OnClick);
        _ = sequence.AddEffect(first, new EffectPresetKey(EffectClass.Entrance, 1), EffectTrigger.AfterPrevious, new EffectOptions { Delay = TimeSpan.FromSeconds(2) });
        _ = sequence.AddEffect(third, new EffectPresetKey(EffectClass.Exit, 1), EffectTrigger.OnClick);

        WrittenRecord[] shapes = ShapesOf(WrittenPpt.Write(presentation));

        AssertAtom(shapes[0], effect: 0, direction: 0, order: 2, automatic: true, delay: 2000);
        AssertAtom(shapes[1], effect: 0x0A, direction: 3, order: 1, automatic: false, delay: 0);
        Assert.IsFalse(shapes[2].Has(RecordType.AnimationInfo));
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    public void WithoutTheOption_ThereAreNoAtoms_AndTheTimingStays()
    {
        Presentation presentation = Create(out Shape first, out _, out _);
        _ = presentation.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(first, new EffectPresetKey(EffectClass.Entrance, 1), EffectTrigger.OnClick);

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteLegacyAnimation = false });

        Assert.IsFalse(written.Slides[0].Has(RecordType.AnimationInfo));
        Assert.HasCount(1, written.Presentation.Slides[0].Timing!.MainSequence.Effects);
    }

    private static Presentation Create(out Shape first, out Shape second, out Shape third)
    {
        var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.LayoutType == SlideLayoutType.Blank)).Shapes.Shapes;
        first = Add(0);
        second = Add(1);
        third = Add(2);
        return presentation;

        Shape Add(int number)
        {
            return shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, PictureDeck.Box(1_270_000 * number, 1_270_000, 635_000, 635_000));
        }
    }

    private static WrittenRecord[] ShapesOf(WrittenPpt written)
    {
        return [.. written.Slides[0].All.First(static record => record.Type == RecordType.OfficeArtSpgrContainer).Children.Skip(1)];
    }

    private static void AssertAtom(WrittenRecord shape, byte effect, byte direction, int order, bool automatic, int delay)
    {
        byte[] body = shape[RecordType.OfficeArtClientData][RecordType.AnimationInfo][RecordType.AnimationInfoAtom].Body;
        Assert.HasCount(28, body);
        Assert.AreEqual((effect, direction, order), (body[21], body[22], body[16]));
        Assert.AreEqual(automatic, (body[4] & 4) != 0);
        Assert.AreEqual(delay, BitConverter.ToInt32(body, 12));
    }
}
