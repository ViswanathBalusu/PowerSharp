// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Tests.Color;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Color;

/// <summary>Tests of <see cref="IccBasedSpace"/> and <see cref="OutputIntent"/> (T31.08.02): a valid, a broken and a missing profile.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-140")]
[Requirement("FR-IMP-142")]
[Requirement("FR-IMP-506")]
public sealed class IccBasedSpaceTests
{
    private static PdfTestDocument Open(string catalog, string entries, byte[] profile)
    {
        return PdfTestDocument.Open(
            null, ($"<< /Type /Catalog /Pages 2 0 R {catalog} >>", null), ("<< /Type /Pages /Kids [] >>", null), ($"<< {entries} >>", profile));
    }

    private static PdfColorSpace? Read(PdfTestDocument document, string space = "[/ICCBased 3 0 R]")
    {
        var reader = new ColorSpaceReader(document.Document, new FunctionReader(document.Store, document.Document.Streams));
        return reader.Read(document.Context.Parse(space), PdfDictionary.Empty);
    }

    // The profile of sRGB with the red and green colorants swapped: the bytes of the two tag signatures are exchanged.
    private static byte[] SwappedProfile()
    {
        byte[] data = IccProfile.SrgbV2.Data.ToArray();
        int red = data.AsSpan().IndexOf("rXYZ"u8);
        int green = data.AsSpan().IndexOf("gXYZ"u8);
        (data[red], data[green]) = (data[green], data[red]);
        return data;
    }

    [TestMethod]
    public void AValidProfile_Converts()
    {
        using PdfTestDocument document = Open(string.Empty, "/N 3 /Alternate /DeviceGray", SwappedProfile());
        var space = (IccBasedSpace)Read(document)!;

        Assert.IsFalse(space.IsDeviceEquivalent);
        Assert.AreEqual(3, space.Components);
        PdfRgb color = space.ToRgb([1, 0, 0]);
        Assert.IsLessThan(3, color.R, "Red is green now.");
        Assert.IsGreaterThan(252, color.G);
        Assert.AreEqual(new PdfRgb(255, 255, 255), space.ToRgb([1, 1, 1]));
        Assert.AreEqual(0, document.Count("PS3104"));
    }

    [TestMethod]
    public void TheProfileOfSrgb_IsLikeTheDevice()
    {
        using PdfTestDocument document = Open(string.Empty, "/N 3", IccProfile.Srgb.Data.ToArray());
        var space = (IccBasedSpace)Read(document)!;
        Assert.IsTrue(space.IsDeviceEquivalent);
        Assert.AreEqual(new PdfRgb(51, 102, 153), space.ToRgb([0.2, 0.4, 0.6]));
    }

