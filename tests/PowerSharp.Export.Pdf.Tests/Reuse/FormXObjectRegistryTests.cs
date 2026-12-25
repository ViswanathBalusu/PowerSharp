// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Reuse;

/// <summary>
/// Tests of the Form XObject reuse (T27.07.01): the pre-pass that counts the uses of each sub-list, the decision that shares a sub-list
/// drawn more than once and inlines the others, and the Form XObjects that the document writer produces. The expected counts and operator
/// texts are worked out by hand from the commands of each scene and ISO 32000-2 section 8.10.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormXObjectRegistryTests
{
    private const string Flip = "1 0 0 -1 0 100 cm\n";
    private const string RedRect = "1 0 0 rg\n10 10 30 20 re\nf\n";

    // A Form XObject inherits the opacity of the content that draws it, so its opaque color says so (FR-PDF-135).
    private const string RedRectInForm = "1 0 0 rg\n/GS1 gs\n10 10 30 20 re\nf\n";
    private const string FormEntries = "/Type/XObject/Subtype/Form/BBox[";

    private static readonly SizeF s_pageSize = new(200, 100);
    private static readonly ColorF s_red = new(1, 0, 0, 1);
    private static readonly ColorF s_blue = new(0, 0, 1, 1);

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    // A sub-list that fills the rectangle (10, 10, 30, 20) with red; its builder is returned finished.
    private static SubListId RedLogo(DisplayListBuilder page)
    {
        DisplayListBuilder logo = page.BeginSubList();
        logo.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
        return logo.EndSubList();
    }

    private static SubListId TaggedLogo(DisplayListBuilder page)
    {
        DisplayListBuilder logo = page.BeginSubList();
        logo.BeginTag(page.AddTag(new StructureTag(StructureRole.Sect)));
        logo.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
        logo.EndTag();
        return logo.EndSubList();
    }

    private static SubListId ArtifactLogo(DisplayListBuilder page)
    {
        DisplayListBuilder logo = page.BeginSubList();
        logo.BeginArtifact(ArtifactKind.Layout);
        logo.FillPath(page.AddPath(Rect(10, 10, 30, 20)), page.AddPaint(new SolidPaint(s_red)));
        logo.EndArtifact();
        return logo.EndSubList();
    }

    private static DisplayList DrawTimes(Func<DisplayListBuilder, SubListId> make, int times, out SubListId id)
    {
        DisplayListBuilder page = new(s_pageSize);
        id = make(page);
        for (int i = 0; i < times; i++)
        {
            page.DrawList(id, Matrix3x2.CreateTranslation(i * 10, 0));
        }

        return page.Build();
    }

    private static byte[] Export(IEnumerable<DisplayList> pages, bool prePass = false)
    {
        if (!prePass)
        {
            return ExportedPdf.Export(pages, ExportedPdf.PlainClassic);
        }

        List<DisplayList> all = [.. pages];
        using MemoryStream output = new();
        using (PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic))
        {
            writer.BeginDocument(DocumentInfo.Default);
            foreach (DisplayList page in all)
            {
                writer.CountSubListUses(page);
            }

            foreach (DisplayList page in all)
            {
                writer.RenderPage(page, CancellationToken.None);
            }

            writer.EndDocument();
        }

        return output.ToArray();
    }

    private static List<(int Number, string Dictionary, string Data)> Forms(byte[] file)
    {
        return
        [
            .. ExportedPdf.TopLevelStreams(file)
                .Where(static s => s.Dictionary.Contains("/Subtype/Form", StringComparison.Ordinal))
                .Select(static s => (s.Number, s.Dictionary, System.Text.Encoding.ASCII.GetString(s.Data))),
        ];
    }

    // Use counting ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Counter_CountsEveryDrawListCommandOfAPage()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId often = RedLogo(builder);
        SubListId once = RedLogo(builder);
        builder.DrawList(often);
        builder.DrawList(often, Matrix3x2.CreateTranslation(50, 0));
        builder.DrawList(once);
        builder.DrawList(often, Matrix3x2.CreateTranslation(100, 0));
        DisplayList page = builder.Build();

        SubListUseCounter counter = new();
        counter.CountPage(page);

        // The two logos are equal content, but the builder interns the resources, not the sub-lists: they are two sub-lists.
        Assert.AreEqual(new SubListUse(3, ContainsTags: false, IsShared: true), counter.GetUse(page, often));
        Assert.AreEqual(new SubListUse(1, ContainsTags: false, IsShared: false), counter.GetUse(page, once));
        Assert.AreEqual(2, counter.SubListCount);
        Assert.AreEqual(1, counter.PageCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Counter_CountsAPageOnceForEachTimeItIsDrawn()
    {
        DisplayList page = DrawTimes(RedLogo, 2, out SubListId logo);
        SubListUseCounter counter = new();
        counter.CountPage(page);
        Assert.AreEqual(2, counter.GetUse(page, logo).Uses);
        counter.CountPage(page);
        Assert.AreEqual(4, counter.GetUse(page, logo).Uses);
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Counter_AddsUpTheUsesOfAllPages()
    {
        DisplayList first = DrawTimes(RedLogo, 1, out SubListId firstLogo);
        DisplayList second = DrawTimes(RedLogo, 1, out SubListId secondLogo);

        // Each page holds its own copy of the logo, so by instance they are two sub-lists drawn once each.
        SubListUseCounter byInstance = new();
        byInstance.CountPage(first);
        byInstance.CountPage(second);
        Assert.IsFalse(byInstance.GetUse(first, firstLogo).IsShared);
        Assert.IsFalse(byInstance.GetUse(second, secondLogo).IsShared);

        // A key function that names equal content (spec 24 FR-SCN-260) makes the copies one sub-list.
        SubListUseCounter byContent = new(static (_, _) => "logo");
        byContent.CountPage(first);
        byContent.CountPage(second);
        Assert.AreEqual(new SubListUse(2, ContainsTags: false, IsShared: true), byContent.GetUse(first, firstLogo));
        Assert.AreEqual(new SubListUse(2, ContainsTags: false, IsShared: true), byContent.GetUse(second, secondLogo));
        Assert.AreEqual(1, byContent.SubListCount);
    }

    [TestMethod]
    public void Counter_KnowsNothingOfAnUncountedPage()
    {
        DisplayList page = DrawTimes(RedLogo, 3, out SubListId logo);
        Assert.AreEqual(default, new SubListUseCounter().GetUse(page, logo));
    }

    [TestMethod]
    public void Counter_Canceled_Throws()
    {
        DisplayList page = DrawTimes(RedLogo, 2, out _);
        using CancellationTokenSource canceled = new();
        canceled.Cancel();
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => new SubListUseCounter().CountPage(page, canceled.Token));
    }

    // Tags -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-136")]
    public void Counter_NeverSharesASubListWithStructureTags()
    {
        DisplayList page = DrawTimes(TaggedLogo, 3, out SubListId logo);
        SubListUseCounter counter = new();
        counter.CountPage(page);
        Assert.AreEqual(new SubListUse(3, ContainsTags: true, IsShared: false), counter.GetUse(page, logo));
    }

    [TestMethod]
    [Requirement("FR-PDF-136")]
    public void Counter_NeverSharesASubListThatDrawsOneWithTags()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId tagged = TaggedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.DrawList(tagged);
        SubListId outer = outerBuilder.EndSubList();
        builder.DrawList(outer);
        builder.DrawList(outer, Matrix3x2.CreateTranslation(50, 0));
        DisplayList page = builder.Build();

        SubListUseCounter counter = new();
        counter.CountPage(page);

        // The outer sub-list has no tag of its own, but inlining it would put the tags of the inner one into a shared Form XObject.
        Assert.AreEqual(new SubListUse(2, ContainsTags: true, IsShared: false), counter.GetUse(page, outer));

        // Both copies of the outer one are inlined, so the tagged one is drawn twice, and inlined as well.
        Assert.AreEqual(new SubListUse(2, ContainsTags: true, IsShared: false), counter.GetUse(page, tagged));
    }

    [TestMethod]
    [Requirement("FR-PDF-136")]
    public void Counter_SharesASubListWithOnlyArtifacts()
    {
        DisplayList page = DrawTimes(ArtifactLogo, 2, out SubListId logo);
        SubListUseCounter counter = new();
        counter.CountPage(page);
        Assert.AreEqual(new SubListUse(2, ContainsTags: false, IsShared: true), counter.GetUse(page, logo));
    }

    // Nesting --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Counter_CountsANestedSubListOncePerWrittenCopyOfItsParent()
    {
        // outer is drawn twice, so it is one Form XObject; it draws inner twice, so inner is drawn twice in that one copy.
        // by contrast, once is drawn once by the Form XObject and so inlined into it, however often the Form XObject is drawn.
        DisplayListBuilder builder = new(s_pageSize);
        SubListId inner = RedLogo(builder);
        SubListId once = RedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.DrawList(inner);
        outerBuilder.DrawList(inner, Matrix3x2.CreateTranslation(50, 0));
        outerBuilder.DrawList(once, Matrix3x2.CreateTranslation(100, 0));
        SubListId outer = outerBuilder.EndSubList();
        builder.DrawList(outer);
        builder.DrawList(outer, Matrix3x2.CreateTranslation(0, 40));
        DisplayList page = builder.Build();

        SubListUseCounter counter = new();
        counter.CountPage(page);

        Assert.AreEqual(new SubListUse(2, ContainsTags: false, IsShared: true), counter.GetUse(page, outer));
        Assert.AreEqual(new SubListUse(2, ContainsTags: false, IsShared: true), counter.GetUse(page, inner));
        Assert.AreEqual(new SubListUse(1, ContainsTags: false, IsShared: false), counter.GetUse(page, once));
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void Counter_CountsANestedSubListOncePerInlinedCopyOfItsParent()
    {
        // outer has a tag of its own, so it is inlined twice, and inner (without tags) is drawn twice as a result.
        DisplayListBuilder builder = new(s_pageSize);
        SubListId inner = RedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Sect)));
        outerBuilder.DrawList(inner);
        outerBuilder.EndTag();
        SubListId outer = outerBuilder.EndSubList();
        builder.DrawList(outer);
        builder.DrawList(outer, Matrix3x2.CreateTranslation(0, 40));
        DisplayList page = builder.Build();

        SubListUseCounter counter = new();
        counter.CountPage(page);

        Assert.AreEqual(new SubListUse(2, ContainsTags: true, IsShared: false), counter.GetUse(page, outer));
        Assert.AreEqual(new SubListUse(2, ContainsTags: false, IsShared: true), counter.GetUse(page, inner));
    }

    [TestMethod]
    public void Counter_SubListsThatNameEachOther_Throw()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId inner = RedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.DrawList(inner);
        SubListId outer = outerBuilder.EndSubList();
        builder.DrawList(outer);
        DisplayList page = builder.Build();

        // A key function that gives both sub-lists one key makes the outer one draw itself.
        SubListUseCounter counter = new(static (_, _) => "same");
        counter.CountPage(page);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => counter.GetUse(page, outer));
    }

    // The Form XObjects of a document --------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-061")]
    [Requirement("FR-PDF-131")]
    [Requirement("SR-PDF-028")]
    public void SubListDrawnTwice_IsOneFormXObjectInvokedWithDo()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId logo = RedLogo(builder);
        builder.DrawList(logo, new Matrix3x2(2, 0, 0, 2, 5, 5));
        builder.DrawList(logo);
        byte[] file = Export([builder.Build()]);

        Assert.AreEqual(Flip + "q\n2 0 0 2 5 5 cm\n/X1 Do\nQ\n/X1 Do\n", ExportedPdf.ContentStreams(file).Single());
        List<(int Number, string Dictionary, string Data)> forms = Forms(file);
        Assert.HasCount(1, forms);
        Assert.AreEqual(RedRectInForm, forms[0].Data);
        Assert.Contains(FormEntries + "10 10 40 30]", forms[0].Dictionary);
        Assert.Contains("/Resources<</ExtGState<</GS1 6 0 R>>>>", forms[0].Dictionary);

        // The page names the Form XObject, with the number that was allocated when the page first referred to it (FR-PDF-022).
        Assert.AreEqual(5, forms[0].Number);
        Assert.Contains("/Resources<</XObject<</X1 5 0 R>>>>", ExportedPdf.ObjectBody(file, 3));
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void SubListDrawnOnce_IsInlined()
    {
        DisplayListBuilder builder = new(s_pageSize);
        SubListId logo = RedLogo(builder);
        builder.DrawList(logo, new Matrix3x2(2, 0, 0, 2, 5, 5));
        byte[] file = Export([builder.Build()]);

        Assert.AreEqual(Flip + "q\n2 0 0 2 5 5 cm\n" + RedRect + "Q\n", ExportedPdf.ContentStreams(file).Single());
        Assert.IsEmpty(Forms(file));
        Assert.Contains("/Resources<<>>", ExportedPdf.ObjectBody(file, 3));
    }

    [TestMethod]
    [Requirement("FR-PDF-136")]
    public void TaggedSubListDrawnTwice_IsInlinedTwice()
    {
        byte[] file = Export([DrawTimes(TaggedLogo, 2, out _)]);

        Assert.AreEqual(Flip + RedRect + "q\n1 0 0 1 10 0 cm\n10 10 30 20 re\nf\nQ\n", ExportedPdf.ContentStreams(file).Single());
        Assert.IsEmpty(Forms(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void ArtifactOnlySubListDrawnTwice_IsAFormXObject()
    {
        byte[] file = Export([DrawTimes(ArtifactLogo, 2, out _)]);
        Assert.HasCount(1, Forms(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void SubListOfAPageDrawnOnTwoPages_IsOneFormXObjectFromItsSecondUse()
    {
        // Without a pre-pass each page is counted when it arrives: the first use is inlined, the second makes the sub-list shared.
        DisplayList page = DrawTimes(RedLogo, 1, out _);
        byte[] file = Export([page, page, page]);

        List<string> contents = ExportedPdf.ContentStreams(file);
        Assert.AreEqual(Flip + RedRect, contents[0]);
        Assert.AreEqual(Flip + "/X1 Do\n", contents[1]);
        Assert.AreEqual(Flip + "/X1 Do\n", contents[2]);
        Assert.HasCount(1, Forms(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void PrePass_SharesASubListFromItsFirstUse()
    {
        DisplayList page = DrawTimes(RedLogo, 1, out _);
        byte[] file = Export([page, page, page], prePass: true);

        Assert.IsTrue(ExportedPdf.ContentStreams(file).All(static c => c == Flip + "/X1 Do\n"));
        Assert.HasCount(1, Forms(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-131")]
    public void HundredSlidesWithTheSameLogo_ContainOneFormXObject()
    {
        DisplayList slide = DrawTimes(RedLogo, 1, out _);
        foreach (bool prePass in new[] { false, true })
        {
            byte[] file = Export(Enumerable.Repeat(slide, 100), prePass);
            Assert.HasCount(1, Forms(file), "pre-pass: " + prePass);
            Assert.AreEqual(100, ExportedPdf.ContentStreams(file).Count);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-135")]
    public void FormXObjects_HaveResourcesOfTheirOwn()
    {
        // outer is drawn twice and draws inner twice: two Form XObjects, outer numbered at its first reference and inner while outer is written.
        DisplayListBuilder builder = new(s_pageSize);
        SubListId inner = RedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.DrawList(inner);
        outerBuilder.DrawList(inner, Matrix3x2.CreateTranslation(50, 0));
        SubListId outer = outerBuilder.EndSubList();
        builder.DrawList(outer);
        builder.DrawList(outer, Matrix3x2.CreateTranslation(0, 40));
        byte[] file = Export([builder.Build()]);

        // The file lists inner first: it is written before outer, whose content is still being built when inner is numbered.
        List<(int Number, string Dictionary, string Data)> forms = [.. Forms(file).OrderBy(static f => f.Number)];
        Assert.HasCount(2, forms);
        Assert.AreEqual(5, forms[0].Number);
        Assert.AreEqual(6, forms[1].Number);

        // The page knows outer only; outer names inner as its own X1; inner uses only its opacity.
        string page = ExportedPdf.ObjectBody(file, 3);
        Assert.Contains("/Resources<</XObject<</X1 5 0 R>>>>", page);
        Assert.DoesNotContain("6 0 R", page);
        Assert.AreEqual("/X1 Do\nq\n1 0 0 1 50 0 cm\n/X1 Do\nQ\n", forms[0].Data);
        Assert.Contains("/Resources<</XObject<</X1 6 0 R>>>>", forms[0].Dictionary);
        Assert.AreEqual(RedRectInForm, forms[1].Data);
        Assert.Contains("/Resources<</ExtGState<</GS1 7 0 R>>>>", forms[1].Dictionary);

        // The box of outer holds inner at both places: x from 10 to 90, y from 10 to 30.
        Assert.Contains(FormEntries + "10 10 90 30]", forms[0].Dictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-390")]
    public void FormXObjectContent_IsCompressedLikePageContent()
    {
        DisplayList page = DrawTimes(RedLogo, 2, out _);
        byte[] file = ExportedPdf.Export([page], ExportedPdf.CompressedClassic);
        List<(int Number, string Dictionary, string Data)> forms = Forms(file);
        Assert.HasCount(1, forms);
        Assert.Contains("/Filter/FlateDecode", forms[0].Dictionary);
        Assert.AreEqual(RedRectInForm.Replace("\n", " ", StringComparison.Ordinal).TrimEnd() + "\n", forms[0].Data.Replace("\n", " ", StringComparison.Ordinal).TrimEnd() + "\n");
    }

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void Export_IsDeterministic()
    {
        DisplayList page = DrawTimes(RedLogo, 3, out _);
        CollectionAssert.AreEqual(Export([page, page]), Export([page, page]));
    }

    [TestMethod]
    public void PrePass_AfterAPage_Throws()
    {
        DisplayList page = DrawTimes(RedLogo, 2, out _);
        using MemoryStream output = new();
        using PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic);
        writer.BeginDocument(DocumentInfo.Default);
        writer.RenderPage(page, CancellationToken.None);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.CountSubListUses(page));
    }

    [TestMethod]
    public void PageThatWasNotCounted_InlinesItsSubLists()
    {
        DisplayList counted = DrawTimes(RedLogo, 2, out _);
        DisplayList other = DrawTimes(RedLogo, 2, out _);
        using MemoryStream output = new();
        using (PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic))
        {
            writer.BeginDocument(DocumentInfo.Default);
            writer.CountSubListUses(counted);
            writer.RenderPage(other, CancellationToken.None);
            Assert.AreEqual(0, writer.FormXObjectCount);
            writer.RenderPage(counted, CancellationToken.None);
            Assert.AreEqual(1, writer.FormXObjectCount);
            writer.EndDocument();
        }

        Assert.HasCount(1, Forms(output.ToArray()));
    }

    [TestMethod]
    [Requirement("FR-PDF-135")]
    public void FormXObject_BindsItsOwnOpacityStatesNotThoseOfThePage()
    {
        // The content writer of the page is bound to the ExtGStates of the page; a Form XObject must name its own, in its own resources.
        DisplayListBuilder builder = new(s_pageSize);
        DisplayListBuilder translucent = builder.BeginSubList();
        translucent.FillPath(builder.AddPath(Rect(10, 10, 30, 20)), builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 0.5f))));
        SubListId logo = translucent.EndSubList();
        builder.DrawList(logo);
        builder.DrawList(logo, Matrix3x2.CreateTranslation(50, 0));
        DisplayList page = builder.Build();

        using MemoryStream output = new();
        using CountingOutput counting = new(output);
        PdfObjectWriter objects = new(counting);
        using PdfStreamWriter streams = new(objects);
        FakeExtGStates states = new();
        PdfContentWriterSettings settings = new() { OneOperatorPerLine = true, OpacityStates = new OpacityStateBinding(states, new PdfResourceScope()) };
        FormXObjectRegistry registry = new(objects, streams, settings, PdfStreamFilter.None, scope => new OpacityStateBinding(states, scope));
        registry.CountPage(page);
        PdfResourceScope pageScope = new();

        Assert.IsTrue(registry.TryUse(page, logo, 1, pageScope, CancellationToken.None, out string? name));
        counting.Flush();
        string text = System.Text.Encoding.Latin1.GetString(output.ToArray());

        Assert.AreEqual("X1", name);
        Assert.AreEqual(0, pageScope.GetCount(PdfResourceKind.ExtGState));
        Assert.Contains("/Resources<</ExtGState<</GS1 77 0 R>>>>", text);
        Assert.Contains("1 0 0 rg\n/GS1 gs\n10 10 30 20 re\nf\n", text);
        Assert.AreEqual(1, states.Requests.Count);
        Assert.AreEqual((null, 5000L), states.Requests[0]);
    }

    private sealed class FakeExtGStates : IExtGStateRegistry
    {
        public List<(long? Stroking, long? NonStroking)> Requests { get; } = [];

        public int GetOpacityState(long? strokingAlphaUnits, long? nonStrokingAlphaUnits)
        {
            Requests.Add((strokingAlphaUnits, nonStrokingAlphaUnits));
            return 77;
        }
    }
}
