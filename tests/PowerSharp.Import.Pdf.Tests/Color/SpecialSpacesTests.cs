// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Color;

/// <summary>Tests of the special spaces and of the twelve color operators (T31.08.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-143")]
[Requirement("FR-IMP-144")]
[Requirement("FR-IMP-145")]
[Requirement("FR-IMP-146")]
public sealed class SpecialSpacesTests
{
    // Object 5 is the tint transform to RGB: from white to orange.
    private const string Tint = "<< /FunctionType 2 /Domain [0 1] /C0 [1 1 1] /C1 [1 0.6 0] /N 1 >>";

    private static PdfColorSpace? Read(PdfTestDocument document, string space)
    {
        var reader = new ColorSpaceReader(document.Document, new FunctionReader(document.Store, document.Document.Streams));
        return reader.Read(document.Context.Parse(space), document.Document.Pages.Pages.Single().Resources);
    }

    private static PdfTestDocument Open(string content = "", string resources = "", params (string Text, byte[]? Data)[] more)
    {
        return PdfTestDocument.Page(content, resources, null, [(Tint, null), .. more]);
    }

    // The state after a content stream.
    private static GraphicsState Run(string content, string resources = "", int skipped = 0, params (string Text, byte[]? Data)[] more)
    {
        using PdfTestDocument document = Open(content, resources, more);
        var interpreter = new ContentInterpreter(document.Document);
        _ = interpreter.Interpret(document.Document.Pages.Pages.Single());
        Assert.AreEqual(skipped, document.Count("PS3107"));
        return interpreter.State;
    }

    [TestMethod]
    public void Indexed_LooksUpColors()
    {
        using PdfTestDocument document = Open(string.Empty, string.Empty, ("<< >>", [9, 8, 7, 6, 5, 4]));
        PdfColorSpace space = Read(document, "[/Indexed /DeviceRGB 1 <0A0B0CFFFEFD>]")!;
        Assert.AreEqual(new PdfRgb(10, 11, 12), space.ToRgb([0]));
        Assert.AreEqual(new PdfRgb(255, 254, 253), space.ToRgb([1]));
        double[] beyond = [7];
        space.Clamp(beyond);
        Assert.AreEqual(1, beyond[0]);
        Assert.AreEqual(new PdfRgb(255, 254, 253), space.ToRgb([99]));
        Assert.AreEqual(new PdfRgb(6, 5, 4), Read(document, "[/Indexed /DeviceRGB 1 6 0 R]")!.ToRgb([1]), "A stream.");
        Assert.AreEqual(0, document.Count("PS3104"));

        // The table of a Lab base is spread over its ranges: 50 percent, a* and b* of 0 are bytes of 127.5, so the gray is near.
        PdfRgb gray = Read(document, "[/Indexed [/Lab << /WhitePoint [0.9642 1 0.8249] >>] 0 <808080>]")!.ToRgb([0]);
        Assert.AreEqual(119, gray.G, 2);
    }

    [TestMethod]
    [DataRow("[/Indexed /DeviceRGB 2 <0A0B0C>]", 3)]
    [DataRow("[/Indexed /DeviceGray 300 <00>]", 256)]
    [DataRow("[/Indexed /DeviceGray -1 <05>]", 1)]
    [DataRow("[/Indexed /DeviceGray 0]", 1)]
    public void DamagedTables_AreFilledWithZeros(string text, int colors)
    {
        using PdfTestDocument document = Open();
        var space = (IndexedSpace)Read(document, text)!;
        Assert.AreEqual(colors, space.Palette.Length);
        Assert.AreEqual(1, document.Count("PS3104"));
    }

