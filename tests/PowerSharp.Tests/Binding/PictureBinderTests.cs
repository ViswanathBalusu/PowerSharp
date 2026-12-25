// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Binding;
using PowerSharp.Enhancements;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Binding;

/// <summary>Images for pictures and picture placeholders (T40.08.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-044")]
[Requirement("FR-ENH-047")]
public sealed class PictureBinderTests
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"></svg>";

    private static PictureFrame AddPicture(Presentation deck, string name)
    {
        ImageReference image = deck.Images.Add(PictureDeck.Png(10, 10)).Reference;
        PictureFrame picture = deck.Slides[0].Shapes.Shapes.AddPicture(image, BindingDecks.Box);
        picture.Transform = InBox();
        picture.Name = name;
        return picture;
    }

    // Adding a picture keeps the proportions of its image, so the frame is set afterwards.
    private static DeclaredTransform InBox()
    {
        return new DeclaredTransform(new Point2D(BindingDecks.Box.X, BindingDecks.Box.Y), new Size2D(BindingDecks.Box.Width, BindingDecks.Box.Height), null, null, null);
    }

    private static string Data(byte[] image, string type = "png")
    {
        return "{ \"logo\": \"data:image/" + type + ";base64," + Convert.ToBase64String(image) + "\" }";
    }

    private static string Crop(PictureFrame picture)
    {
        return picture.Fill.SourceRect is not { IsNone: false } rect
            ? "none"
            : string.Join(' ', new[] { rect.Left, rect.Top, rect.Right, rect.Bottom }.Select(static side => side.Percent.ToString("0.##", CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    public void ADataUri_BecomesTheImage()
    {
        using Presentation deck = BindingDecks.Create();
        PictureFrame picture = AddPicture(deck, "Logo bind:logo");
        ImageReference? before = picture.Image;

        _ = BindingDecks.Bind(deck, "{ \"logo\": \"" + BindingDecks.Png + "\" }");

        Assert.AreNotEqual(before, picture.Image);
        Assert.AreEqual("Logo", picture.Name);
        CollectionAssert.AreEqual(Convert.FromBase64String(BindingDecks.Png[(BindingDecks.Png.IndexOf(',', StringComparison.Ordinal) + 1)..]), deck.Images.Find(picture.Image!.Value.Id)!.ReadAllBytes().ToArray());
    }

    [TestMethod]
    [DataRow("jpeg")]
    [DataRow("svg+xml")]
    public void OtherFormats_AreTakenByTheirBytes(string type)
    {
        using Presentation deck = BindingDecks.Create();
        PictureFrame picture = AddPicture(deck, "bind:logo");
        ImageReference? before = picture.Image;

        _ = BindingDecks.Bind(deck, Data(type == "jpeg" ? PictureDeck.Jpeg(20, 10, 1) : Encoding.UTF8.GetBytes(Svg), type));

        Assert.IsTrue(type == "jpeg" ? picture.Image != before : picture.Fill.Blip.SvgImage is not null);
    }

    // The frame is 200 by 100 points, the image is square.
    [TestMethod]
    [DataRow("bind:logo", null, "-50 0 -50 0")]
    [DataRow("bind:logo;fit=contain", BindingPictureFit.Cover, "-50 0 -50 0")]
    [DataRow("bind:logo;fit=cover", null, "0 25 0 25")]
    [DataRow("bind:logo", BindingPictureFit.Cover, "0 25 0 25")]
    [DataRow("bind:logo;fit=stretch", null, "none")]
    public void TheFit_SetsTheCropInTheSameFrame(string marker, BindingPictureFit? fit, string expected)
    {
        using Presentation deck = BindingDecks.Create();
        PictureFrame picture = AddPicture(deck, marker);
        DeclaredTransform? frame = picture.Transform;

        _ = BindingDecks.Bind(deck, Data(PictureDeck.Png(40, 40)), fit is { } given ? new BindOptions { PictureFit = given } : null);

        Assert.AreEqual(expected, Crop(picture));
        Assert.AreEqual(frame, picture.Transform);
    }

    [TestMethod]
    [DataRow("bind:logo", "-50 0 -50 0")]
    [DataRow("bind:logo;fit=cover", "0 25 0 25")]
    [DataRow("bind:logo;fit=stretch", "none")]
    public void APicturePlaceholder_BecomesAPicture(string marker, string expected)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.Shapes.Shapes.Any(static shape => shape.Placeholder?.Type == PlaceholderType.Picture)));
        Shape placeholder = slide.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderType.Picture);
        placeholder.Name = marker;
        placeholder.Transform = InBox();

        BindResult result = BindingDecks.Bind(deck, Data(PictureDeck.Png(40, 40)));

        PictureFrame picture = slide.Shapes.Shapes.OfType<PictureFrame>().Single();
        Assert.AreEqual(PlaceholderType.Picture, picture.Placeholder?.Type);
        Assert.AreEqual(expected, Crop(picture));
        Assert.DoesNotContain("bind:", picture.Name);
        Assert.IsEmpty(result.UnresolvedPaths);
    }

    [TestMethod]
    public void AReference_GoesToTheResolverOfTheCaller()
    {
        using Presentation deck = BindingDecks.Create();
        PictureFrame picture = AddPicture(deck, "bind:logo");
        var resolver = new Resolver();

        _ = BindingDecks.Bind(deck, """{ "logo": "crm:42" }""", new BindOptions { ImageResolver = resolver });

        CollectionAssert.AreEqual((string[])["crm:42"], resolver.Asked.ToArray());
        CollectionAssert.AreEqual(Resolver.Image, deck.Images.Find(picture.Image!.Value.Id)!.ReadAllBytes().ToArray());
    }

    [TestMethod]
    [DataRow("https://example.com/a.png")]
    [DataRow("file:///etc/hosts")]
    [DataRow("/etc/hosts")]
    public void WithoutAResolver_AReferenceIsUnresolved(string reference)
    {
        using Presentation deck = BindingDecks.Create();
        PictureFrame picture = AddPicture(deck, "bind:logo");
        ImageReference? before = picture.Image;

        BindResult result = BindingDecks.Bind(deck, "{ \"logo\": \"" + reference + "\" }");

        Assert.AreEqual("logo", result.UnresolvedPaths.Single().Path);
        Assert.AreEqual((before, "bind:logo"), (picture.Image, picture.Name));
        Assert.Contains("ImageResolver", BindingDecks.Fail(deck, "{ \"logo\": \"" + reference + "\" }", new BindOptions { Unresolved = UnresolvedPolicy.Error }).Single().Message);
    }

    [TestMethod]
    public void NullOrBlank_RemovesThePicture()
    {
        foreach ((string json, BindOptions? options) in ((string, BindOptions?)[])[("""{ "logo": null }""", null), ("{}", new BindOptions { Unresolved = UnresolvedPolicy.Blank })])
        {
            using Presentation deck = BindingDecks.Create();
            _ = AddPicture(deck, "bind:logo");

            _ = BindingDecks.Bind(deck, json, options);

            Assert.IsEmpty(deck.Slides[0].Shapes.Shapes);
        }
    }

    [TestMethod]
    [DataRow("5", "is not an image")]
    [DataRow("\"data:text/plain;base64,QQ==\"", "cannot be used")]
    [DataRow("\"data:image/png,abc\"", "cannot be used")]
    [DataRow("\"data:image/png;base64,***\"", "not valid base64")]
    [DataRow("\"data:image/png;base64,QUJD\"", "not an image that can be used")]
    [DataRow("\"data:image/svg+xml;base64,PHA+PC9wPg==\"", "not an image that can be used")]
    public void DataThatIsNoImage_IsAnError(string value, string message)
    {
        using Presentation deck = BindingDecks.Create();
        _ = AddPicture(deck, "bind:logo");

        Assert.Contains(message, BindingDecks.Fail(deck, "{ \"logo\": " + value + " }").Single().Message);
    }

    [TestMethod]
    public void AnImageWithTooManyPixels_IsAnError()
    {
        using Presentation deck = BindingDecks.Create();
        _ = AddPicture(deck, "bind:logo");
        var options = new BindOptions { Limits = new EnhancementLimits { Resources = new ResourceLimits { MaxImagePixels = 1_000 } } };

        Assert.Contains("too many pixels", BindingDecks.Fail(deck, Data(PictureDeck.Png(100, 100)), options).Single().Message);
    }

    private sealed class Resolver : IBindingImageResolver
    {
        public static byte[] Image { get; } = PictureDeck.Png(7, 7);

        public List<string> Asked { get; } = [];

        public ReadOnlyMemory<byte>? Resolve(string reference)
        {
            Asked.Add(reference);
            return Image;
        }
    }
}
