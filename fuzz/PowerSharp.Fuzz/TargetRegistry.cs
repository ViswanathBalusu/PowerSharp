// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.AgentDoors;
using PowerSharp.Fuzz.Binding;
using PowerSharp.Fuzz.Diagrams;
using PowerSharp.Fuzz.Pdf;
using PowerSharp.Fuzz.Ppt;
using PowerSharp.Fuzz.Provenance;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Fuzz.Scene;
using PowerSharp.Fuzz.Seeds;
using PowerSharp.Fuzz.Svg;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Fuzz.Vba;
using PowerSharp.Fuzz.Xps;

namespace PowerSharp.Fuzz;

/// <summary>
/// The fuzz targets by name (FR-TST-211). <see cref="CreateDefault"/> lists every target of the harness; NFR-NFR-170 requires one for every
/// parser and importer of the libraries, and the architecture test <c>Parsers_CompiledLibraries_HaveARegisteredFuzzTarget</c> fails for a
/// parser that no target refers to.
/// </summary>
/// <remarks>
/// To add a target: implement <see cref="IFuzzTarget"/> in <c>fuzz/</c> (a target of an epic's own assembly lives in
/// <c>fuzz/PowerSharp.Fuzz.&lt;Area&gt;</c>), refer to the parser type it feeds, and add it to <see cref="CreateDefault"/>.
/// </remarks>
public sealed class TargetRegistry
{
    private static readonly Lazy<TargetRegistry> s_default = new(CreateTargets);

    private readonly SortedDictionary<string, IFuzzTarget> _targets = new(StringComparer.Ordinal);

    /// <summary>Gets the registered targets in ordinal name order.</summary>
    public IReadOnlyList<IFuzzTarget> Targets => [.. _targets.Values];

    /// <summary>
    /// Creates the registry of every target of the harness. All of these registries share their targets, so a target must not have a field that
    /// changes in a run. Making the targets builds the decks and fonts of their seeds, some 100 ms, and the tests ask for a target for every input.
    /// </summary>
    /// <returns>The registry, to which more targets can be added.</returns>
    public static TargetRegistry CreateDefault()
    {
        var registry = new TargetRegistry();
        foreach (KeyValuePair<string, IFuzzTarget> target in s_default.Value._targets)
        {
            registry._targets.Add(target.Key, target.Value);
        }

        return registry;
    }