    [TestMethod]
    public void Separation_UsesTheTintTransform()
    {
        using PdfTestDocument document = Open();
        PdfColorSpace space = Read(document, "[/Separation /Orange /DeviceRGB 5 0 R]")!;
        Assert.AreEqual(new PdfRgb(255, 153, 0), space.ToRgb([1]));
        Assert.AreEqual(new PdfRgb(255, 204, 128), space.ToRgb([0.5]));
        Assert.AreEqual(1.0, space.CreateInitial().Single());

        PdfColorSpace all = Read(document, "[/Separation /All /DeviceRGB 5 0 R]")!;
        Assert.AreEqual(new PdfRgb(191, 191, 191), all.ToRgb([0.25]));
        Assert.IsFalse(all.PaintsNothing);
        Assert.IsTrue(Read(document, "[/Separation /None /DeviceRGB 5 0 R]")!.PaintsNothing);
        Assert.AreEqual(0, document.Count("PS3104"));

        // Without a usable function the tint is a gray.
        Assert.AreEqual(new PdfRgb(191, 191, 191), Read(document, "[/Separation /Orange /DeviceCMYK 5 0 R]")!.ToRgb([0.25]));
        Assert.AreEqual(1, document.Count("PS3104"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<< /Subtype /NChannel /Colorants << /A [/Separation /A /DeviceRGB 5 0 R] >> /Process << /ColorSpace /DeviceCMYK >> >>")]
    public void DeviceN_UsesTheTintTransform(string attributes)
    {
        using PdfTestDocument document = Open(
            string.Empty, string.Empty, ("<< /FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1] >>", "{ 0.2 }"u8.ToArray()));
        PdfColorSpace space = Read(document, $"[/DeviceN [/A /None] /DeviceRGB 6 0 R {attributes}]")!;
        Assert.AreEqual(2, space.Components);
        Assert.AreEqual(new PdfRgb(255, 128, 51), space.ToRgb([1, 0.5]));
        Assert.IsTrue(Read(document, "[/DeviceN [/None /None] /DeviceRGB 6 0 R]")!.PaintsNothing);
        Assert.IsNull(Read(document, $"[/DeviceN [{string.Concat(Enumerable.Repeat("/A ", 33))}] /DeviceRGB 6 0 R]"));
        Assert.IsNull(Read(document, "[/DeviceN [] /DeviceRGB 6 0 R]"));
    }

    [TestMethod]
    [DataRow("/Missing")]
    [DataRow("/Loop")]
    [DataRow("[/Unknown 1]")]
    [DataRow("[/Indexed /Pattern 1 <00>]")]
    [DataRow("[/Indexed [/Indexed /DeviceGray 1 <0001>] 1 <0001>]")]
    [DataRow("[/Pattern /Pattern]")]
    [DataRow("[]")]
    [DataRow("5")]
    public void UnusableSpaces_AreNone(string space)
    {
        using PdfTestDocument document = Open(string.Empty, "/ColorSpace << /Loop /Loop >>");
        Assert.IsNull(Read(document, space));
    }

    [TestMethod]
    [DataRow("0.5 G", "808080", PdfColorSpaceKind.DeviceGray)]
    [DataRow("1 0 0.2 RG", "FF0033", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("0 1 0 0 K", "FF00FF", PdfColorSpaceKind.DeviceCmyk)]
    [DataRow("9 -9 0 RG", "FF0000", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("/DeviceRGB CS", "000000", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("/DeviceCMYK CS", "000000", PdfColorSpaceKind.DeviceCmyk)]
    [DataRow("/DeviceRGB CS 0 1 0 SC", "00FF00", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("/DeviceRGB CS 0 1 0 SCN", "00FF00", PdfColorSpaceKind.DeviceRgb)]
    [DataRow("/Sep CS", "FF9900", PdfColorSpaceKind.Tint)]
    [DataRow("/Sep CS 0 SCN", "FFFFFF", PdfColorSpaceKind.Tint)]
    [DataRow("/Idx CS", "010203", PdfColorSpaceKind.Indexed)]
    [DataRow("/Idx CS 1 SC", "040506", PdfColorSpaceKind.Indexed)]
    [DataRow("/Idx CS 9 SC", "040506", PdfColorSpaceKind.Indexed)]
    public void Operators_SetSpaceAndColor(string content, string expected, object kind)
    {
        const string Resources = "/ColorSpace << /Sep [/Separation /Orange /DeviceRGB 5 0 R] /Idx [/Indexed /DeviceRGB 1 <010203040506>] >>";
        GraphicsState state = Run(content, Resources);
        Assert.AreEqual(expected, Hex(state.Stroke));
        Assert.AreEqual((PdfColorSpaceKind)kind, state.StrokeSpace.Kind);
        Assert.AreEqual("000000", Hex(state.Fill), "Lines and areas have their own colors.");
        Assert.AreEqual(PdfColorSpaceKind.DeviceGray, state.FillSpace.Kind);

        state = Run(Lower(content), Resources);
        Assert.AreEqual(expected, Hex(state.Fill));
        Assert.AreEqual((PdfColorSpaceKind)kind, state.FillSpace.Kind);
        Assert.AreEqual("000000", Hex(state.Stroke));
    }

    [TestMethod]
    [DataRow("/Missing cs")]
    [DataRow("1 1 sc")]
    [DataRow("/P scn")]
    [DataRow("/Pattern cs 1 scn")]
    [DataRow("/Pattern cs /Missing scn")]
    [DataRow("/Pattern cs 1 /Uncolored scn")]
    public void OperatorsThatDoNotFit_ChangeNothing(string content)
    {
        GraphicsState state = Run(
            "0.2 g " + content, "/Pattern << /Uncolored 6 0 R >>", skipped: 1, ("<< /PatternType 1 /PaintType 2 >>", []));
        Assert.AreEqual(content.StartsWith("/Pattern", StringComparison.Ordinal) ? "000000" : "333333", Hex(state.Fill));
    }

    [TestMethod]
    public void Patterns_AreLookedUp()
    {
        const string Resources = "/Pattern << /Colored 6 0 R /Uncolored 7 0 R /Shaded << /PatternType 2 >> >> /ColorSpace << /U [/Pattern /DeviceRGB] >>";
        (string, byte[]?)[] patterns = [("<< /PatternType 1 /PaintType 1 >>", []), ("<< /PatternType 1 /PaintType 2 >>", [])];

        PdfPaint paint = Run("2 0 0 2 0 0 cm /Pattern cs", Resources, 0, patterns).Fill;
        Assert.IsTrue(paint.IsNone, "Nothing is painted before a pattern is chosen.");

        paint = Run("2 0 0 2 0 0 cm /Pattern cs /Colored scn", Resources, 0, patterns).Fill;
        Assert.IsFalse(paint.IsNone);
        Assert.AreEqual(6, paint.Pattern!.Reference!.ObjectNumber);
        Assert.AreEqual(Import.Pdf.Document.PdfMatrix.Identity, paint.Pattern.BaseMatrix, "The matrix of the page, not the current one.");

        paint = Run("/U cs 1 0 0 /Uncolored scn", Resources, 0, patterns).Fill;
        Assert.AreEqual(new PdfRgb(255, 0, 0), paint.Pattern!.Color);
        Assert.AreEqual(7, paint.Pattern.Reference!.ObjectNumber);

        paint = Run("/Pattern CS /Shaded SCN", Resources, 0, patterns).Stroke;
        Assert.IsInstanceOfType<PdfDictionary>(paint.Pattern!.Definition);
        Assert.IsNull(paint.Pattern.Reference);
    }

    private static string Lower(string content)
    {
        string[] words = content.Split(' ');
        return string.Join(' ', words.Select(static word => word is "G" or "RG" or "K" or "CS" or "SC" or "SCN" ? word.ToLowerInvariant() : word));
    }

    private static string Hex(PdfPaint paint)
    {
        return Convert.ToHexString([paint.Color.R, paint.Color.G, paint.Color.B]);
    }
}
