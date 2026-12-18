// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The PPTX reader (T21.18.01, TR-PPTX-012, S21.18): the input is a presentation package, mutated by <see cref="Mutators.PptxPackageMutator"/>, and the target runs
/// the stages of the reader on it in the order that a load does: it opens the package (<see cref="PptxReader.OpenPackage"/>), finds the main part and checks its content
/// type, builds the part graph and dispatches every part, reads the presentation part, the slide masters with their layouts, the slides, the notes slides and the notes and
/// handout masters through the mappers of chapter 21, and scans the text of the package (<see cref="PptxTextScanner"/>, which reads the same parts a second way and the comments).
/// </summary>
/// <remarks>
/// <para>
/// The failures of the main part and of the package are the answers of the API and end the run (<see cref="PowerSharpException"/>, which the oracle accepts); the
/// failure of any other part is the repair of the load (PS2103), so the target notes it and goes on to the next part: a part whose XML is not well-formed
/// (<see cref="XmlException"/>, which the mappers document), or one that a <see cref="PowerSharpException"/> ends, such as a limit. What escapes is a finding. The digest
/// holds the counts of the parts and of what was read from them, with the codes of the failures, for the determinism check of FR-TST-213.
/// </para>
/// </remarks>
internal sealed class PptxReaderTarget : IFuzzTarget
{
    /// <summary>The label of a run in which every part that was read was read to its end.</summary>
    public const string Ok = "ok";

    /// <summary>The label of a run in which at least one part failed and the load went on.</summary>
    public const string PartError = "part-error";

    /// <inheritdoc />
    public string Name => "pptx-reader";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Pptx;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [.. PptxSeedPackages.Templates, ZipFuzz.MinimalPackage()];

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => PptxSeedPackages.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        using OpcPackage package = PptxReader.OpenPackage(stream, PackageReadOptions.Default, scope);
        var load = new Load(new PptxReadContext(scope, conformance: package.Conformance));

        OpcPart main = PptxReader.FindMainPart(package, scope.Diagnostics);
        PptxVariant? variant = PptxReader.CheckMainContentType(main, scope.Diagnostics);
        _ = load.Digest.Append(CultureInfo.InvariantCulture, $"variant|{variant is not null}\n");
        var graph = PartGraph.Build(package, scope);
        IReadOnlyList<DispatchedPart> dispatched = PartDispatcher.DispatchAll(graph, scope);
        _ = load.Digest.Append(CultureInfo.InvariantCulture, $"graph|{graph.Nodes.Count}|{graph.UnreachableParts.Count}|{dispatched.Count(static part => part.IsPreserved)}\n");
        foreach (DispatchedPart part in dispatched)
        {
            _ = load.Digest.Append(part.Kind).Append(':').Append(part.Basis).Append('\n');
        }

        PresentationPartReadResult? presentation = null;
        PartGraphNode? mainNode = graph.GetNode(main.Name);
        using var model = new PowerSharp.Presentation();
        if (mainNode is not null)
        {
            PptxReader.ReadMainPart(load.Context, main, reader => presentation = new PresentationPartReader(load.Context, model, mainNode).Read(reader));
        }

        if (presentation is not null)
        {
            ReadParts(load, model, presentation);
        }

        PptxTextScan scan = new PptxTextScanner(package, new PptxReadContext(scope, conformance: package.Conformance)).ScanAll(new PptxTextScanOptions(true, true, true, true));
        _ = load.Digest.Append(CultureInfo.InvariantCulture, $"scan|{scan.Slides.Count}|{scan.Items.Count}|{ZipFuzz.HashOf(string.Concat(scan.Items.Select(static item => item.Text)))}\n");

        return new FuzzRunResult(graph.Nodes.Count + load.Read, load.Failed == 0 ? Ok : PartError, ZipFuzz.HashOf(load.Digest.ToString()));
    }

    private static void ReadParts(Load load, PowerSharp.Presentation model, PresentationPartReadResult presentation)
    {
        PartGraphNode? fallbackLayout = null;
        foreach (PresentationPagePart<SlideMaster> master in presentation.Masters)
        {
            SlideMasterPartReadResult? read = null;
            load.ReadPart(master.Part, "sldMaster", reader => read = SlideMasterPartMapper.Read(load.Context, reader, master.Page, master.Part));
            if (read is null)
            {
                continue;
            }

            foreach (MasterLayoutPart layout in read.Layouts)
            {
                fallbackLayout ??= layout.Part;
                load.ReadPart(layout.Part, "sldLayout", reader => SlideLayoutPartMapper.Read(load.Context, reader, layout.Layout, layout.Part));
            }
        }

        foreach (PresentationPagePart<Slide> slide in presentation.Slides)
        {
            SlidePartReadResult? read = null;
            load.ReadPart(slide.Part, "sld", reader => read = SlidePartMapper.Read(load.Context, reader, slide.Page, slide.Part, fallbackLayout));
            if (read?.NotesPart is { } notes)
            {
                load.ReadPart(notes, "notes", reader => NotesSlidePartMapper.Read(load.Context, reader, new NotesSlide(model), notes));
            }
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            load.ReadPart(notesMaster.Part, "notesMaster", reader => NotesMasterPartMapper.Read(load.Context, reader, notesMaster.Page, notesMaster.Part));
        }

        if (presentation.HandoutMaster is { } handoutMaster)
        {
            load.ReadPart(handoutMaster.Part, "handoutMaster", reader => HandoutMasterPartMapper.Read(load.Context, reader, handoutMaster.Page, handoutMaster.Part));
        }
    }

    /// <summary>The state of one load: the read context, the digest and the counts of the parts that were read and that failed.</summary>
    private sealed class Load(PptxReadContext context)
    {
        public PptxReadContext Context { get; } = context;

        public StringBuilder Digest { get; } = new();

        public int Read { get; private set; }

        public int Failed { get; private set; }

        /// <summary>Reads one part with a mapper: the reader is on the root element, which must be <paramref name="root"/> in the PresentationML namespace (the mappers refuse any other root), and the rest of the part is read to its end so that malformed XML anywhere in it is found.</summary>
        public void ReadPart(PartGraphNode node, string root, Action<PptxPartReader> read)
        {
            string outcome = "ok";
            try
            {
                using PptxPartReader reader = Context.OpenPart(node.Part);
                if (reader.MoveToContent() != XmlNodeType.Element
                    || !string.Equals(reader.NamespaceURI, PptxNames.PresentationMl, StringComparison.Ordinal)
                    || !string.Equals(reader.LocalName, root, StringComparison.Ordinal))
                {
                    outcome = "root";
                }
                else
                {
                    read(reader);
                    while (reader.Read())
                    {
                        // The rest of the part: a document that is not well-formed fails here.
                    }
                }
            }
            catch (XmlException)
            {
                outcome = "xml";
            }
            catch (PowerSharpException exception)
            {
                outcome = exception.Code.Value;
            }

            Read++;
            if (outcome != "ok")
            {
                Failed++;
            }

            _ = Digest.Append(root).Append('|').Append(outcome).Append('\n');
        }
    }
}
