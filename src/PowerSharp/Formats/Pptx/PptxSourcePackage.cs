// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Repairs;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The content of a part that the model does not interpret and that no class of the model stands for: the payloads that belong to the root element of a settings, author or
/// comment part. It is owned by the presentation, so that they are part of <see cref="Presentation.PreservedContent"/>.
/// </summary>
internal sealed class SourcePartNode : ModelNode
{
    /// <summary>Initializes the node of a part.</summary>
    /// <param name="part">The name of the part.</param>
    public SourcePartNode(PartName part)
    {
        Part = part;
    }

    /// <summary>Gets the name of the part.</summary>
    public PartName Part { get; }

    /// <inheritdoc/>
    internal override string DiagnosticName => "part " + Part.Value;
}

/// <summary>What the read of a page part left for the save of the page.</summary>
/// <param name="Part">The part the page was read from.</param>
/// <param name="Layout">The gaps, the wrappers and the extension lists of the part as read.</param>
/// <param name="Readers">The readers of the shapes of the part, which keep what the model cannot hold; <see cref="PageShapeWriters"/> takes them.</param>
internal sealed record SourcePage(PartGraphNode Part, PagePartLayout Layout, PageShapeReaders Readers)
{
    /// <summary>Gets what the readers of the shapes kept beside the model for the shape-tree writer.</summary>
    public ShapeReadState Shapes => Readers.State;

    /// <summary>Gets where the state of the shapes of the part is.</summary>
    public ShapeHome Home => new(Layout, Readers, null);
}

/// <summary>
/// The open package of a loaded presentation and what the load found out about it, which a save needs (spec 21 sections 3.2 and 3.3, FR-PPTX-003, D-155).
/// </summary>
/// <remarks>
/// <para>
/// <b>Ownership.</b> The presentation owns the instance and disposes it with itself: first the package, then the operation its streams run in, then the view of the document.
/// The stream of the caller is never disposed. With <see cref="SourceAccess.KeepOpen"/> that stream must stay open and unchanged as long as the presentation is used; a
/// part that is read after the caller closed it fails. <see cref="SourceAccess.CopyToTemp"/>, <see cref="SourceAccess.LoadIntoMemory"/> and every stream that cannot seek
/// leave the presentation independent of the original.
/// </para>
/// <para>
/// <b>Two operations.</b> The reads of the package belong to <see cref="Scope"/>, which lives as long as the package: a preserved, lazy or binary part that is read later must not
/// fail because the load has ended, its token was cancelled since or its time is up. During the load the cancellation and the time limit of the load are linked to it
/// (<see cref="LinkTo"/>). The uncompressed bytes that were read are charged to it and released when the load has ended (<see cref="ReleaseCharges"/>), so that
/// <see cref="ResourceLimits.MaxTotalUncompressedBytes"/> bounds the load and then what is read after it.
/// </para>
/// </remarks>
internal sealed class PptxSourcePackage : IDisposable
{
    private readonly CancellationTokenSource _cancellation;
    private readonly Dictionary<SlideBase, SourcePage> _pages = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<PartName, SourcePartNode> _partNodes = [];
    private int _disposed;

    private PptxSourcePackage(DocumentSource document, OpcPackage package, OperationScope scope, CancellationTokenSource cancellation)
    {
        Document = document;
        Package = package;
        Scope = scope;
        _cancellation = cancellation;
    }

    /// <summary>Gets the document: the caller's stream, the temporary copy or the bytes in memory.</summary>
    public DocumentSource Document { get; }

    /// <summary>Gets the stream of the caller while the document is still read from it, or <see langword="null"/> when the document was copied.</summary>
    public Stream? OriginalStream { get; private init; }

    /// <summary>Gets or sets what finds the content that the presentation gave a part in the place of its bytes in the package (<see cref="Presentation.ReplacePreservedPart"/>), or <see langword="null"/>.</summary>
    public Func<PartName, IBlobSource?>? FindReplacedPart { get; set; }

    /// <summary>Gets or sets what gives a relationship its present target (<see cref="Presentation.WithReplacedTarget"/>), or <see langword="null"/>.</summary>
    public Func<Relationship, Relationship>? ReplaceTarget { get; set; }

    /// <summary>Gets the encryption that the package was decrypted from, with its password, or <see langword="null"/> when the document is not encrypted or <see cref="TakeEncryption"/> was called.</summary>
    public DecryptedPackage? Encryption { get; private set; }

