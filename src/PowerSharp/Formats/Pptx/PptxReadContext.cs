// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PackagingDetector = PowerSharp.Packaging.Namespaces.ConformanceDetector;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// What the PPTX reader needs to read the XML parts of one load (spec 21 section 4.2, FR-PPTX-023 to FR-PPTX-026, FR-PPTX-031 and FR-PPTX-006): the
/// operation, the one <see cref="PptxNameTable"/> of the load and the markup-compatibility options, and the factory of the streaming readers of its
/// parts.
/// </summary>
/// <remarks>
/// <para>
/// <b>The reader stack.</b> <see cref="OpenPart(OpcPart, IMcePreservationSink?)"/> and <see cref="OpenStream"/> build, from the bottom (spec 06 section 6.15):
/// </para>
/// <list type="number">
/// <item><description>the safe reader of <see cref="SafeXml"/>: the part stream limited by <c>MaxXmlPartBytes</c>, no document type declaration (a DTD is an
/// <see cref="XmlException"/>), no resolver, no entity expansion, and the limits of depth, attributes per element, name length and attribute value
/// length, with the PS0511 failure of chapter 05 (FR-PPTX-023);</description></item>
/// <item><description>the <see cref="NamespaceNormalizingReader"/>, which presents every Strict namespace as its Transitional counterpart, so that mappers see
/// Transitional names only (FR-PPTX-025);</description></item>
/// <item><description>the <see cref="MceXmlReader"/> with the understood-namespace set of <see cref="MceOptions"/> (by default <see cref="Preservation.PptxUnderstoodNamespaces.Default"/>,
/// the set of spec 21 section 6.3 generated from <see cref="UnderstoodNamespaces.Default"/> and the hand-off and extension tables):
/// the processed view, and, through the sink, the preservation of what it leaves out and of every <c>mc:AlternateContent</c> block (FR-PPTX-026);</description></item>
/// <item><description>the <see cref="PptxPartReader"/>: names from the load's name table (FR-PPTX-024), the element path for diagnostics (FR-PPTX-031) and the
/// cancellation check every <see cref="CancellationInterval"/> nodes (FR-PPTX-006).</description></item>
/// </list>
/// <para>
/// <b>Errors.</b> A malformed part, a DTD or an undeclared entity is the <see cref="XmlException"/> of the framework reader, and a limit failure is
/// <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/> with PS0511; this context lets both pass, because what to do with a part that cannot be
/// read is the decision of the repair catalog (PS2103), which knows the kind of the part. A part with characters that XML 1.0 forbids is
/// <see cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException"/> (PS0692) when its stream cannot be read again, which a part stream of a package cannot.
/// </para>
/// <para>
/// A context belongs to one load and one thread; <see cref="ParallelSlideParser"/> parses slides ahead of it on others.
/// </para>
/// </remarks>
internal sealed class PptxReadContext
{
    /// <summary>The number of XML nodes between two looks at the cancellation by a reader of the context (FR-PPTX-006).</summary>
    public const int CancellationInterval = 4096;

    private static readonly SafeXmlReaderOptions s_xmlOptions = SafeXmlReaderOptions.Default;
    private static readonly SafeXmlReaderOptions s_dtdIgnoringOptions = SafeXmlReaderOptions.Default with { Dtd = XmlDtdPolicy.Ignore };
    private static readonly MceOptions s_defaultMceOptions = Preservation.PptxUnderstoodNamespaces.MceOptions;

    private readonly SafeXmlReaderResources _xmlResources;
    private PptxReadContext? _nested;

