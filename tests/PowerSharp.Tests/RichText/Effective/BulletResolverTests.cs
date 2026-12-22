// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.RichText.Effective.TextDeck;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>The bullet after inheritance (T11.03.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-060")]
[Requirement("FR-TXT-065")]
[Requirement("FR-TXT-066")]
public sealed class BulletResolverTests
{
    [TestMethod]
    public void TheFourGroups_AreInheritedIndependently()
    {
        var deck = new TextDeck();
        (AutoShape shape, AutoShape layout, AutoShape master) = deck.AddPlaceholders();
        shape.TextBody!.Paragraphs[0].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
        shape.TextBody.ListStyle.GetOrCreateLevel(0).BulletColor = new BulletColor.Explicit(Rgb(1));
        layout.TextBody!.ListStyle.GetOrCreateLevel(0).BulletSize = new BulletSize.Percent(Ratio.FromPercent(70));
        master.TextBody!.ListStyle.GetOrCreateLevel(0).BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings"));
        master.TextBody.ListStyle.GetOrCreateLevel(0).Bullet = new Bullet.Character("x");

        EffectiveBullet bullet = shape.TextBody.Paragraphs[0].GetEffectiveBullet();

        Assert.AreEqual((BulletKind.AutoNumber, true, 3), (bullet.Kind, bullet.IsVisible, bullet.StartAt));
        Assert.AreEqual(AutoNumberScheme.ArabicPeriod, bullet.Scheme);
        Assert.IsNull(bullet.Character);
        Assert.AreEqual((Rgb(1), false), (bullet.Color, bullet.ColorFollowsText));
        Assert.AreEqual(new BulletSize.Percent(Ratio.FromPercent(70)), bullet.Size);
        Assert.AreEqual(new ResolvedTextFont("Wingdings", new TextFont("Wingdings"), null, SourceLevel.Master), bullet.Font);
        Assert.IsFalse(bullet.FontFollowsText);
        Assert.AreSame(bullet, shape.TextBody.Paragraphs[0].GetEffective().Bullet);
    }

    [TestMethod]
    [DataRow("<a:solidFill><a:srgbClr val=\"0A0000\"/></a:solidFill>")]
    [DataRow("<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"0A0000\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\"/></a:gs></a:gsLst><a:lin ang=\"0\"/></a:gradFill>")]
    public void FollowText_TakesTheFirstRunWithText(string fill)
    {
        var deck = new TextDeck();
        Paragraph paragraph = Add(deck.Slide, text: string.Empty).TextBody!.Paragraphs[0];
        paragraph.Properties.Bullet = new Bullet.Character("-");
        paragraph.Properties.BulletColor = new BulletColor.FollowText();
        Run first = paragraph.AppendRun(" ");
        first.Properties.Size = Points(40);
        first.Properties.Latin = new TextFont("First");
        SetFill(first.Properties, fill);
        paragraph.AppendRun("b").Properties.Size = Points(10);

        EffectiveBullet bullet = paragraph.GetEffectiveBullet();

        Assert.IsTrue(bullet.ColorFollowsText && bullet.FontFollowsText && bullet.IsVisible);
        Assert.AreEqual(Rgb(10), bullet.Color);
        Assert.AreEqual(new BulletSize.Points(Points(40)), bullet.Size);
        Assert.AreEqual("First", bullet.Font!.Typeface);
    }

    [TestMethod]
    public void AnEmptyParagraph_FollowsItsEnd_AndShowsNoBullet()
    {
        var deck = new TextDeck();
        Paragraph paragraph = Add(deck.Slide).TextBody!.AddParagraph();
        paragraph.Properties.Bullet = new Bullet.Character("-");
        paragraph.EndProperties.Size = Points(33);

        Assert.AreEqual(BulletKind.Character, paragraph.GetEffectiveBullet().Kind);
        Assert.AreEqual(new BulletSize.Points(Points(33)), paragraph.GetEffectiveBullet().Size);
        Assert.IsFalse(paragraph.GetEffectiveBullet().IsVisible);

        paragraph.AppendRun("a");
        Assert.IsTrue(paragraph.GetEffectiveBullet().IsVisible);

        paragraph.Properties.Bullet = new Bullet.None();
        Assert.IsFalse(paragraph.GetEffectiveBullet().IsVisible);
        Assert.AreEqual(BulletKind.None, paragraph.GetEffectiveBullet().Kind);
    }
}
