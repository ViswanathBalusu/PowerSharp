// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Tests.Materialization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Effects;

/// <summary>
/// The golden results of every image effect (T10.11.07, TR-FMT-009). The pixels are kept as hashes, which CI compares on every platform; the formulas
/// themselves are checked with computed values by the tests of the kernels.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-FMT-009")]
[Requirement("FR-FMT-172")]
public sealed class ImageEffectGoldenTests
{
    private const int Size = 48;
    private static readonly ColorF s_red = new(0.75f, 0.1f, 0.05f, 1);
    private static readonly ColorF s_blue = new(0.1f, 0.3f, 0.9f, 0.8f);

    public static IEnumerable<(string Name, string Hash)> Goldens =>
    [
        ("alphaBiLevel", "B77BE45A369BAD3D"),
        ("alphaCeiling", "E634BF9FBF525093"),
        ("alphaFloor", "D59BDD0DBC7D2A92"),
        ("alphaInv", "0D1E754B7A83ED9A"),
        ("alphaInvColor", "82E79AA799F92803"),
        ("alphaMod", "353E280E03F1CE10"),
        ("alphaModFix", "33AC3D1E591B5DF8"),
        ("alphaRepl", "C5430A3BE126036F"),
        ("biLevel", "1931F5334EDC30C1"),
        ("blur", "B39D636F338E0D2E"),
        ("blurGrow", "7F9E5FD68BB5AC24"),
        ("clrChange", "6FA794B6EC24A636"),
        ("clrRepl", "FF49C66FEB53015A"),
        ("duotone", "A55A0285E7B5FE93"),
        ("fillOverlayMult", "44B19B15A9FA6764"),
        ("fillOverlayScreen", "7DCFAEEE244799FE"),
        ("grayscl", "5F11CB7816782BA3"),
        ("hsl", "D2BE3E022720EA3A"),
        ("lum", "A9DF654B5FDCFF3F"),
        ("lumLow", "215936155F9F0D48"),
        ("tint", "6E0321D0DE0E613D"),
    ];

    [TestMethod]
    [DynamicData(nameof(Goldens))]
    public void Effect_HasTheSamePixelsOnEveryPlatform(string name, string hash)
    {
        ImageEffect effect = Create(name);
        EffectContext context = EffectContext.None with { BlurPixelsPerPoint = 1.5f, OverlayPaint = (_, size) => Ramp(size) };

        using RasterImage noise = MaterializerPipelineTests.Noise(Size, Size);
        using RasterImage result = ImageEffectKernels.Apply([effect], Clone(noise), context, CancellationToken.None);

        Assert.AreEqual(hash, Convert.ToHexString(SHA256.HashData(Copy(result)))[..16]);
    }

    [TestMethod]
    public void Goldens_HaveEveryEffect()
    {
        var effects = new HashSet<Type>();
        foreach ((string name, string _) in Goldens)
        {
            _ = effects.Add(Create(name).GetType());
        }

        int declared = 0;
        foreach (Type type in typeof(ImageEffect).Assembly.GetTypes())
        {
            declared += type.IsSubclassOf(typeof(ImageEffect)) && !type.IsAbstract ? 1 : 0;
        }

        Assert.HasCount(declared, effects);
    }

    /// <summary>Copies an image.</summary>
    internal static RasterImage Clone(RasterImage image)
    {
        var copy = RasterImage.Create(image.Width, image.Height, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y).CopyTo(copy.GetRowSpan(y));
        }

        return copy;
    }

    /// <summary>Gets the pixels of an image without padding.</summary>
    internal static byte[] Copy(RasterImage image)
    {
        byte[] pixels = new byte[image.Width * 4 * image.Height];
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..(image.Width * 4)].CopyTo(pixels.AsSpan(y * image.Width * 4));
        }

        return pixels;
    }

    private static ImageEffect Create(string name)
    {
        return name switch
        {
            "alphaBiLevel" => new AlphaBiLevelEffect(0.4f),
            "alphaCeiling" => new AlphaCeilingEffect(),
            "alphaFloor" => new AlphaFloorEffect(),
            "alphaInv" => new AlphaInverseEffect(),
            "alphaInvColor" => new AlphaInverseEffect(s_red),
            "alphaMod" => new AlphaModulateEffect(ImageEffectChain.Create(new AlphaInverseEffect(), new AlphaModulateFixedEffect(0.6f))),
            "alphaModFix" => new AlphaModulateFixedEffect(0.35f),
            "alphaRepl" => new AlphaReplaceEffect(0.3f),
            "biLevel" => new BiLevelEffect(0.45f),
            "blur" => new BlurImageEffect(4f, false),
            "blurGrow" => new BlurImageEffect(4f, true),
            "clrChange" => new ColorChangeEffect(new ColorF(0, 0, 0, 0), s_blue),
            "clrRepl" => new ColorReplaceEffect(s_blue),
            "duotone" => new DuotoneEffect(s_red, s_blue),
            "fillOverlayMult" => new FillOverlayImageEffect(new PaintId(0), BlendMode.Multiply),
            "fillOverlayScreen" => new FillOverlayImageEffect(new PaintId(0), BlendMode.Screen),
            "grayscl" => new GrayscaleEffect(),
            "hsl" => new HslEffect(Angle.FromDegrees(75), 0.3f, -0.2f),
            "lum" => new LuminanceEffect(0.15f, 0.4f),
            "lumLow" => new LuminanceEffect(-0.2f, -0.3f),
            "tint" => new TintEffect(Angle.FromDegrees(200), 0.45f),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };
    }

    private static RasterImage Ramp(Size2I size)
    {
        var image = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32);
        for (int y = 0; y < size.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < size.Width; x++)
            {
                ((Span<byte>)[(byte)(x * 5), (byte)(y * 5), 90, (byte)(255 - x)]).CopyTo(row[(x * 4)..]);
            }
        }

        return image;
    }
}