    private static TargetRegistry CreateTargets()
    {
        return new TargetRegistry()

            // PowerSharp.Import.Markdown
            .Register(new MarkdownDocumentTarget())
            .Register(new MarkdownBlockTarget())
            .Register(new MarkdownInlineTarget())
            .Register(new MarkdownLinkReferenceTarget())
            .Register(new MarkdownImportTarget())

            // PowerSharp.Import.Html
            .Register(new CssDeclarationTarget())
            .Register(new HtmlImportTarget())

            // PowerSharp.Cli
            .Register(new CommandLineTarget())

            // PowerSharp.Import.Pdf
            .Register(new PdfObjectTarget())
            .Register(new PdfFilterTarget())
            .Register(new PdfEncryptionTarget())
            .Register(new PdfDocumentTarget())
            .Register(new PdfContentTarget())
            .Register(new PdfPageTarget())
            .Register(new PdfImportTarget())
            .Register(new PdfJbig2Target())
            .Register(new PdfJpxTarget())
            .Register(new PdfCMapTarget())
            .Register(new PdfType1Target())
            .Register(new PdfFontIsolationTarget())

            // PowerSharp
            .Register(new ElementRefTarget())
            .Register(new AgentRequestTarget())
            .Register(new PackageOptionsTarget())
            .Register(new AgUiInputTarget())
            .Register(new A2ARequestTarget())
            .Register(new OperationsEnvelopeTarget())
            .Register(new InteractionResponseTarget())
            .Register(new A2uiActionTarget())
            .Register(new AnimationFormulaTarget())
            .Register(new MotionPathTarget())
            .Register(new AnimationFilterTarget())
            .Register(new TimingReaderTarget())
            .Register(new BindingTemplateTarget())
            .Register(new NumberFormatTarget())
            .Register(new GuideFormulaTarget())
            .Register(new ColorResolutionTarget())
            .Register(new LiteralTarget())
            .Register(new CustomGeometryTarget())
            .Register(new ShapeTreeTarget())
            .Register(new FormattingTarget())
            .Register(new DocumentModelTarget())
            .Register(new SvgPathTarget())
            .Register(new SpreadsheetFormulaTarget())
            .Register(new TextBodyTarget())
            .Register(new TableTarget())
            .Register(new TableStylesTarget())
            .Register(new ChartTarget())
            .Register(new ChartRenderTarget())
            .Register(new WorkbookPackageTarget())
            .Register(new WorkbookImportTarget())
            .Register(new ChartStyleTarget())
            .Register(new OmmlTarget())
            .Register(new MathMLTarget())
            .Register(new LatexTarget())
            .Register(new UnicodeMathTarget())
            .Register(new MarkdownSubsetTarget())
            .Register(new PptxReaderTarget())
            .Register(new PptReaderTarget())
            .Register(new XliffTarget())
            .Register(new DeckAsCodeTarget())
            .Register(new ImageDecodeTarget())
            .Register(RasterCodecTarget.Png())
            .Register(RasterCodecTarget.Jpeg())
            .Register(RasterCodecTarget.Gif())
            .Register(RasterCodecTarget.Bmp())
            .Register(RasterCodecTarget.Tiff())
            .Register(RasterCodecTarget.Ico())
            .Register(RasterCodecTarget.WebP())
            .Register(MetafileFormatTarget.Emf())
            .Register(MetafileFormatTarget.EmfPlus())
            .Register(MetafileFormatTarget.Wmf())
            .Register(new SvgTarget())
            .Register(new SnifferTarget())
            .Register(new IccTarget())
            .Register(new CcittTarget())
            .Register(new MetafileTarget())
            .Register(new ImageImportTarget())
            .Register(new ShapeImportTarget())
            .Register(new SlideImportTarget())
            .Register(new ThemeLoadTarget())

            // PowerSharp.Rendering, scene construction and the rasterizer
            .Register(new SceneBuildFuzzTarget())
            .Register(new RasterFuzzTarget())

            // PowerSharp.Export.Pdf, random display lists
            .Register(new PdfExportFuzzTarget())

            // PowerSharp.Export.Xps, random display lists
            .Register(new XpsExportFuzzTarget())

            // PowerSharp.Export.Svg, random display lists
            .Register(new SvgExportFuzzTarget())
            .Register(new SvgExportFuzzTarget(emf: true))

            // PowerSharp and PowerSharp.Rendering, SmartArt (spec 18)
            .Register(new DataModelFuzzTarget())
            .Register(new DefinitionFuzzTarget())
            .Register(new DrawingFuzzTarget())
            .Register(new EngineFuzzTarget())

            // PowerSharp, template binding
            .Register(new BindingTarget())

            // PowerSharp.Provenance
            .Register(new ManifestTarget())

            // PowerSharp, the security parsers
            .Register(new EncryptionInfoTarget())
            .Register(new CryptSessionTarget())
            .Register(new CryptoApiSignatureTarget())
            .Register(new DataSpacesTarget())
            .Register(new SignatureXmlTarget())
            .Register(new LabelInfoTarget())
            .Register(new OleNativeTarget())

            // PowerSharp, captions (spec 15)
            .Register(new WebVttTarget())
            .Register(new SubRipTarget())
            .Register(new MediaProbeTarget())
            .Register(new CompObjTarget())
            .Register(new OleEmbeddedTarget())
            .Register(new InkMLTarget())
            .Register(new ActiveXTarget())
            .Register(new GlbTarget())
            .Register(new GltfMeshTarget())

            // PowerSharp, VBA projects (spec 33)
            .Register(new VbaCompressionTarget())
            .Register(new VbaDirTarget())
            .Register(new VbaProjectTextTarget())
            .Register(new VbaSignatureTarget())
            .Register(new VbaSourceTarget())
            .Register(new VbaProjectTarget())

            // PowerSharp, OpenDocument (spec 23)
            .Register(new OdfGeometryTarget())
            .Register(new OdfManifestTarget())
            .Register(new OdfEncryptionTarget())
            .Register(new OdfDocumentTarget())
            .Register(new OdfPackageTarget())

            // PowerSharp.Packaging
            .Register(new SafeXmlTarget())
            .Register(new CfbTarget())
            .Register(new FlatOpcTarget())
            .Register(DetectorTarget.Mixtures())
            .Register(DetectorTarget.Archives())
            .Register(DetectorTarget.CompoundFiles())
            .Register(new ZipDifferentialTarget())
            .Register(new ZipPrescanTarget())
            .Register(new ZipEntriesTarget())
            .Register(new ZipRecoveryTarget())
            .Register(new OpcPartNameTarget())
            .Register(new OpcContentTypesTarget())
            .Register(new OpcRelationshipsTarget())
            .Register(new OpcCorePropertiesTarget())
            .Register(new MceTarget())

            // PowerSharp.Text
            .Register(new WoffTarget())
            .Register(new Woff2Target())
            .Register(new Woff2TablesTarget())
            .Register(new EotTarget())
            .Register(new MtxTarget())
            .Register(new MtxBlocksTarget())
            .Register(new SfntTarget())
            .Register(new CffTarget())
            .Register(new CffCharstringsTarget())
            .Register(new EmbeddedProgramTarget())
            .Register(new ShapingTarget())
            .Register(new ShapingLayoutTarget())

            // PowerSharp.Graphics
            .Register(new PsdlDecoderTarget())

            // PowerSharp.Export.Web
            .Register(new WebTemplateTarget());
    }

