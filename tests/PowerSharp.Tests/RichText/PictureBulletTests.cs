// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the picture bullet (<see cref="Bullet.Picture"/>, T11.29.01, FR-TXT-063, SR-TXT-063, spec 14 SR-IMG-041): the value, its equality over the image alone, its place among the
/// closed bullet kinds, and the helper that finds and replaces the images of picture bullets so that the image collection counts a bullet as a use of its image.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-063")]
[Requirement("SR-TXT-063")]
[Requirement("SR-IMG-041")]
public sealed class PictureBulletTests
{
    private static readonly ImageReference s_first = Image("/ppt/media/image1.png", "first bytes");
    private static readonly ImageReference s_second = Image("/ppt/media/image2.png", "second bytes");
    private static readonly ImageReference s_third = Image("/ppt/media/image3.png", "third bytes");
    private static readonly string[] s_kindNames = ["none", "char", "number", "picture"];

    private static ImageReference Image(string partName, string content)
    {
        return new ImageReference(BlobId.Compute(Encoding.UTF8.GetBytes(content)), "image/png", partName);
    }

    // ---- the value ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Constructor_HoldsTheImage_AndDeconstructsIt()
    {
        var bullet = new Bullet.Picture(s_first);

        Assert.AreEqual(s_first, bullet.Image);
        bullet.Deconstruct(out ImageReference image);
        Assert.AreEqual(s_first, image);
    }

    [TestMethod]
    public void DefaultImage_IsRejectedByTheConstructorAndTheInit()
    {
        ArgumentException fromConstructor = Assert.ThrowsExactly<ArgumentException>(() => new Bullet.Picture(default));
        Assert.AreEqual("image", fromConstructor.ParamName);

        var bullet = new Bullet.Picture(s_first);
        ArgumentException fromInit = Assert.ThrowsExactly<ArgumentException>(() => _ = bullet with { Image = default });
        Assert.AreEqual("Image", fromInit.ParamName);
        Assert.AreEqual(s_first, bullet.Image);
    }

    [TestMethod]
    public void With_ReplacesTheImage_AndLeavesTheOriginalAlone()
    {
        var bullet = new Bullet.Picture(s_first);

        Bullet.Picture replaced = bullet with { Image = s_second };

        Assert.AreEqual(s_second, replaced.Image);
        Assert.AreEqual(s_first, bullet.Image);
    }

    [TestMethod]
    public void Equality_ComparesTheImageAlone_AndNotWhatTheFileKeptInsideTheBlip()
    {
        var plain = new Bullet.Picture(s_first);
        var fromFile = new Bullet.Picture(s_first) { FormatState = new object() };
        var other = new Bullet.Picture(s_second);

        Assert.AreEqual(plain, fromFile);
        Assert.AreEqual(plain.GetHashCode(), fromFile.GetHashCode());
        Assert.AreNotEqual(plain, other);
        Assert.IsFalse(plain.Equals((Bullet)new Bullet.Character("-")));
        Assert.IsFalse(plain.Equals((object?)null));
    }

    [TestMethod]
    public void Picture_IsOneOfTheClosedKinds_AndAnExhaustiveSwitchNamesIt()
    {
        Bullet[] bullets = [new Bullet.None(), new Bullet.Character("-"), new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod), new Bullet.Picture(s_first)];

        string[] names = [.. bullets.Select(static bullet => bullet switch
        {
            Bullet.None => "none",
            Bullet.Character => "char",
            Bullet.AutoNumber => "number",
            Bullet.Picture => "picture",
            _ => "?",
        })];

