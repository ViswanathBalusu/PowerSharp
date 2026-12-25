// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Vision;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.SmartArt;

/// <summary>A deck with one diagram of the library at (100, 100) pt, 480 pt wide and 320 pt high, in a font whose characters are half as wide as the font size.</summary>
internal sealed class SmartArtTestDeck : IDisposable
{
    public const string Dsp = "{http://schemas.microsoft.com/office/drawing/2008/diagram}";
    public const string Dgm = "{http://schemas.openxmlformats.org/drawingml/2006/diagram}";
    public const string A = "{http://schemas.openxmlformats.org/drawingml/2006/main}";

    private readonly FitTestDeck _deck = new();

    public SmartArtTestDeck(SmartArtLayout layout = SmartArtLayout.BasicProcess, SmartArtCreateOptions? options = null)
    {
        Frame = _deck.Slide.Shapes.Shapes.AddSmartArt(
            FitTestDeck.Bounds(100, 100, 480, 320), layout, options ?? new SmartArtCreateOptions { Nodes = [new("Alpha"), new("Beta"), new("Gamma")] });
        Service = new CountingService(new SmartArtLayoutService(_deck.Fonts));
    }

    public SmartArtFrame Frame { get; }

    public SmartArtDiagram Diagram => Frame.Diagram;

    public Presentation Presentation => _deck.Presentation;

    public Slide Slide => _deck.Slide;

    public CountingService Service { get; }

    /// <summary>Builds the scene of the slide. The layout engine of the scene is <see cref="Service"/>, which counts its calls.</summary>
    public ScenePage Build(RenderOptions? options = null, Presentation? presentation = null)
    {
        SceneComponents components = SceneComponents.Default with { SmartArt = new SmartArtSceneBuilder(_ => Service) };
        using var session = RenderSession.Create(presentation ?? Presentation, (options ?? new RenderOptions()) with { Diagnostics = Sink }, _deck.Fonts, new SceneBuilder(components));
        return session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]);
    }

    /// <summary>Renders the slide for a vision model, with the fonts of the tests.</summary>
    public VisionImage Render(VisionRenderOptions options)
    {
        return VisionRenderer.Render(Slide, options, _deck.Fonts, CancellationToken.None);
    }

    public RecordingDiagnosticsSink Sink { get; } = new();

    public SmartArtDrawing Draw()
    {
        return Service.Layout(Frame, new SmartArtLayoutRequest(), CancellationToken.None).Drawing;
    }

    public Saved Save(SmartArtSavePolicy policy = SmartArtSavePolicy.Regenerate, bool withService = true)
    {
        return Save(Presentation, withService ? Service : null, policy);
    }

    public static Saved Save(Presentation presentation, ISmartArtLayoutService? service, SmartArtSavePolicy policy = SmartArtSavePolicy.Regenerate)
    {
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions
        {
            Layout = new LayoutServices { SmartArt = service },
            Pptx = new PptxSaveOptions { SmartArtDrawing = policy },
            Diagnostics = new DiagnosticsOptions { Sink = sink },
        });
        return new Saved(output.ToArray(), [.. sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString().StartsWith("PS18", StringComparison.Ordinal))]);
    }

    public void Dispose()
    {
        _deck.Dispose();
    }

    internal sealed class CountingService(ISmartArtLayoutService inner) : ISmartArtLayoutService
    {
        public int Calls { get; private set; }

        public SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct)
        {
            Calls++;
            return inner.Layout(frame, request, ct);
        }
    }

    internal sealed record Saved(byte[] Package, IReadOnlyList<Diagnostic> Diagnostics)
    {
        public string Codes => string.Join(' ', Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));

        public IReadOnlyList<string> Parts
        {
            get
            {
                using ZipArchive zip = Open();
                return [.. zip.Entries.Select(static entry => entry.FullName).Where(static name => name.StartsWith("ppt/diagrams/", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
            }
        }

        public byte[] Bytes(string name)
        {
            using ZipArchive zip = Open();
            using Stream entry = zip.GetEntry(name)!.Open();
            using var content = new MemoryStream();
            entry.CopyTo(content);
            return content.ToArray();
        }

        public XElement Xml(string name)
        {
            return XElement.Load(new MemoryStream(Bytes(name)));
        }

        public Presentation Load()
        {
            return Presentation.Load(new MemoryStream(Package));
        }

        private ZipArchive Open()
        {
            return new ZipArchive(new MemoryStream(Package));
        }
    }
}
