// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Layers;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Transparency;

/// <summary>
/// Tests of the ExtGState registry (T27.05.01, spec 27 FR-PDF-090, FR-PDF-303): dictionaries are interned by <c>/CA</c>, <c>/ca</c>, <c>/BM</c>
/// and <c>/SMask</c>, written in a fixed order, and never carry the transfer, halftone or overprint keys that PDF/A forbids. The expected
/// dictionaries are written by hand from ISO 32000-2 Table 57 and read back with regular expressions, so that no expected value comes from the
/// code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class ExtGStateRegistryTests
{
    // ISO 32000-2 Table 134 (and spec 27 FR-PDF-093): the sixteen blend modes in the order of the BlendMode enumeration.
    private static readonly (BlendMode Mode, string Name)[] s_blendNames =
    [
        (BlendMode.Normal, "Normal"),
        (BlendMode.Multiply, "Multiply"),
        (BlendMode.Screen, "Screen"),
        (BlendMode.Overlay, "Overlay"),
        (BlendMode.Darken, "Darken"),
        (BlendMode.Lighten, "Lighten"),
        (BlendMode.ColorDodge, "ColorDodge"),
        (BlendMode.ColorBurn, "ColorBurn"),
        (BlendMode.HardLight, "HardLight"),
        (BlendMode.SoftLight, "SoftLight"),
        (BlendMode.Difference, "Difference"),
        (BlendMode.Exclusion, "Exclusion"),
        (BlendMode.Hue, "Hue"),
        (BlendMode.Saturation, "Saturation"),
        (BlendMode.Color, "Color"),
        (BlendMode.Luminosity, "Luminosity"),
    ];

    private static readonly string[] s_forbiddenKeys = ["TR", "TR2", "HT", "OP", "op", "OPM", "BG", "BG2", "UCR", "UCR2", "TK", "SA", "AIS", "RI"];

    private static int Request<TRegistry>(TRegistry registry, long? stroking, long? nonStroking)
        where TRegistry : IExtGStateRegistry
    {
        return registry.GetOpacityState(stroking, nonStroking);
    }

    [GeneratedRegex(@"/[A-Za-z0-9]+")]
    private static partial Regex NamePattern();

    // Runs the requests against one registry and returns the numbers they got and the objects written.
    private static (int[] Numbers, WrittenObjects Objects, int StateCount) Run(int pdfAPart, params ExtGStateParameters[] requests)
    {
        int[] numbers = new int[requests.Length];
        int count = 0;
        var objects = WrittenObjects.Capture(writer =>
        {
            ExtGStateRegistry registry = new(writer, pdfAPart);
            for (int index = 0; index < requests.Length; index++)
            {
                numbers[index] = registry.GetState(requests[index]);
            }

            count = registry.StateCount;
        });
        return (numbers, objects, count);
    }

    [TestMethod]
    public void EqualParametersShareOneObject()
    {
        (int[] numbers, WrittenObjects objects, int count) = Run(
            0,
            new ExtGStateParameters(null, 5000),
            new ExtGStateParameters(null, 5000),
            new ExtGStateParameters(5000, 5000),
            new ExtGStateParameters(null, 5000));

        Assert.AreEqual(3, numbers[0]);
        Assert.AreEqual(3, numbers[1]);
        Assert.AreEqual(4, numbers[2]);
        Assert.AreEqual(3, numbers[3]);
        Assert.AreEqual(2, count);
        Assert.AreEqual(2, objects.Count);
        Assert.AreEqual("3,4", string.Join(',', objects.Order));
    }

    [TestMethod]
    public void EveryParameterOfTheKeyDistinguishesStates()
    {
        (int[] numbers, _, int count) = Run(
            0,
            new ExtGStateParameters(5000, 5000),
            new ExtGStateParameters(5001, 5000),
            new ExtGStateParameters(5000, 5001),
            new ExtGStateParameters(5000, 5000, BlendMode.Multiply),
            new ExtGStateParameters(5000, 5000, BlendMode.Screen),
            new ExtGStateParameters(5000, 5000, null, ExtGStateSoftMask.Of(40)),
            new ExtGStateParameters(5000, 5000, null, ExtGStateSoftMask.Of(41)),
            new ExtGStateParameters(5000, 5000, null, ExtGStateSoftMask.None),
            new ExtGStateParameters(null, 5000),
            new ExtGStateParameters(5000, null),
            new ExtGStateParameters(5000, 5000, BlendMode.Normal));

        Assert.AreEqual(11, count);
        Assert.AreEqual("3,4,5,6,7,8,9,10,11,12,13", string.Join(',', numbers));
    }

    [TestMethod]
    public void DictionariesAreWrittenInAFixedOrderWithOnlyTheEntriesThatAreSet()
    {
        (int[] numbers, WrittenObjects objects, _) = Run(
            0,
            new ExtGStateParameters(5000, 2500, BlendMode.Multiply, ExtGStateSoftMask.Of(9)),
            new ExtGStateParameters(null, 5000),
            new ExtGStateParameters(10000, null),
            new ExtGStateParameters(0, 0),
            new ExtGStateParameters(1, 9999),
            new ExtGStateParameters(null, null, BlendMode.Luminosity),
            new ExtGStateParameters(null, null, null, ExtGStateSoftMask.None),
            new ExtGStateParameters(null, null, null, ExtGStateSoftMask.Of(12)));

        Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.25/BM/Multiply/SMask 9 0 R>>", objects[numbers[0]]);
        Assert.AreEqual("<</Type/ExtGState/ca 0.5>>", objects[numbers[1]]);
        Assert.AreEqual("<</Type/ExtGState/CA 1>>", objects[numbers[2]]);
        Assert.AreEqual("<</Type/ExtGState/CA 0/ca 0>>", objects[numbers[3]]);
        Assert.AreEqual("<</Type/ExtGState/CA 0.0001/ca 0.9999>>", objects[numbers[4]]);
        Assert.AreEqual("<</Type/ExtGState/BM/Luminosity>>", objects[numbers[5]]);
        Assert.AreEqual("<</Type/ExtGState/SMask/None>>", objects[numbers[6]]);
        Assert.AreEqual("<</Type/ExtGState/SMask 12 0 R>>", objects[numbers[7]]);
    }

    [TestMethod]
    public void EverySixteenBlendModesIsWrittenWithItsPdfName()
    {
        ExtGStateParameters[] requests = [.. s_blendNames.Select(entry => new ExtGStateParameters(null, null, entry.Mode))];
        (int[] numbers, WrittenObjects objects, int count) = Run(0, requests);

        Assert.AreEqual(16, count);
        for (int index = 0; index < s_blendNames.Length; index++)
        {
            Assert.AreEqual("<</Type/ExtGState/BM/" + s_blendNames[index].Name + ">>", objects[numbers[index]]);
        }
    }

    [TestMethod]
    public void OpacityStatesThroughTheInterfaceAreInternedWithTheOthers()
    {
        int viaInterface = 0;
        int viaState = 0;
        int partialOpacity = 0;
        var objects = WrittenObjects.Capture(writer =>
        {
            ExtGStateRegistry registry = new(writer);
            viaInterface = Request(registry, null, 3000);
            viaState = registry.GetState(new ExtGStateParameters(null, 3000));
            partialOpacity = Request(registry, 3000, null);
        });

        Assert.AreEqual(viaInterface, viaState);
        Assert.AreNotEqual(viaInterface, partialOpacity);
        Assert.AreEqual(2, objects.Count);
        Assert.AreEqual("<</Type/ExtGState/ca 0.3>>", objects[viaInterface]);
        Assert.AreEqual("<</Type/ExtGState/CA 0.3>>", objects[partialOpacity]);
    }

    [TestMethod]
    public void ResourceNamesFollowTheFirstUseInEachScope()
    {
        int first = 0;
        int second = 0;
        string[] pageNames = [];
        string[] formNames = [];
        _ = WrittenObjects.Capture(writer =>
        {
            ExtGStateRegistry registry = new(writer);
            PdfResourceScope page = new();
            PdfResourceScope form = new();
            OpacityStateBinding pageBinding = new(registry, page);
            OpacityStateBinding formBinding = new(registry, form);
            pageNames = [pageBinding.GetName(null, 4000), pageBinding.GetName(2000, 2000), pageBinding.GetName(null, 4000)];
            formNames = [formBinding.GetName(2000, 2000), formBinding.GetName(null, 4000)];
            first = registry.GetOpacityState(null, 4000);
            second = registry.GetOpacityState(2000, 2000);
        });

        Assert.AreEqual("GS1,GS2,GS1", string.Join(',', pageNames));
        Assert.AreEqual("GS1,GS2", string.Join(',', formNames));
        Assert.AreEqual(3, first);
        Assert.AreEqual(4, second);
    }

    [TestMethod]
    public void NoWrittenStateHasATransferHalftoneOrOverprintKey()
    {
        // A grid over every parameter: all sixteen blend modes, the extreme and middle opacities, and each kind of soft mask.
        List<ExtGStateParameters> requests = [];
        long?[] alphas = [null, 0, 1, 5000, 9999, 10000];
        ExtGStateSoftMask?[] masks = [null, ExtGStateSoftMask.None, ExtGStateSoftMask.Of(77)];
        foreach ((BlendMode mode, _) in s_blendNames)
        {
            foreach (long? stroking in alphas)
            {
                foreach (long? nonStroking in alphas)
                {
                    foreach (ExtGStateSoftMask? mask in masks)
                    {
                        ExtGStateParameters request = new(stroking, nonStroking, mode, mask);
                        requests.Add(request);
                        requests.Add(request with { BlendMode = null });
                    }
                }
            }
        }

        requests.RemoveAll(request => request.IsEmpty);
        (_, WrittenObjects objects, int count) = Run(0, [.. requests]);

        Assert.AreEqual(objects.Count, count);
        Assert.IsGreaterThan(100, count);
        HashSet<string> allowed = ["Type", "ExtGState", "CA", "ca", "BM", "SMask", "None", .. s_blendNames.Select(entry => entry.Name)];
        foreach (int number in objects.Order)
        {
            string body = objects[number];
            Assert.StartsWith("<</Type/ExtGState", body, StringComparison.Ordinal);
            foreach (Match name in NamePattern().Matches(body))
            {
                string text = name.Value[1..];
                Assert.IsFalse(s_forbiddenKeys.Contains(text), "Forbidden key /" + text + " in " + body);
                Assert.Contains(text, allowed, "Unexpected name /" + text + " in " + body);
            }
        }
    }

    [TestMethod]
    public void TheSameRequestsGiveTheSameBytes()
    {
        static byte[] Bytes()
        {
            MemoryStream memory = new();
            using (CountingOutput output = new(memory))
            {
                ExtGStateRegistry registry = new(new PdfObjectWriter(output));
                _ = registry.GetState(new ExtGStateParameters(1234, 5678, BlendMode.Overlay, ExtGStateSoftMask.Of(5)));
                _ = registry.GetOpacityState(null, 4000);
                _ = registry.GetState(new ExtGStateParameters(1234, 5678, BlendMode.Overlay, ExtGStateSoftMask.Of(5)));
                output.Flush();
            }

            return memory.ToArray();
        }

        CollectionAssert.AreEqual(Bytes(), Bytes());
    }

    [TestMethod]
    public void PdfA1AllowsOnlyOpaqueNormalStatesWithoutASoftMask()
    {
        (int[] numbers, WrittenObjects objects, int count) = Run(
            1,
            new ExtGStateParameters(10000, 10000),
            new ExtGStateParameters(10000, null, BlendMode.Normal, ExtGStateSoftMask.None),
            new ExtGStateParameters(null, null, null, ExtGStateSoftMask.None));

        Assert.AreEqual(3, count);
        Assert.AreEqual("<</Type/ExtGState/CA 1/ca 1>>", objects[numbers[0]]);
        Assert.AreEqual("<</Type/ExtGState/CA 1/BM/Normal/SMask/None>>", objects[numbers[1]]);
        Assert.AreEqual("<</Type/ExtGState/SMask/None>>", objects[numbers[2]]);

        _ = WrittenObjects.Capture(writer =>
        {
            ExtGStateRegistry registry = new(writer, 1);
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.GetOpacityState(null, 9999));
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.GetOpacityState(0, null));
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.GetState(new ExtGStateParameters(null, null, BlendMode.Multiply)));
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.GetState(new ExtGStateParameters(null, null, null, ExtGStateSoftMask.Of(8))));
            Assert.AreEqual(0, registry.StateCount);
        });
    }

    [TestMethod]
    public void OtherPdfAPartsKeepTransparency()
    {
        foreach (int part in new[] { 0, 2, 3, 4 })
        {
            (int[] numbers, WrittenObjects objects, _) = Run(part, new ExtGStateParameters(5000, 5000, BlendMode.Multiply, ExtGStateSoftMask.Of(6)));
            Assert.AreEqual("<</Type/ExtGState/CA 0.5/ca 0.5/BM/Multiply/SMask 6 0 R>>", objects[numbers[0]]);
        }
    }

    [TestMethod]
    public void InvalidArgumentsAreRefusedBeforeAnythingIsWritten()
    {
        int written = -1;
        _ = WrittenObjects.Capture(writer =>
        {
            ExtGStateRegistry registry = new(writer);
            Assert.ThrowsExactly<ArgumentException>(() => registry.GetOpacityState(null, null));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.GetOpacityState(-1, null));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.GetOpacityState(null, 10001));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.GetState(new ExtGStateParameters(null, null, (BlendMode)16)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => registry.GetState(new ExtGStateParameters(null, null, null, new ExtGStateSoftMask(-1))));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExtGStateSoftMask.Of(0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExtGStateRegistry(writer, -1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ExtGStateRegistry(writer, 5));
            Assert.ThrowsExactly<ArgumentNullException>(() => new ExtGStateRegistry(null!));
            written = registry.StateCount;
        });

        Assert.AreEqual(0, written);
    }

    [TestMethod]
    public void AStateThatIsAlreadyWrittenNeedsNoFreeWriterButANewOneDoes()
    {
        _ = WrittenObjects.Capture(writer =>
        {
            ExtGStateRegistry registry = new(writer);
            int existing = registry.GetOpacityState(null, 5000);
            int open = writer.AllocateObjectNumber();
            _ = writer.BeginObject(open);

            Assert.AreEqual(existing, registry.GetOpacityState(null, 5000));
            Assert.ThrowsExactly<InvalidOperationException>(() => registry.GetOpacityState(null, 6000));
            writer.Values.BeginDictionary();
            writer.Values.EndDictionary();
            writer.EndObject();
        });
    }
}
