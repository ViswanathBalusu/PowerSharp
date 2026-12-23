# Pictures

How to add, crop, link and compress pictures. The blocks below are one program; `photoPath` is a PNG file of your own.

## Adding a picture

An image is added to the presentation once and then placed in any number of frames. Identical bytes are stored once. Without bounds the frame has the natural size of the image; `Cover` fills the box and crops what does not fit, keeping the focal point in view (fractions of the width and height from the top left); `Contain` shows the whole image inside the box.

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
PresentationImage photo = presentation.Images.AddFile(photoPath);

var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(400), Length.FromPoints(300));
PictureFrame natural = slide.Shapes.Shapes.AddPicture(photo.Reference);
PictureFrame covering = slide.Shapes.Shapes.AddPicture(photo.Reference, box, PictureFit.Cover, new FocalPoint(0.5, 0.2));
PictureFrame contained = slide.Shapes.Shapes.AddPicture(photo.Reference, box, PictureFit.Contain);
```

## Picture placeholders

`InsertPicture` puts a picture into a placeholder of the slide. The frame takes the place of the placeholder and stays linked to it, so that it follows the layout.

```csharp
SlideLayout withPicture = presentation.Layouts.First(layout => layout.Shapes.Shapes.Any(shape => shape.Placeholder?.Type == PlaceholderType.Picture));
Slide captioned = presentation.Slides.Add(withPicture);
Shape placeholder = captioned.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderType.Picture);
PictureFrame inPlaceholder = captioned.Shapes.Shapes.InsertPicture(placeholder, photo.Reference);
```

## Crops

Crops change what the frame shows and never the stored pixels. Ratios are in 1/100000, so `new Ratio(10_000)` is 10 percent. `ResetSize` gives a frame the natural size of its image again.

```csharp
covering.CropToFill(FocalPoint.Center);
covering.CropToAspectRatio(16.0 / 9);
covering.SetCrop(new CropInsets(new Ratio(10_000), Ratio.Zero, new Ratio(10_000), Ratio.Zero));
covering.CropToShape(PresetShape.Ellipse);
contained.CropToFit();
covering.ResetCrop();
natural.ResetSize(ResetSizeMode.NaturalSizeFitToSlide);
```

## SVG with a fallback

An SVG picture is stored with a raster image for applications that cannot show SVG. Give the raster yourself, as here, or pass an image processing service in `AddSvgOptions` to have it rendered; with neither, the fallback is a transparent pixel and PS1413 is reported.

```csharp
var svg = SvgImage.FromText("<svg xmlns='http://www.w3.org/2000/svg' width='80' height='80'><circle cx='40' cy='40' r='30' fill='teal'/></svg>");
SvgImagePair pair = presentation.Images.AddSvg(svg, new AddSvgOptions(Fallback: File.ReadAllBytes(photoPath)));
PictureFrame vector = slide.Shapes.Shapes.AddPicture(pair.Fallback.Reference, box);
vector.Fill = vector.Fill with { Blip = presentation.Images.CreateBlip(pair.Svg) };
```

## Linked images

A link is kept beside the embedded image. PowerSharp never opens a link by itself: `EmbedLinkedImages` reads only through the resolver that you give, so you decide what may be read.

```csharp
var link = new Uri("https://example.com/photo.png");
covering.SetLink(link);
IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent>
{
    [link] = new ResourceContent(_ => new(File.OpenRead(photoPath)), Length: null, MediaType: "image/png"),
});
IReadOnlyList<LinkedImageResult> embedded = presentation.Images.EmbedLinkedImages(resolver);
```

## Compression

`CompressImages` reduces images to the resolution that their frames need and deletes cropped areas. It changes the presentation; to compress only the saved file, give the compression options to the save. `RemoveUnused` drops images that nothing shows.

```csharp
CompressionReport report = presentation.CompressImages(new PictureCompressionOptions(PictureResolution.Ppi150));
int removed = presentation.Images.RemoveUnused();
```

## The same changes as operations

Agents and tools use operations. An operation addresses a shape by its reference. The picture operations are `addPicture`, `replaceImage`, `cropImage`, `scalePicture`, `setPictureLocks`, `embedLinkedImages`, `setImageLink`, `compressImages` and `removeUnusedImages`; their schemas are in [the published schemas](../agents/schemas/README.md).

```csharp
string target = ElementRef.Of(contained).ToString();
ApplyResult result = presentation.Apply(
[
    new CropImageOperation { Target = target, Mode = CropMode.Fill },
    new SetPictureLocksOperation { Target = target, Locks = new PictureLocksJson { NoChangeAspect = true } },
]);
```
