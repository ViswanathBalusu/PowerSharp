// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Equations;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Frames;

/// <summary>Who draws the equations of a text: the contributor, else the picture of the file, else nobody (T24.07.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-148")]
public sealed class InlineMathTests
{
    private const string Equation = "<a14:m xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\"><m:oMath xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\"><m:r><m:t>x</m:t></m:r></m:oMath></a14:m>";

    [TestMethod]
    public void TheContributor_GetsTheBoxOfTheEquation()
    {
        using TestSceneEnvironment scene = MathScene.New(PowerSharp.Testing.Fonts.TestFonts.Provider);
        using Presentation loaded = Load(withPicture: false, string.Empty);
        MathItem equation = ((AutoShape)loaded.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Items.OfType<MathItem>().Single();
        _ = MathScene.Add(scene, equation.Content.Clone());
        var renderer = new Renderer();

        _ = scene.BuildSlide(0, new RenderOptions { Contributors = SceneContributors.Default with { Math = renderer } });

        Assert.AreEqual(1, renderer.Calls);
        Assert.IsGreaterThan(0f, renderer.Size.Width);
        Assert.IsGreaterThan(0f, renderer.Size.Height);
        scene.Sink.AssertCodes("PS1906");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("<a:r><a:rPr lang=\"en-US\"/><a:t>with words</a:t></a:r>")]
    public void WithoutARenderer_ThePictureOfTheFileIsDrawnForTheWholeText(string words)
    {
        using Presentation loaded = Load(withPicture: true, words);

        (ScenePage page, RecordingDiagnosticsSink sink) = Build(loaded, renderer: null);

        Assert.HasCount(1, page.Commands(Opcode.DrawImage).ToArray(), FrameScene.Order(page));
        Assert.IsEmpty(page.Commands(Opcode.DrawGlyphRun));
        sink.AssertCodes("PS2405");
    }

    [TestMethod]
    public void WhenTheRendererFails_ThePictureStandsInForAnEquationAlone()
    {
        using Presentation loaded = Load(withPicture: true, string.Empty);

        (ScenePage page, RecordingDiagnosticsSink sink) = Build(loaded, new Renderer(throws: true));

        Assert.HasCount(1, page.Commands(Opcode.DrawImage).ToArray(), FrameScene.Order(page));
        sink.AssertCodes("PS1906", "PS2405");
    }

    [TestMethod]
    public void WithNeither_NothingIsDrawnAndItIsReported()
    {
        using Presentation loaded = Load(withPicture: false, string.Empty);

        (ScenePage page, RecordingDiagnosticsSink sink) = Build(loaded, renderer: null);

        Assert.AreEqual(string.Empty, FrameScene.Order(page));
        sink.AssertCodes("PS1906", "PS2405");
        sink.AssertArgument("PS2405", "contributor", "math");
    }

    private static (ScenePage Page, RecordingDiagnosticsSink Sink) Build(Presentation presentation, IInlineMathRenderer? renderer)
    {
        var sink = new RecordingDiagnosticsSink();
        var options = new RenderOptions { Diagnostics = sink, Contributors = SceneContributors.Default with { Math = renderer } };
        using var session = RenderSession.Create(presentation, options, PowerSharp.Testing.Fonts.TestFonts.Provider);
        return (session.BuildPage(session.GetPages(PageSelection.AllSlides).Single()), sink);
    }

    // The form in which PowerPoint saves an equation: a shape with the equation, and for others the same shape filled with a picture of it.
    internal static Presentation Load(bool withPicture, string words)
    {
        using var saved = new MemoryStream();
        using (var scene = new TestSceneEnvironment(slides: 1))
        {
            _ = Pictures.PictureScene.AddPicture(scene, new PictureFill(new Blip(Pictures.PictureScene.AddImage(scene)), mode: new StretchMode(null)));
            scene.Presentation.Save(saved, DocumentFormat.Pptx);
        }

        using (var zip = new ZipArchive(saved, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            int start = xml.IndexOf("<p:pic>", StringComparison.Ordinal);
            int end = xml.IndexOf("</p:pic>", StringComparison.Ordinal) + "</p:pic>".Length;
            int id = xml.IndexOf("r:embed=\"", start, StringComparison.Ordinal) + "r:embed=\"".Length;
            string relationship = xml[id..xml.IndexOf('"', id)];
            string choice = Shape("<a:noFill/>", "<a:p>" + words + Equation + "</a:p>");
            string fallback = Shape("<a:blipFill><a:blip r:embed=\"" + relationship + "\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>", "<a:p><a:r><a:rPr lang=\"en-US\"/><a:t> </a:t></a:r></a:p>");
            string content = withPicture
                ? "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" Requires=\"a14\">" + choice + "</mc:Choice><mc:Fallback>" + fallback + "</mc:Fallback></mc:AlternateContent>"
                : choice;
            xml = string.Concat(xml.AsSpan(0, start), content, xml.AsSpan(end));
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open(), new UTF8Encoding(false));
            writer.Write(xml);
        }

        return Presentation.Load(new MemoryStream(saved.ToArray()));
    }

    private static string Shape(string fill, string paragraph)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"equation\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"1270000\" y=\"1270000\"/><a:ext cx=\"2540000\" cy=\"635000\"/></a:xfrm>"
            + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + fill + "</p:spPr><p:txBody><a:bodyPr/><a:lstStyle/>" + paragraph + "</p:txBody></p:sp>";
    }

    private sealed class Renderer(bool throws = false) : IInlineMathRenderer
    {
        public int Calls { get; private set; }

        public SizeF Size { get; private set; }

        public bool CanRender(MathContent math)
        {
            return true;
        }

        public void Render(MathContent math, SceneContext context, DisplayListBuilder builder)
        {
            Calls++;
            Size = context.FrameSize;
            if (throws)
            {
                throw new InvalidOperationException();
            }
        }
    }
}