        CollectionAssert.AreEqual(s_kindNames, names);
    }

    // ---- on the paragraph properties ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SettingTheBullet_ReplacesTheKeptOne_AndRecordsOneMutationPerChange()
    {
        var presentation = new Presentation();
        var properties = new ParagraphProperties();
        properties.AttachTo(presentation);
        long version = presentation.Version;

        properties.Bullet = new Bullet.Picture(s_first);
        properties.Bullet = new Bullet.Picture(s_first) { FormatState = new object() };
        Assert.AreEqual(version + 1, presentation.Version);

        properties.Bullet = new Bullet.Character("-");
        Assert.IsInstanceOfType<Bullet.Character>(properties.Bullet);
        properties.Bullet = new Bullet.Picture(s_second);
        Assert.AreEqual(s_second, ((Bullet.Picture)properties.Bullet).Image);
        Assert.AreEqual(version + 3, presentation.Version);
    }

    // ---- the images that picture bullets use ----------------------------------------------------------------------------------------------

    [TestMethod]
    public void ImageOf_GivesTheImageOfAPictureBulletOnly()
    {
        var properties = new ParagraphProperties();
        Assert.IsNull(BulletImages.ImageOf(properties));

        properties.Bullet = new Bullet.Character("-");
        Assert.IsNull(BulletImages.ImageOf(properties));

        properties.Bullet = new Bullet.Picture(s_first);
        Assert.AreEqual(s_first, BulletImages.ImageOf(properties));
    }

    [TestMethod]
    public void Of_ATextBody_FindsEveryPictureBulletInDocumentOrder()
    {
        var body = new TextBody();
        body.ListStyle.GetOrCreateDefaultLevel().Bullet = new Bullet.Picture(s_first);
        body.ListStyle.GetOrCreateLevel(0).Bullet = new Bullet.Character("-");
        body.ListStyle.GetOrCreateLevel(3).Bullet = new Bullet.Picture(s_second);
        body.ListStyle.GetOrCreateLevel(8).Bullet = new Bullet.Picture(s_third);

        Paragraph first = body.AddParagraph("one");
        first.Properties.Bullet = new Bullet.Picture(s_third);
        Paragraph second = body.AddParagraph("two");
        second.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        Paragraph third = body.AddParagraph();
        TextField field = third.AppendField(FieldType.SlideNumber);
        field.SetParagraphProperties(new ParagraphProperties { Bullet = new Bullet.Picture(s_first) });

        (ParagraphProperties Owner, ImageReference Image)[] found = [.. BulletImages.Of(body)];

        Assert.HasCount(5, found);
        CollectionAssert.AreEqual(new[] { s_first, s_second, s_third, s_third, s_first }, found.Select(static item => item.Image).ToArray());
        Assert.AreSame(body.ListStyle.DefaultLevel, found[0].Owner);
        Assert.AreSame(body.ListStyle.GetLevel(3), found[1].Owner);
        Assert.AreSame(body.ListStyle.GetLevel(8), found[2].Owner);
        Assert.AreSame(first.Properties, found[3].Owner);
        Assert.AreSame(field.ParagraphProperties, found[4].Owner);
    }

    [TestMethod]
    public void Of_MasterTextStyles_CoversTitleBodyAndOther()
    {
        var styles = new MasterTextStyles();
        styles.Title.GetOrCreateLevel(0).Bullet = new Bullet.Picture(s_first);
        styles.Body.GetOrCreateLevel(1).Bullet = new Bullet.Picture(s_second);
        styles.Other.GetOrCreateDefaultLevel().Bullet = new Bullet.Picture(s_third);

        ImageReference[] found = [.. BulletImages.Of(styles).Select(static item => item.Image)];

        CollectionAssert.AreEqual(new[] { s_first, s_second, s_third }, found);
    }

    [TestMethod]
    public void Of_NothingOrNoPictureBullets_GivesNothing()
    {
        Assert.IsEmpty(BulletImages.Of((TextBody?)null));
        Assert.IsEmpty(BulletImages.Of((ListStyle?)null));
        Assert.IsEmpty(BulletImages.Of((MasterTextStyles?)null));
        Assert.IsEmpty(BulletImages.Of(new TextBody()));
    }

    [TestMethod]
    public void Replace_SwapsOnlyTheMatchingImage_AndKeepsWhatTheFileKept()
    {
        object kept = new();
        var properties = new ParagraphProperties { Bullet = new Bullet.Picture(s_first) { FormatState = kept } };

        Assert.IsFalse(BulletImages.Replace(properties, s_second, s_third));
        Assert.AreEqual(s_first, ((Bullet.Picture)properties.Bullet!).Image);

        Assert.IsTrue(BulletImages.Replace(properties, s_first, s_third));
        var replaced = (Bullet.Picture)properties.Bullet!;
        Assert.AreEqual(s_third, replaced.Image);
        Assert.AreSame(kept, replaced.FormatState);

        properties.Bullet = new Bullet.Character("-");
        Assert.IsFalse(BulletImages.Replace(properties, s_third, s_first));
    }
}