    [TestMethod]
    [DataRow("/N 1", PdfColorSpaceKind.DeviceGray)]
    [DataRow("/N 3", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("/N 4", PdfColorSpaceKind.DeviceCmyk)]
    [DataRow("/N 3 /Alternate [/Lab << /WhitePoint [0.9642 1 0.8249] >>]", PdfColorSpaceKind.Lab)]
    [DataRow("/N 3 /Alternate /DeviceGray", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("/N 3 /Alternate /Pattern", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("/Alternate /DeviceCMYK", PdfColorSpaceKind.DeviceCmyk)]
    [DataRow("/N 1 /Alternate [/ICCBased 3 0 R]", PdfColorSpaceKind.DeviceGray)]
    public void ABrokenProfile_FallsBack(string entries, object expected)
    {
        using PdfTestDocument document = Open(string.Empty, entries, "not a profile"u8.ToArray());
        PdfColorSpace? alternate = ((IccBasedSpace)Read(document)!).Alternate;

        // A space that names itself as its alternate is followed until the nesting ends.
        while (alternate is IccBasedSpace inner)
        {
            alternate = inner.Alternate;
        }

        Assert.AreEqual((PdfColorSpaceKind)expected, alternate!.Kind);
    }

    [TestMethod]
    public void AMissingProfile_IsNoSpace()
    {
        using PdfTestDocument document = Open(string.Empty, "/N 2", []);
        Assert.IsNull(Read(document, "[/ICCBased 9 0 R]"));
        Assert.IsNull(Read(document, "[/ICCBased]"));
        Assert.IsNull(Read(document), "Two components have no device space.");
    }

    [TestMethod]
    public void AProfileWithOtherComponents_IsNotUsed()
    {
        using PdfTestDocument document = Open(string.Empty, "/N 1", IccProfile.Srgb.Data.ToArray());
        Assert.IsInstanceOfType<DeviceGraySpace>(((IccBasedSpace)Read(document)!).Alternate);
    }

    [TestMethod]
    public void TheRange_IsUsed()
    {
        using PdfTestDocument document = Open(string.Empty, "/N 3 /Range [0 1 0.5 1 0 0.5]", []);
        PdfColorSpace space = Read(document)!;
        double[] color = [2, 0, 1];
        space.Clamp(color);
        Assert.AreEqual("1 0.5 0.5", string.Join(' ', Array.ConvertAll(color, static value => value.ToString(System.Globalization.CultureInfo.InvariantCulture))));

        using PdfTestDocument damaged = Open(string.Empty, "/N 3 /Range [1 0 0 1 0 1]", []);
        Assert.AreEqual((0.0, 1.0), Read(damaged)!.RangeOf(0));
        Assert.AreEqual(1, damaged.Count("PS3104"));
    }

    [TestMethod]
    public void AnOutputIntentThatCannotBeUsed_LeavesTheFormula()
    {
        // The first has no profile, the second one that is broken, and the third one of RGB.
        const string Intents = "/OutputIntents [<< /S /GTS_PDFX >> << /DestOutputProfile 3 0 R >> 5]";
        using PdfTestDocument document = Open(Intents, "/N 4", "broken"u8.ToArray());
        Assert.IsNull(OutputIntent.FindCmyk(document.Document));
        Assert.AreSame(DeviceCmykSpace.Instance, Read(document, "/DeviceCMYK"));

        using PdfTestDocument rgb = Open(Intents, "/N 3", IccProfile.Srgb.Data.ToArray());
        Assert.IsNull(OutputIntent.FindCmyk(rgb.Document));
    }

    [TestMethod]
    public void AValidCmykProfile_Converts()
    {
        using PdfTestDocument document = Open(string.Empty, "/N 4 /Alternate /DeviceCMYK", IccTestLut.Printer("CMYK", 4, 6, wide: true));
        var space = (IccBasedSpace)Read(document)!;

        Assert.IsNotNull(space.Transform, "The profile is used and not its alternate.");
        Assert.AreEqual(4, space.Components);
        AssertPrinter(space);
        Assert.AreEqual(0, document.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("/N 4")]
    [DataRow("")]
    public void AnOutputIntentWithACmykProfile_DrivesDeviceCmyk(string entries)
    {
        const string Intents = "/OutputIntents [<< /S /GTS_PDFX >> << /S /GTS_PDFX /DestOutputProfile 3 0 R >>]";
        using PdfTestDocument document = Open(Intents, entries, IccTestLut.Printer("CMYK", 4, 6, wide: true));

        AssertPrinter(Read(document, "/DeviceCMYK")!);
        AssertPrinter(Read(document, "[/DeviceCMYK]")!);
        Assert.IsInstanceOfType<DeviceRgbSpace>(Read(document, "/DeviceRGB"));
    }

    // The printer of the profile: its paper is white, its cyan is the dull blue of the table and not the pure one of the formula, and its black ink is dark.
    private static void AssertPrinter(PdfColorSpace space)
    {
        Assert.AreEqual(new PdfRgb(255, 255, 255), space.ToRgb([0, 0, 0, 0]));
        PdfRgb cyan = space.ToRgb([1, 0, 0, 0]);
        Assert.IsLessThan(200, cyan.G);
        Assert.IsGreaterThan(cyan.G, cyan.B);
        Assert.IsLessThan(cyan.G, cyan.R);
        PdfRgb black = space.ToRgb([0, 0, 0, 1]);
        Assert.IsLessThan(80, black.G);
    }

    [TestMethod]
    public void AnOutputIntent_ReplacesTheFormula()
    {
        // Another space of four components stands for a CMYK profile: the first tint is red.
        var function = new ExponentialRed();
        var intent = new TintSpace(4, TintColorants.Named, DeviceRgbSpace.Instance, new FunctionCache(function));
        Assert.AreEqual(new PdfRgb(255, 0, 0), new DeviceCmykSpace(intent).ToRgb([1, 0, 0, 0]));
        Assert.AreEqual(new PdfRgb(0, 255, 255), DeviceCmykSpace.Instance.ToRgb([1, 0, 0, 0]));
    }

    private sealed class ExponentialRed() : PdfFunction([0, 1, 0, 1, 0, 1, 0, 1], null, 3)
    {
        protected override bool TryCompute(ReadOnlySpan<double> inputs, Span<double> outputs)
        {
            outputs.Clear();
            outputs[0] = inputs[0];
            return true;
        }
    }
}
