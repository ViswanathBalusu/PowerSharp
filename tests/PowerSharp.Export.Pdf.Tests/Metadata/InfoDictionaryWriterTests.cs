// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Metadata;

/// <summary>
/// Tests of the information dictionary (T27.14.01): the mapping of document properties and options to its keys (SR-PDF-004), empty values
/// omitted, dates only from options or properties and never from a clock (FR-PDF-275), the producer default (FR-PDF-276), and the
/// dictionary in classic and packed files with <c>/Info</c> in the trailer. Expected text is written by hand from ISO 32000-2 sections
/// 7.9.4 and 14.3.3.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InfoDictionaryWriterTests
{
    private static readonly DateTimeOffset s_created = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private static readonly DateTimeOffset s_modified = new(2026, 2, 3, 4, 5, 6, new TimeSpan(5, 30, 0));

    private static PdfDocumentPropertyValues Properties()
    {
        return new PdfDocumentPropertyValues
        {
            Title = "Q3 review",
            Creator = "A. Author",
            Subject = "Results",
            Keywords = "sales, q3",
            Application = "PowerPoint",
            Created = s_created,
            Modified = s_modified,
        };
    }

    private static string Written(PdfInformation information, PdfDateForm form = PdfDateForm.Pdf1)
    {
        var written = WrittenObjects.Capture(objects =>
        {
            int number = objects.AllocateObjectNumber();
            Assert.AreEqual(3, number);
            InfoDictionaryWriter.Write(objects, number, information, form);
        });
        return written[3];
    }

    // Mapping ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-270")]
    [Requirement("SR-PDF-004")]
    public void Resolve_FromDocumentProperties_MapsEveryKey()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(null, Properties());

        Assert.AreEqual("Q3 review", information.Title);
        Assert.AreEqual("A. Author", information.Author);
        Assert.AreEqual("Results", information.Subject);
        Assert.AreEqual("sales, q3", information.Keywords);
        Assert.AreEqual("PowerPoint", information.Creator);
        Assert.AreEqual(s_created, information.CreationDate);
        Assert.AreEqual(s_modified, information.ModificationDate);
        Assert.AreEqual(InfoDictionaryWriter.DefaultProducer, information.Producer);
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    [Requirement("SR-PDF-004")]
    public void Write_WithEveryValue_WritesTheKeysInTheOrderOfTheRequirement()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Producer = "Test 1.0" }, Properties());

        Assert.AreEqual(
            "<</Title(Q3 review)/Author(A. Author)/Subject(Results)/Keywords(sales, q3)/Creator(PowerPoint)/Producer(Test 1.0)"
            + "/CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30')>>",
            Written(information));
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void Resolve_WithOptions_PrefersTheOptionOverTheProperty()
    {
        PdfInfoOverrides options = new()
        {
            Title = "Option title",
            Author = "Option author",
            Subject = "Option subject",
            Keywords = "option",
            Creator = "Option app",
            Producer = "Option producer",
            Created = new DateTimeOffset(2020, 5, 6, 7, 8, 9, TimeSpan.Zero),
            Modified = new DateTimeOffset(2021, 6, 7, 8, 9, 10, TimeSpan.Zero),
        };

        Assert.AreEqual(
            "<</Title(Option title)/Author(Option author)/Subject(Option subject)/Keywords(option)/Creator(Option app)/Producer(Option producer)"
            + "/CreationDate(D:20200506070809Z)/ModDate(D:20210607080910Z)>>",
            Written(InfoDictionaryWriter.Resolve(options, Properties())));
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void Resolve_WithSomeOptionsNull_FillsTheRestFromTheProperties()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Title = "Only the title" }, Properties());

        Assert.AreEqual("Only the title", information.Title);
        Assert.AreEqual("A. Author", information.Author);
        Assert.AreEqual(s_created, information.CreationDate);
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void Resolve_WithoutCreator_LeavesCreatorOut()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(null, new PdfDocumentPropertyValues { Title = "T" });

        Assert.IsNull(information.Creator);
        Assert.IsFalse(Written(information).Contains("/Creator", StringComparison.Ordinal));
    }

    // Empty values -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void Resolve_WithEmptyValues_OmitsTheKeys()
    {
        PdfDocumentPropertyValues properties = new() { Title = string.Empty, Creator = null, Subject = string.Empty, Keywords = string.Empty, Application = string.Empty };

        PdfInformation information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Producer = string.Empty }, properties);

        Assert.IsTrue(information.IsEmpty);
        Assert.AreEqual("<<>>", Written(information));
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void Resolve_WithAnEmptyOption_DoesNotFallBackToTheProperty()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Title = string.Empty, Author = string.Empty }, Properties());

        Assert.IsNull(information.Title);
        Assert.IsNull(information.Author);
        Assert.AreEqual("Results", information.Subject);
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void Write_OmitsEmptyStringsGivenDirectly()
    {
        PdfInformation information = new() { Title = string.Empty, Author = "A" };

        Assert.AreEqual("<</Author(A)>>", Written(information));
    }

    // Dates -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-275")]
    public void Resolve_WithoutDates_WritesNoDateKeys()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Producer = "P" }, new PdfDocumentPropertyValues { Title = "T" });

        Assert.IsNull(information.CreationDate);
        Assert.IsNull(information.ModificationDate);
        Assert.AreEqual("<</Title(T)/Producer(P)>>", Written(information));
    }

    [TestMethod]
    [Requirement("FR-PDF-275")]
    public void Resolve_WithOneDate_WritesOnlyThatKey()
    {
        PdfInformation information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Producer = "P", Modified = s_created }, null);

        Assert.AreEqual("<</Producer(P)/ModDate(D:20260102030405Z)>>", Written(information));
    }

    [TestMethod]
    [Requirement("FR-PDF-275")]
    [Requirement("FR-PDF-034")]
    public void Write_WithAnOffset_SpellsTheOffsetForTheVersion()
    {
        PdfInformation information = new() { ModificationDate = new DateTimeOffset(2026, 7, 8, 9, 10, 11, new TimeSpan(-8, -30, 0)) };

        Assert.AreEqual("<</ModDate(D:20260708091011-08'30')>>", Written(information, PdfDateForm.Pdf1));
        Assert.AreEqual("<</ModDate(D:20260708091011-08'30)>>", Written(information, PdfDateForm.Pdf2));
    }

    [TestMethod]
    [Requirement("FR-PDF-275")]
    public void MetadataTypes_TakeNoClock()
    {
        // The resolver and the writer have no way to read the time: no parameter, field or property of the metadata types is a TimeProvider.
        Type[] types = [typeof(InfoDictionaryWriter), typeof(PdfInfoOverrides), typeof(PdfDocumentPropertyValues), typeof(PdfInformation)];
        BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (Type type in types)
        {
            foreach (MethodInfo method in type.GetMethods(all))
            {
                Assert.IsFalse(
                    method.GetParameters().Any(static p => typeof(TimeProvider).IsAssignableFrom(p.ParameterType)) || typeof(TimeProvider).IsAssignableFrom(method.ReturnType),
                    type.Name + "." + method.Name + " deals in a TimeProvider.");
            }

            foreach (FieldInfo field in type.GetFields(all))
            {
                Assert.IsFalse(typeof(TimeProvider).IsAssignableFrom(field.FieldType), type.Name + "." + field.Name + " is a TimeProvider.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-275")]
    public void Export_WithoutDates_WritesNoDateKeysAndIsByteIdentical()
    {
        // The export has no clock input at all (see MetadataTypes_TakeNoClock), so two exports made at different times cannot differ.
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Title = "T" }, null),
        };
        DisplayList scene = Scene();

        byte[] first = ExportedPdf.Export([scene], settings);
        byte[] second = ExportedPdf.Export([scene], settings);

        CollectionAssert.AreEqual(first, second);
        string text = ExportedPdf.Latin1(first);
        Assert.IsFalse(text.Contains("CreationDate", StringComparison.Ordinal) || text.Contains("ModDate", StringComparison.Ordinal));
    }

    // Producer ----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-276")]
    public void DefaultProducer_IsPowerSharpAndTheInformationalVersionWithoutBuildMetadata()
    {
        string? version = typeof(InfoDictionaryWriter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        Assert.IsFalse(string.IsNullOrEmpty(version), "The assembly has an informational version.");
        string expected = "PowerSharp " + version.Split('+')[0];

        Assert.AreEqual(expected, InfoDictionaryWriter.DefaultProducer);
        Assert.IsFalse(InfoDictionaryWriter.DefaultProducer.Contains('+', StringComparison.Ordinal));
        Assert.AreEqual(expected, InfoDictionaryWriter.Resolve(null, null).Producer);
    }

    [TestMethod]
    [Requirement("FR-PDF-276")]
    public void Resolve_WithAProducerOption_UsesItInsteadOfTheDefault()
    {
        Assert.AreEqual("My Tool", InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Producer = "My Tool" }, null).Producer);
    }

    // Strings -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-032")]
    [Requirement("FR-PDF-270")]
    public void Write_WithNonAsciiText_UsesUtf16BigEndianWithAByteOrderMark()
    {
        PdfInformation information = new() { Title = "Café" };

        // FE FF 00 43 00 61 00 66 00 E9, bytes outside printable ASCII as octal escapes (FR-PDF-033).
        Assert.AreEqual("<</Title(\\376\\377\\000C\\000a\\000f\\000\\351)>>", Written(information));
    }

    [TestMethod]
    [Requirement("FR-PDF-033")]
    public void Write_WithDelimitersInText_EscapesThem()
    {
        PdfInformation information = new() { Subject = "a (b) \\ c" };

        Assert.AreEqual("<</Subject(a \\(b\\) \\\\ c)>>", Written(information));
    }

    // In a file -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-270")]
    [Requirement("FR-PDF-040")]
    public void ClassicFile_WithInformation_WritesTheDictionaryAndTheTrailerEntry()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with { Information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Producer = "P" }, Properties()) };

        byte[] file = ExportedPdf.Export([Scene()], settings);
        string text = ExportedPdf.Latin1(file);

        Match trailer = Regex.Match(text, @"trailer\s*<<.*?/Info (\d+) 0 R", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        Assert.IsTrue(trailer.Success, "The trailer has no /Info.");
        int number = int.Parse(trailer.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.AreEqual(
            "<</Title(Q3 review)/Author(A. Author)/Subject(Results)/Keywords(sales, q3)/Creator(PowerPoint)/Producer(P)"
            + "/CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30')>>",
            ExportedPdf.ObjectBody(file, number));

        // FR-PDF-040: the information dictionary is written after the page tree (object 2) and before the catalog (object 1).
        int treeOffset = text.IndexOf("\n2 0 obj", StringComparison.Ordinal);
        int catalogOffset = text.IndexOf("\n1 0 obj", StringComparison.Ordinal);
        int infoOffset = text.IndexOf("\n" + number.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 0 obj", StringComparison.Ordinal);
        Assert.IsGreaterThan(treeOffset, infoOffset);
        Assert.IsGreaterThan(infoOffset, catalogOffset);
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void PackedFile_WithInformation_PacksTheDictionaryAndNamesItInTheCrossReferenceStream()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.Packed with { Information = InfoDictionaryWriter.Resolve(new PdfInfoOverrides { Producer = "P" }, Properties()) };

        byte[] file = ExportedPdf.Export([Scene()], settings);

        List<(int Number, string Dictionary, byte[] Data)> streams = ExportedPdf.TopLevelStreams(file);
        Assert.IsTrue(streams.Any(static s => s.Dictionary.Contains("/Info ", StringComparison.Ordinal)), "The cross-reference stream dictionary has no /Info.");

        string packed = string.Concat(streams
            .Where(static s => s.Dictionary.Contains("/Type/ObjStm", StringComparison.Ordinal))
            .Select(static s => ExportedPdf.Latin1(s.Data)));
        Assert.IsTrue(
            packed.Contains(
                "<</Title(Q3 review)/Author(A. Author)/Subject(Results)/Keywords(sales, q3)/Creator(PowerPoint)/Producer(P)"
                + "/CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30')>>",
                StringComparison.Ordinal),
            "The information dictionary is not in an object stream.");
    }

    [TestMethod]
    [Requirement("FR-PDF-270")]
    public void File_WithoutInformationOrWithAnEmptyOne_HasNoInfoEntry()
    {
        DisplayList scene = Scene();

        byte[] none = ExportedPdf.Export([scene], ExportedPdf.PlainClassic);
        byte[] empty = ExportedPdf.Export([scene], ExportedPdf.PlainClassic with { Information = new PdfInformation() });

        Assert.IsFalse(ExportedPdf.Latin1(none).Contains("/Info", StringComparison.Ordinal));
        CollectionAssert.AreEqual(none, empty);
    }

    private static DisplayList Scene()
    {
        string name = ConformanceScenes.All.First(static s => string.Equals(s.Category, "fill", StringComparison.Ordinal)).Name;
        return ConformanceScenes.Load(name).List;
    }
}