    /// <summary>
    /// Creates a registry of the same targets in which each target that has a seed folder below <paramref name="seedRoot"/>
    /// (<c>&lt;seedRoot&gt;/&lt;target name&gt;/*.bin</c>, <see cref="SeedCorpus"/>) runs those seeds after its built-in ones (FR-TST-216).
    /// </summary>
    /// <param name="seedRoot">The seed root, <c>fuzz/seeds</c> of the repository.</param>
    /// <returns>The new registry; this one is not changed.</returns>
    /// <exception cref="InvalidDataException">A seed file is larger than <see cref="SeedCorpus.MaxFileBytes"/>.</exception>
    public TargetRegistry WithSeeds(string seedRoot)
    {
        ArgumentException.ThrowIfNullOrEmpty(seedRoot);
        var seeded = new TargetRegistry();
        foreach (IFuzzTarget target in _targets.Values)
        {
            IReadOnlyList<ReadOnlyMemory<byte>> files = SeedCorpus.Load(SeedCorpus.GetDirectory(seedRoot, target.Name));
            _ = seeded.Register(files.Count == 0 ? target : new SeededTarget(target, files));
        }

        return seeded;
    }

    /// <summary>Registers a target.</summary>
    /// <param name="target">The target.</param>
    /// <returns>This registry.</returns>
    /// <exception cref="ArgumentException">The name is not a valid target name, or a target of that name is registered.</exception>
    public TargetRegistry Register(IFuzzTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        string name = FindingLayout.ValidateTargetName(target.Name);
        if (!_targets.TryAdd(name, target))
        {
            throw new ArgumentException($"A fuzz target named '{name}' is already registered.", nameof(target));
        }

        return this;
    }

    /// <summary>Finds a target by name (ordinal, case-sensitive).</summary>
    /// <param name="name">The name.</param>
    /// <param name="target">The target, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the target is registered.</returns>
    public bool TryGet(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IFuzzTarget? target)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _targets.TryGetValue(name, out target);
    }
}