    // The stream of the decrypted package in the blob store, which this object owns.
    private Stream? Plain { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Document"/> is the decrypted copy of the document in the blob store (FR-PPTX-008).</summary>
    public bool IsDecrypted => Plain is not null;

    /// <summary>Gets the open package.</summary>
    public OpcPackage Package { get; }

    /// <summary>Gets the operation that the streams of the package run in. It lives as long as the package.</summary>
    public OperationScope Scope { get; }

    /// <summary>Gets or sets the variant that the content type of the main part names, also for a flat XML package, or <see langword="null"/> when it names none.</summary>
    public PptxVariant? Variant { get; set; }

    /// <summary>Gets what the load found in the package.</summary>
    public PackageContent Content { get; } = new();

    /// <summary>Gets the parts that the pages were read from, by page.</summary>
    public IReadOnlyDictionary<SlideBase, SourcePage> Pages => _pages;

    /// <summary>Gets the nodes that hold the preserved payloads of the roots of the parts that no page or class of the model stands for, by part.</summary>
    public IReadOnlyDictionary<PartName, SourcePartNode> PartNodes => _partNodes;

    /// <summary>Opens the package of a document.</summary>
    /// <param name="stream">The stream of the document, at its start.</param>
    /// <param name="options">The options of the load.</param>
    /// <param name="format">The format that exceptions name.</param>
    /// <param name="blobs">The blob store of the presentation, which holds the copy of a stream that cannot be kept.</param>
    /// <param name="load">The operation of the load, whose cancellation and time limit apply to the open.</param>
    /// <returns>The open package.</returns>
    public static PptxSourcePackage Open(Stream stream, LoadOptions options, DocumentFormat format, BlobStore blobs, OperationScope load)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(load);
        DocumentSource document = SourceOpener.Open(stream, options, blobs, load);
        DecryptedPackage? decrypted = null;
        Stream? plain = null;
        CancellationTokenSource? cancellation = null;
        OperationScope? scope = null;
        try
        {
            decrypted = Decrypt(document, options, format, blobs, load);
            if (decrypted is not null)
            {
                // The package is read from the blob from here on; nothing refers to the encrypted document any more.
                document.Dispose();
                plain = blobs.Get(decrypted.Package).OpenRead();
                document = SourceOpener.Open(plain, SourceAccess.KeepOpen, blobs, load);
            }

            cancellation = new CancellationTokenSource();
            scope = new OperationScope(
                options.Limits with { MaxDuration = null },
                load.Diagnostics,
                timeProvider: options.TimeProvider,
                temporaryDirectory: options.Blobs.TemporaryDirectory,
                cancellation: cancellation.Token);
            using CancellationTokenRegistration link = load.Cancellation.Register(static state => ((CancellationTokenSource)state!).Cancel(), cancellation);
            OpcPackage package = PptxReader.OpenPackage(document, new PackageReadOptions { Blobs = options.Blobs }, scope, format);
            return new PptxSourcePackage(document, package, scope, cancellation) 
            {
                OriginalStream = plain is null && document.Access == SourceAccess.KeepOpen ? stream : null,
                Encryption = decrypted,
                Plain = plain,
            };
        }
        catch
        {
            scope?.Dispose();
            cancellation?.Dispose();
            document.Dispose();
            plain?.Dispose();
            decrypted?.Dispose();
            throw;
        }
    }

    /// <summary>Hands the encryption of the document over, so that the password is not kept here.</summary>
    /// <returns>The encryption, which the caller disposes, or <see langword="null"/> when the document is not encrypted.</returns>
    public DecryptedPackage? TakeEncryption()
    {
        DecryptedPackage? encryption = Encryption;
        Encryption = null;
        return encryption;
    }

    /// <summary>Makes the cancellation of an operation cancel the reads of the package too, until the registration is disposed.</summary>
    /// <param name="operation">The operation, for example the load.</param>
    /// <returns>The registration.</returns>
    public CancellationTokenRegistration LinkTo(OperationScope operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return operation.Cancellation.Register(static state => ((CancellationTokenSource)state!).Cancel(), _cancellation);
    }

