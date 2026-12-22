// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Agent.Operations.Pictures;

/// <summary>
/// The picture operations against their exported schemas, and each typed call that mirrors one of them against the operation: both save
/// the same bytes (T14.23.07, FR-IMG-670, FR-ARC-090).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-670")]
public sealed class PictureSchemaTests
{
    private static readonly byte[] s_picture = PictureDeck.Png(400, 200);

    // A deck of one slide with one picture, then an empty content placeholder and an empty picture placeholder.
    private static readonly byte[] s_deck = CreateDeck();

    private static readonly Uri s_link = new("cat.png", UriKind.Relative);

    [TestMethod]
    public void EverySampleOperation_PassesItsSchemaAndTheSchemaOfAllOperations()
    {
        var samples = new List<DeckOperation>
        {
            new AddPictureOperation { Target = "slide:256", Source = Source(400, 200) },
            new AddPictureOperation
            {
                Target = "slide:256",
                Source = new ImageSourceSpecJson { Image = "image:0123456789abcdef" },
                Bounds = Box(1, 2, 3, 4),
                Fit = PictureFit.Contain,
                FocalPoint = Json.Focal("{\"x\":0.5,\"y\":0.25}"),
                AltText = "A cat",
                Title = "Cat",
                Decorative = false,
                Name = "Photo",
                LockAspect = true,
                ZIndex = 0,
                Orientation = ImageOrientationMode.ReencodePixels,
            },
            new AddPictureOperation { Placeholder = "slide:256/shape:3", Source = new ImageSourceSpecJson { Path = "cat.png" }, Link = true },
            new AddPictureOperation { Target = "slide:256", Source = new ImageSourceSpecJson { Svg = "<svg/>" }, SvgFallback = "data:image/png;base64,AAAA" },
            new ReplaceImageOperation { Target = "slide:256/shape:2", Source = Source(2, 2), Fit = ReplaceImageFit.KeepCrop, OverrideLocks = true },
            new ReplaceImageOperation { Target = "image:0123456789abcdef", Source = Source(2, 2) },
            new CropImageOperation { Target = "slide:256/shape:2", Crop = new CropJson { Left = 0.1, Top = -0.5 } },
            new CropImageOperation { Target = "slide:256/shape:2", Mode = CropMode.Fill, FocalPoint = Json.Focal("{\"x\":0,\"y\":1}") },
            new CropImageOperation { Target = "slide:256/shape:2", AspectRatio = Json.Aspect("\"16:9\""), Shape = "ellipse", DeleteCroppedAreas = true },
            new CropImageOperation { Target = "slide:256/shape:2", AspectRatio = Json.Aspect("1.5"), OverrideLocks = true },
            new ScalePictureOperation { Target = "slide:256/shape:2", Scale = new PictureScaleJson { Width = 50, Height = 100 } },
            new ScalePictureOperation { Target = "slide:256/shape:2", Reset = ScalePictureReset.NaturalFitToSlide, OverrideLocks = false },
            new SetPictureLocksOperation { Target = "slide:256/shape:2", Locks = new PictureLocksJson { NoCrop = true, NoMove = false } },
            new EmbedLinkedImagesOperation(),
            new EmbedLinkedImagesOperation { Scope = ["slide:256"], KeepLink = true },
            new SetImageLinkOperation { Target = "slide:256/shape:2", Link = "https://example.com/cat.png" },
            new SetImageLinkOperation { Target = "slide:256/shape:2", Link = null },
            new RemoveUnusedImagesOperation(),
        };

        JsonSchemaValidator all = Validator("deck-operation");
        foreach (DeckOperation sample in samples)
        {
            JsonElement json = JsonSerializer.SerializeToElement(sample, OperationRegistry.Core.OperationTypeInfo);

            JsonSchemaValidationResult own = Validator("operations/" + sample.Op).Validate(json);
            JsonSchemaValidationResult any = all.Validate(json);

            Assert.IsTrue(own.IsValid, sample.Op + ": " + json.GetRawText());
            Assert.IsTrue(any.IsValid, sample.Op + ": " + json.GetRawText());
        }

        string[] expected =
        [
            "addPicture", "cropImage", "embedLinkedImages", "removeUnusedImages", "replaceImage", "scalePicture", "setImageLink",
            "setPictureLocks",
        ];
        CollectionAssert.AreEqual(expected, samples.Select(static sample => sample.Op).Distinct().Order(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    [DataRow("addPicture", "{\"op\":\"addPicture\",\"target\":\"slide:256\"}")]
    [DataRow("replaceImage", "{\"op\":\"replaceImage\",\"target\":\"slide:256/shape:2\",\"source\":{},\"fit\":\"stretched\"}")]
    [DataRow("cropImage", "{\"op\":\"cropImage\",\"target\":\"slide:256/shape:2\",\"trim\":true}")]
    [DataRow("scalePicture", "{\"op\":\"scalePicture\",\"target\":\"slide:256/shape:2\",\"scale\":{\"width\":50}}")]
    [DataRow("setPictureLocks", "{\"op\":\"setPictureLocks\",\"target\":\"slide:256/shape:2\",\"locks\":{\"noFly\":true}}")]
    [DataRow("embedLinkedImages", "{\"op\":\"embedLinkedImages\",\"scope\":\"slide:256\"}")]
    [DataRow("setImageLink", "{\"op\":\"setImageLink\",\"target\":\"slide:256/shape:2\"}")]
    [DataRow("removeUnusedImages", "{\"op\":\"removeUnusedImages\",\"target\":\"slide:256\"}")]
    public void WrongOperation_FailsItsSchema(string name, string json)
    {
        Assert.IsFalse(Validator("operations/" + name).Validate(JsonElement.Parse(json)).IsValid);
    }

    [TestMethod]
    public void AddPicture_AsTheTypedCall()
    {
        AssertSameBytes(
            static deck =>
            {
                ImageReference image = deck.Images.Add(PictureDeck.Png(100, 300)).Reference;
                PictureFrame frame = deck.Slides[0].Shapes.Shapes.AddPicture(image, new Rect2D(new Length(100), new Length(200), new Length(600), new Length(500)), PictureFit.Cover);
                frame.Name = "Team";
                frame.AltText = "The team";
            },
            static deck => new AddPictureOperation
            {
                Target = PictureOps.SlideRef(deck),
                Source = Source(100, 300),
                Bounds = Box(100, 200, 600, 500),
                Fit = PictureFit.Cover,
                Name = "Team",
                AltText = "The team",
            });
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void AddPicture_IntoAPlaceholder_AsTheTypedCall(int placeholder)
    {
        AssertSameBytes(
            deck =>
            {
                ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
                _ = shapes.InsertPicture(shapes[placeholder], deck.Images.Add(PictureDeck.Png(100, 300)).Reference);
            },
            deck => new AddPictureOperation
            {
                Placeholder = PictureOps.Ref(deck.Slides[0].Shapes.Shapes[placeholder]),
                Source = Source(100, 300),
            });
    }

    [TestMethod]
    public void ReplaceImage_AsTheTypedCall()
    {
        AssertSameBytes(
            static deck => PictureOps.Photo(deck).ReplaceImage(deck.Images.Add(PictureDeck.Png(100, 300)).Reference, new ReplaceImageOptions { Fit = ReplaceImageFit.Contain }),
            static deck => new ReplaceImageOperation { Target = PictureOps.Ref(PictureOps.Photo(deck)), Source = Source(100, 300), Fit = ReplaceImageFit.Contain });
    }

    [TestMethod]
    public void ReplaceImage_OfEveryUse_AsTheTypedCall()
    {
        AssertSameBytes(
            static deck =>
            {
                PresentationImage old = deck.Images[0];
                deck.Images.ReplaceEverywhere(old, deck.Images.Add(PictureDeck.Png(100, 300)));
            },
            static deck => new ReplaceImageOperation { Target = deck.Images[0].Ref, Source = Source(100, 300) });
    }

    [TestMethod]
    public void CropImage_AsTheTypedCalls()
    {
        AssertSameCrop(static frame => frame.SetCrop(new CropInsets(new Ratio(10_000), Ratio.Zero, new Ratio(25_000), new Ratio(-5_000))), static crop => crop with { Crop = new CropJson { Left = 0.1, Right = 0.25, Bottom = -0.05 } });
        AssertSameCrop(static frame => frame.CropToFill(), static crop => crop with { Mode = CropMode.Fill });
        AssertSameCrop(static frame => frame.CropToFit(), static crop => crop with { Mode = CropMode.Fit });
        AssertSameCrop(static frame => frame.ResetCrop(), static crop => crop with { Mode = CropMode.Reset });
        AssertSameCrop(static frame => frame.CropToAspectRatio(1), static crop => crop with { AspectRatio = Json.Aspect("\"1:1\"") });
        AssertSameCrop(
            static frame =>
            {
                frame.ResetCrop();
                frame.CropToShape(PresetShape.Ellipse);
            },
            static crop => crop with { Mode = CropMode.Reset, Shape = "ellipse" });
    }

    // The picture keeps its aspect ratio, which the operation honors and the typed call does not (FR-IMG-021).
    [TestMethod]
    public void ScalePicture_AsTheTypedCalls()
    {
        AssertSameBytes(
            static deck => PictureOps.Photo(deck).SetRelativeScale(new ScaleFactors(new Ratio(50_000), new Ratio(150_000))),
            static deck => new ScalePictureOperation { Target = PictureOps.Ref(PictureOps.Photo(deck)), Scale = new PictureScaleJson { Width = 50, Height = 150 }, OverrideLocks = true });
        AssertSameBytes(
            static deck => PictureOps.Photo(deck).ResetSize(ResetSizeMode.KeepWidth),
            static deck => new ScalePictureOperation { Target = PictureOps.Ref(PictureOps.Photo(deck)), Reset = ScalePictureReset.KeepWidth });
    }

    [TestMethod]
    public void SetPictureLocks_AsTheTypedProperty()
    {
        AssertSameBytes(
            static deck => PictureOps.Photo(deck).Locks = PictureOps.Photo(deck).Locks with { NoCrop = true, NoMove = true },
            static deck => new SetPictureLocksOperation { Target = PictureOps.Ref(PictureOps.Photo(deck)), Locks = new PictureLocksJson { NoCrop = true, NoMove = true } });
    }

    [TestMethod]
    public void SetImageLinkAndEmbed_AsTheTypedCalls()
    {
        AssertSameBytes(
            static deck => PictureOps.Photo(deck).SetLink(s_link),
            static deck => new SetImageLinkOperation { Target = PictureOps.Ref(PictureOps.Photo(deck)), Link = "cat.png" });

        var files = new MediaOps.Files(new Dictionary<string, byte[]> { ["cat.png"] = PictureDeck.Png(5, 5) });
        AssertSameBytes(
            deck =>
            {
                PictureOps.Photo(deck).SetLink(s_link);
                _ = deck.Images.EmbedLinkedImages(files, keepLink: true);
            },
            static deck => new EmbedLinkedImagesOperation { KeepLink = true },
            static deck => PictureOps.Photo(deck).SetLink(s_link),
            new ApplyOptions { Resources = files });
    }

    [TestMethod]
    public void RemoveUnusedImages_AsTheTypedCall()
    {
        AssertSameBytes(
            static deck => _ = deck.Images.RemoveUnused(),
            static deck => new RemoveUnusedImagesOperation(),
            static deck => _ = deck.Images.Add(PictureDeck.Png(7, 7)));
    }

    private static void AssertSameCrop(Action<PictureFrame> typed, Func<CropImageOperation, CropImageOperation> operation)
    {
        // Each starts from a picture that is cropped already, so that resetting and fitting have something to change.
        static void Prepare(Presentation deck)
        {
            PictureOps.Photo(deck).SetCrop(new CropInsets(new Ratio(5_000), new Ratio(5_000), Ratio.Zero, Ratio.Zero));
        }

        AssertSameBytes(
            deck => typed(PictureOps.Photo(deck)),
            deck => operation(new CropImageOperation { Target = PictureOps.Ref(PictureOps.Photo(deck)) }),
            Prepare);
    }

    private static void AssertSameBytes(Action<Presentation> typed, Func<Presentation, DeckOperation> operation, Action<Presentation>? prepare = null, ApplyOptions? options = null)
    {
        using Presentation first = ObjectDecks.Load(s_deck);
        using Presentation second = ObjectDecks.Load(s_deck);
        prepare?.Invoke(first);
        prepare?.Invoke(second);
        byte[] before = ObjectDecks.Save(first);
        CollectionAssert.AreEqual(before, ObjectDecks.Save(second));

        typed(first);
        _ = PictureOps.Kit.Apply(second, options ?? ApplyOptions.Default, operation(second)).Applied();

        CollectionAssert.AreEqual(ObjectDecks.Save(first), ObjectDecks.Save(second));
    }

    private static byte[] CreateDeck()
    {
        using var deck = PictureDeck.Create();
        PictureFrame frame = deck.Shapes.AddPicture(deck.Presentation.Images.Add(s_picture).Reference);
        frame.Name = "Photo";
        _ = deck.Placeholder(PlaceholderType.Object, PictureDeck.Box(1_000_000, 1_000_000, 3_000_000, 2_000_000));
        _ = deck.Placeholder(PlaceholderType.Picture, PictureDeck.Box(5_000_000, 1_000_000, 3_000_000, 2_000_000));
        return ObjectDecks.Save(deck.Presentation);
    }

    private static JsonSchemaValidator Validator(string name)
    {
        Assert.IsTrue(AgentSchemas.TryGetText(name, out string? text), name);
        return JsonSchemaValidator.Create(JsonElement.Parse(text));
    }

    private static ImageSourceSpecJson Source(int width, int height)
    {
        return PictureOps.Source(width, height);
    }

    private static BoundsJson Box(long x, long y, long width, long height)
    {
        return new BoundsJson { X = LengthJson.FromEmu(x), Y = LengthJson.FromEmu(y), Width = LengthJson.FromEmu(width), Height = LengthJson.FromEmu(height) };
    }
}
