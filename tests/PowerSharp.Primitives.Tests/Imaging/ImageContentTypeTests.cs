// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ImageContentTypeTests
{
    // The FR-IMG-175 tables, in order.
    public static IEnumerable<object[]> SpecTable
    {
        get
        {
            yield return [ImageFormat.Png, "image/png", "png"];
            yield return [ImageFormat.Jpeg, "image/jpeg", "jpeg"];
            yield return [ImageFormat.Gif, "image/gif", "gif"];
            yield return [ImageFormat.Bmp, "image/bmp", "bmp"];
            yield return [ImageFormat.Tiff, "image/tiff", "tiff"];
            yield return [ImageFormat.Icon, "image/x-icon", "ico"];
            yield return [ImageFormat.Emf, "image/x-emf", "emf"];
            yield return [ImageFormat.Wmf, "image/x-wmf", "wmf"];
            yield return [ImageFormat.Svg, "image/svg+xml", "svg"];
            yield return [ImageFormat.WebP, "image/webp", "webp"];
            yield return [ImageFormat.Avif, "image/avif", "avif"];
            yield return [ImageFormat.Heic, "image/heic", "heic"];
            yield return [ImageFormat.JpegXl, "image/jxl", "jxl"];
            yield return [ImageFormat.JpegXr, "image/vnd.ms-photo", "wdp"];
            yield return [ImageFormat.Pict, "image/pict", "pict"];
        }
    }

    public static string CaseName(System.Reflection.MethodInfo method, object[] data)
    {
        return method.Name + " (" + data[0] + ")";
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    [DynamicData(nameof(SpecTable), DynamicDataDisplayName = nameof(CaseName))]
    public void GetContentType_ListedFormat_ReturnsTheSpecMediaType(ImageFormat format, string contentType, string extension)
    {
        Assert.IsNotNull(extension);
        Assert.AreEqual(contentType, ImageSniffer.GetContentType(format));
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    [DynamicData(nameof(SpecTable), DynamicDataDisplayName = nameof(CaseName))]
    public void GetFileExtension_ListedFormat_ReturnsTheSpecExtension(ImageFormat format, string contentType, string extension)
    {
        Assert.IsNotNull(contentType);
        Assert.AreEqual(extension, ImageSniffer.GetFileExtension(format));
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    public void GetContentType_UnlistedFormats_UseTheClosestMediaTypeAndOwnExtension()
    {
        Assert.AreEqual("image/x-icon", ImageSniffer.GetContentType(ImageFormat.Cursor));
        Assert.AreEqual("cur", ImageSniffer.GetFileExtension(ImageFormat.Cursor));
        Assert.AreEqual("image/bmp", ImageSniffer.GetContentType(ImageFormat.Dib));
        Assert.AreEqual("dib", ImageSniffer.GetFileExtension(ImageFormat.Dib));
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    public void GetContentType_UnknownAndOutOfRangeValues_AreOctetStream()
    {
        foreach (ImageFormat format in new[] { ImageFormat.Unknown, (ImageFormat)18, (ImageFormat)(-1), (ImageFormat)int.MaxValue })
        {
            Assert.AreEqual("application/octet-stream", ImageSniffer.GetContentType(format));
            Assert.AreEqual("bin", ImageSniffer.GetFileExtension(format));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    public void GetFileExtension_EveryFormat_IsLowerCaseWithoutDotAndUnique()
    {
        HashSet<string> seen = [];
        foreach (ImageFormat format in Enum.GetValues<ImageFormat>())
        {
            string extension = ImageSniffer.GetFileExtension(format);

            Assert.IsFalse(string.IsNullOrEmpty(extension), format.ToString());
            Assert.AreEqual(extension.ToLowerInvariant(), extension, format.ToString());
            Assert.IsFalse(extension.Contains('.'), format.ToString());
            Assert.IsTrue(seen.Add(extension), format + " repeats " + extension);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    public void GetContentType_EveryFormat_IsALowerCaseMediaType()
    {
        foreach (ImageFormat format in Enum.GetValues<ImageFormat>())
        {
            string contentType = ImageSniffer.GetContentType(format);

            Assert.AreEqual(contentType.ToLowerInvariant(), contentType, format.ToString());
            Assert.IsTrue(contentType.StartsWith("image/", StringComparison.Ordinal) || format == ImageFormat.Unknown, format.ToString());
            Assert.AreEqual(1, contentType.Count(c => c == '/'), format.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    public void GetContentType_DetectedFixture_RoundTripsWithItsExtension()
    {
        foreach ((string name, byte[] bytes, ImageFormat expected) in ImageFixtures.Valid())
        {
            ImageFormat format = ImageSniffer.DetectFormat(bytes);

            Assert.AreEqual(expected, format, name);
            Assert.AreEqual(ImageSniffer.GetContentType(expected), ImageSniffer.GetContentType(format), name);
            Assert.AreNotEqual("application/octet-stream", ImageSniffer.GetContentType(format), name);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-175")]
    public void GetContentType_SameInputTwice_ReturnsTheSameInstance()
    {
        Assert.AreSame(ImageSniffer.GetContentType(ImageFormat.Png), ImageSniffer.GetContentType(ImageFormat.Png));
        Assert.AreSame(ImageSniffer.GetFileExtension(ImageFormat.Png), ImageSniffer.GetFileExtension(ImageFormat.Png));
    }
}