    /// <summary>Gives back what the reads so far charged to the total of uncompressed bytes.</summary>
    public void ReleaseCharges()
    {
        long charged = Scope.Budget.GetCharged(LimitIds.MaxTotalUncompressedBytes);
        if (charged > 0)
        {
            Scope.Budget.Release(LimitIds.MaxTotalUncompressedBytes, charged);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Content.Tracker?.Dispose();
        Package.Dispose();
        Scope.Dispose();
        _cancellation.Dispose();
        Document.Dispose();
        Plain?.Dispose();
        Encryption?.Dispose();
    }

    private static DecryptedPackage? Decrypt(DocumentSource document, LoadOptions options, DocumentFormat format, BlobStore blobs, OperationScope load)
    {
        using Stream source = document.OpenRead();
        return EncryptedPackageOpener.IsCompoundFile(source) ? EncryptedPackageOpener.TryDecrypt(source, options, format, blobs, load) : null;
    }

    /// <summary>Records the part that a page was read from.</summary>
    /// <param name="page">The page.</param>
    /// <param name="source">The part and what its read left for the save.</param>
    internal void AddPage(SlideBase page, SourcePage source)
    {
        _pages.Add(page, source);
    }

    /// <summary>Gets the node of a part, which is made on the first call and belongs to the presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="part">The name of the part.</param>
    /// <returns>The node.</returns>
    internal SourcePartNode GetPartNode(Presentation presentation, PartName part)
    {
        if (!_partNodes.TryGetValue(part, out SourcePartNode? node))
        {
            node = new SourcePartNode(part);
            node.AttachTo(presentation);
            _partNodes.Add(part, node);
        }

        return node;
    }
}

/// <summary>What the mappers of a load found in the package, as the save asks for it. The loader fills the members while it runs; afterwards nothing sets them.</summary>
internal sealed class PackageContent
{
    /// <summary>Gets or sets the part graph and the dispatched parts.</summary>
    public PackageRepairResult? Parts { get; set; }

    /// <summary>Gets or sets the tracker that tells which source parts a change of the model concerns.</summary>
    public SourcePartTracker? Tracker { get; set; }

    /// <summary>Gets or sets the main part as a node of the part graph.</summary>
    public PartGraphNode? Main { get; set; }

    /// <summary>Gets or sets the result of the read of the main part.</summary>
    public PresentationPartReadResult? MainResult { get; set; }

    /// <summary>Gets or sets the markup-compatibility context of the main part, which its writer needs.</summary>
    public McePartContext? MainMce { get; set; }

    /// <summary>Gets or sets the settings parts.</summary>
    public SettingsPartsFound Settings { get; set; }

    /// <summary>Gets or sets the image settings of the presentation as they were read, because some of them are in the presentation properties part and belong to no node of their own.</summary>
    public ImageSettings? ImageSettings { get; set; }

    /// <summary>Gets or sets a value indicating whether chart properties follow the data points, as it was read.</summary>
    public bool ChartPropertiesFollowDataPoint { get; set; }

    /// <summary>Gets or sets what happened to the table-styles part.</summary>
    public TableStylesPartReadResult? TableStyles { get; set; }

    /// <summary>Gets or sets the source parts of the custom XML items.</summary>
    public CustomXmlSources? CustomXml { get; set; }

    /// <summary>Gets the source parts of the tag collections.</summary>
    public TagsSources Tags { get; } = new();

    /// <summary>Gets the source parts of the themes and theme overrides.</summary>
    public ThemePartSources Themes { get; } = new();

    /// <summary>Gets or sets the sensitivity label part, or <see langword="null"/> when there is none.</summary>
    public LoadedLabelInfo? Labels { get; set; }

    /// <summary>Gets or sets the binary parts.</summary>
    public BinaryPartRegistrar? Binaries { get; set; }

    /// <summary>Gets or sets the parts that are parsed when their content is first asked for.</summary>
    public LazyPartRegistry? Lazy { get; set; }

    /// <summary>Gets or sets the slide that the thumbnail of the package shows: the first one that was not hidden when the load ended, else the first one.</summary>
    public Slide? FirstShown { get; set; }

    /// <summary>Gets or sets the reader of the image parts, which knows the empty ones that a save must keep.</summary>
    public ImagePartReader? Images { get; set; }

    /// <summary>Gets or sets the preserved parts and relationships.</summary>
    public PreservedPartCopier? Preserved { get; set; }

    /// <summary>Gets or sets the parts that a repair dropped with the page they belong to; a save does not write them.</summary>
    public IReadOnlyList<PartGraphNode> Dropped { get; set; } = [];

    /// <summary>Gets the parts that are kept as they were read because their XML is damaged or has another root than their kind.</summary>
    public HashSet<PartName> KeptRaw { get; } = [];
}