    /// <summary>Initializes the context of a load.</summary>
    /// <param name="scope">The operation, which gives the limits, the diagnostics and the cancellation.</param>
    /// <param name="names">The name table of the load, or <see langword="null"/> for one that holds the names of <see cref="PptxNames"/>.</param>
    /// <param name="mceOptions">The markup-compatibility options, which hold the understood namespaces, or <see langword="null"/> for <see cref="Preservation.PptxUnderstoodNamespaces.MceOptions"/>.</param>
    /// <param name="conformance">The conformance class of the package, from the detection of chapter 06 (<see cref="PackagingDetector"/>); it gives <see cref="ValueSyntax"/>. Transitional by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public PptxReadContext(
        OperationScope scope,
        PptxNameTable? names = null,
        MceOptions? mceOptions = null,
        ConformanceClass conformance = ConformanceClass.Transitional)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Scope = scope;
        Names = names ?? new PptxNameTable();
        Mce = mceOptions ?? s_defaultMceOptions;
        _xmlResources = new SafeXmlReaderResources(Names.Table);
        Conformance = conformance;
        ValueSyntax = PackagingDetector.GetValueSyntax(conformance);
    }

    /// <summary>Gets the operation.</summary>
    public OperationScope Scope { get; }

    /// <summary>Gets the name table of the load.</summary>
    public PptxNameTable Names { get; }

    /// <summary>Gets the markup-compatibility options of every part reader.</summary>
    public MceOptions Mce { get; }

    /// <summary>Gets the conformance class of the package. Names are Transitional in either class; value decoding follows the class (FR-PPTX-027).</summary>
    public ConformanceClass Conformance { get; }

    /// <summary>
    /// Gets the value syntax of the package, the one that follows from its conformance class (<see cref="PackagingDetector.GetValueSyntax"/>, FR-PKG-303): Strict for a
    /// Strict package, Transitional for every other, the first edition of ECMA-376 (2006) included, because its percentages are integers, which the Transitional syntax
    /// reads (SR-CORE-041, SR-CORE-070). Every reader of a part passes it to the percentage and on/off codecs of chapter 04; <see cref="PptxValueReader"/> does so for the
    /// mappers.
    /// </summary>
    public OoxmlValueSyntax ValueSyntax { get; }

    /// <summary>
    /// Gets what is called for a link to a target outside the package that a reader keeps as text without a member of the model for it, so that the list of the external targets is
    /// known to be short (<see cref="ExternalResourceGaps.UnrecordedExternalRelationships"/>), or <see langword="null"/> when nobody asks.
    /// </summary>
    public Action? UnlistedLinkKept { get; init; }

    /// <summary>
    /// Gets the context that reads kept XML of the part with other markup-compatibility options: the same operation, names and conformance. The last one is kept, so that
    /// a part with many pieces of kept XML (an equation is one) makes it once.
    /// </summary>
    /// <param name="mceOptions">The options.</param>
    /// <returns>The context.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mceOptions"/> is <see langword="null"/>.</exception>
    public PptxReadContext WithMce(MceOptions mceOptions)
    {
        ArgumentNullException.ThrowIfNull(mceOptions);
        if (_nested is null || !ReferenceEquals(_nested.Mce, mceOptions))
        {
            _nested = new PptxReadContext(Scope, Names, mceOptions, Conformance) { UnlistedLinkKept = UnlistedLinkKept };
        }

        return _nested;
    }

    /// <summary>Starts to parse parts on other threads; <see cref="OpenPart"/> then reads from what they parsed. The name table of the context has to be one for several threads.</summary>
    /// <param name="parts">The parts, in the order in which they are opened.</param>
    /// <param name="workers">The number of threads.</param>
    /// <param name="packageScope">The operation that the streams of the package run in.</param>
    /// <returns>The work, which the caller disposes when the parts are read.</returns>
    public XmlPartReadAhead ReadAhead(IReadOnlyList<OpcPart> parts, int workers, OperationScope packageScope)
    {
        return new XmlPartReadAhead(parts, _xmlResources, workers, packageScope, Scope.Cancellation);
    }

    /// <summary>Opens the content of a part as a streaming reader.</summary>
    /// <param name="part">The part. Its content must be XML.</param>
    /// <param name="sink">The sink of the content that markup compatibility leaves out, or <see langword="null"/>; see <see cref="MceXmlReader.SetPreservationSink"/> for one that needs the reader first.</param>
    /// <returns>The reader, positioned before the first node; dispose it to release the stream of the part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public PptxPartReader OpenPart(OpcPart part, IMcePreservationSink? sink = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        XmlReader safe = SafeXml.CreatePartReader(part, part.OpenRead, s_xmlOptions, Scope, part.Name.Value, _xmlResources, part.Length, isCheck: false, out Stream? stream);
        return Open(safe, stream, part.Name.Value, sink);
    }

    /// <summary>Opens a stream of XML as a streaming reader of a part.</summary>
    /// <param name="stream">The content of the part.</param>
    /// <param name="partName">The part name that diagnostics and limit failures name.</param>
    /// <param name="sink">The sink of the content that markup compatibility leaves out, or <see langword="null"/>.</param>
    /// <param name="ownsStream"><see langword="true"/> when the reader disposes the stream with itself.</param>
    /// <param name="length">The number of bytes of the stream when it is known, so that the reader takes buffers of that size, or <see langword="null"/>.</param>
    /// <returns>The reader, positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot be read.</exception>
    public PptxPartReader OpenStream(Stream stream, string partName, IMcePreservationSink? sink = null, bool ownsStream = false, long? length = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(partName);
        return Open(stream, partName, sink, ownsStream, length);
    }

    /// <summary>
    /// Opens a stream of XML without the markup-compatibility layer: for a part whose vocabulary no mapper understands, such as a custom XML item, and to check a part before it
    /// is read. Strict namespaces are translated.
    /// </summary>
    /// <param name="stream">The content of the part; the reader does not close it.</param>
    /// <param name="partName">The part name that diagnostics and limit failures name.</param>
    /// <param name="ignoreDtd">Whether a document type declaration is passed over instead of being an <see cref="XmlException"/>.</param>
    /// <param name="length">How many bytes the part has, when the caller knows; it only sizes the buffers of a short part.</param>
    /// <returns>The reader, positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    public XmlReader OpenUninterpreted(Stream stream, string partName, bool ignoreDtd = false, long? length = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(partName);
        return new NamespaceNormalizingReader(SafeXml.CreateReader(stream, ignoreDtd ? s_dtdIgnoringOptions : s_xmlOptions, Scope, partName, _xmlResources, length));
    }

    /// <summary>
    /// Opens a part without the markup-compatibility layer to check it before a mapper reads it (<see cref="OpenPart"/>), which then finds it in memory when it was short and plain enough.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="ignoreDtd">Whether a document type declaration is passed over instead of being an <see cref="XmlException"/>.</param>
    /// <param name="stream">The stream of the part, which the caller disposes after the reader, or <see langword="null"/>.</param>
    /// <returns>The reader, positioned before the first node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public NamespaceNormalizingReader OpenForCheck(OpcPart part, bool ignoreDtd, out Stream? stream)
    {
        ArgumentNullException.ThrowIfNull(part);
        return new NamespaceNormalizingReader(
            SafeXml.CreatePartReader(part, part.OpenRead, ignoreDtd ? s_dtdIgnoringOptions : s_xmlOptions, Scope, part.Name.Value, _xmlResources, part.Length, isCheck: true, out stream));
    }

    private PptxPartReader Open(Stream stream, string partName, IMcePreservationSink? sink, bool ownsStream, long? length)
    {
        Stream? owned = ownsStream ? stream : null;
        XmlReader safe;
        try
        {
            safe = SafeXml.CreateReader(stream, s_xmlOptions, Scope, partName, _xmlResources, length);
        }
        catch
        {
            owned?.Dispose();
            throw;
        }

        return Open(safe, owned, partName, sink);
    }

    private PptxPartReader Open(XmlReader reader, Stream? owned, string partName, IMcePreservationSink? sink)
    {
        XmlReader? safe = reader;
        try
        {
            var normalized = new NamespaceNormalizingReader(safe);
            safe = null;
            MceXmlReader mce;
            try
            {
                mce = new MceXmlReader(normalized, Mce, sink, Scope, partName);
            }
            catch
            {
                normalized.Dispose();
                throw;
            }

            return new PptxPartReader(mce, Names, Scope, partName, owned, CancellationInterval);
        }
        catch
        {
            safe?.Dispose();
            owned?.Dispose();
            throw;
        }
    }
}
