// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>
/// Writes the parts of an XPS package as the entries of one ZIP archive (spec 28 FR-XPS-018, FR-XPS-019, section 6.2): the entries go forward
/// in the fixed order of the spec, through the deterministic ZIP writer of <c>PowerSharp.Packaging</c>, to any writable stream.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The writer is a state machine over the order of FR-XPS-018: every page in page order, each directly followed by its
/// relationships when it has any; then the images, the fonts and the resource dictionaries; then the FixedDocument with its relationships when
/// it has any, the FixedDocumentSequence, the document structure part, the thumbnail, the core properties, the relationships of the package
/// and <c>[Content_Types].xml</c>. The pages, the images, the fonts and the dictionaries come in any number; each other part comes once or, when
/// it is optional, not at all. A part asked for out of order is a programming error and fails with <see cref="InvalidOperationException"/>
/// before an entry is created, so that the archive stays as it was. The package is complete only with at least one page, the FixedDocument,
/// the FixedDocumentSequence, the package relationships and the content types (<see cref="Finish"/>).
/// </para>
/// <para>
/// <b>Entries.</b> A <c>Begin…</c> method creates the entry and returns the stream that takes its content; disposing the stream ends the entry,
/// and no other entry can start before that. The item name is the part name without its leading slash, the name <see cref="XpsPartNames"/>
/// hands out; the content-types stream is <c>[Content_Types].xml</c>. Relationships parts and the content types are also written by
/// <c>Write…</c> methods that take what the writer already knows (the variant, the page count, whether core properties and a thumbnail were
/// written), so that the package relationships and the content types cannot disagree with the parts. The media type of each part goes to the
/// ZIP writer as a hint, so that images, which are compressed already, are stored and every other part is deflated.
/// </para>
/// <para>
/// <b>Bytes.</b> Equal parts in equal order give equal archives (FR-XPS-018). Every entry carries the same timestamp (<see cref="EntryTimestamp"/>),
/// Deflate runs at the level that <see cref="CompressionLevel"/> maps to (<see cref="Level"/>), Zip64 fields and records appear only for an
/// entry or an archive that needs them, and the output is never sought, so a non-seekable stream gives the same bytes as a seekable one
/// (FR-XPS-019). The writer neither closes nor flushes past the end of the archive: the output is the caller's.
/// </para>
/// <para>The writer is not thread-safe.</para>
/// </remarks>
internal sealed class XpsPackageWriter : IDisposable
{
    /// <summary>The ZIP item name of the content-types stream, which is not a part.</summary>
    public const string ContentTypesItemName = "[Content_Types].xml";

    private const int NoCompressionLevel = 0;

    private const int FastestLevel = 1;

    private const int SmallestSizeLevel = 9;

    // The steps of the order of FR-XPS-018. A step may repeat (pages, images, fonts, dictionaries) or comes once; none may go back.
    private enum Step
    {
        Start = 0,
        Pages,
        Images,
        Fonts,
        Dictionaries,
        FixedDocument,
        FixedDocumentRelationships,
        FixedDocumentSequence,
        DocumentStructure,
        Thumbnail,
        CoreProperties,
        PackageRelationships,
        ContentTypes,
    }

    private readonly DeterministicZipWriter _zip;
    private readonly XpsVariant _variant;
    private Step _step;
    private int _pages;
    private int _pageAwaitingRelationships;
    private XpsImageFormat? _thumbnail;
    private bool _coreProperties;

    /// <summary>Initializes a writer over a stream.</summary>
    /// <param name="output">The writable stream that receives the archive, from its current position. It need not be seekable and is not closed.</param>
    /// <param name="variant">The variant, which decides the types of the relationships.</param>
    /// <param name="scope">The operation: diagnostics, limits, cancellation, buffers, temporary storage and progress.</param>
    /// <param name="zipCompression">The compression of the parts (<c>XpsExportOptions.ZipCompression</c>).</param>
    /// <param name="modified">The modification time of the document, which every entry carries (see <see cref="EntryTimestamp"/>), or <see langword="null"/> for 1980-01-01 00:00:00.</param>
    /// <param name="progress">The phase that counts the bytes written, or <see langword="null"/> to begin a writing phase of the operation.</param>
    /// <param name="zip64">When Zip64 fields and records are written; the default is where they are needed.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> is not writable.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="variant"/>, <paramref name="zipCompression"/> or <paramref name="zip64"/> is not a defined value.</exception>
    public XpsPackageWriter(
        Stream output,
        XpsVariant variant,
        OperationScope scope,
        CompressionLevel zipCompression = CompressionLevel.Optimal,
        DateTime? modified = null,
        ProgressScope? progress = null,
        Zip64Mode zip64 = Zip64Mode.IfNecessary)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        if (!Enum.IsDefined(variant))
        {
            throw new ArgumentOutOfRangeException(nameof(variant));
        }

        if (!Enum.IsDefined(zip64))
        {
            throw new ArgumentOutOfRangeException(nameof(zip64));
        }

        var options = new ZipWriteOptions
        {
            CompressionLevel = Level(zipCompression),
            Zip64 = zip64,
            Mode = ZipWriteMode.Buffered,
            IncompressibleContent = IncompressibleContentPolicy.Store,
            EntryTimestamp = EntryTimestamp(modified),
        };
        _variant = variant;
        _zip = new DeterministicZipWriter(output, options, scope, progress);
    }

    /// <summary>Gets the number of pages written so far.</summary>
    public int PageCount => _pages;

    /// <summary>Gets the number of entries written so far; an open entry counts once it is closed.</summary>
    public int EntryCount => _zip.EntryCount;

    /// <summary>Gets a value indicating whether <see cref="Finish"/> completed the archive.</summary>
    public bool IsFinished => _zip.IsFinished;

    /// <summary>Maps the compression of the options to the level of the ZIP writer: 0 stores, 1 is fastest, 6 is the zlib default and 9 the smallest output.</summary>
    /// <param name="compression">The compression.</param>
    /// <returns>0, 1, 6 or 9.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="compression"/> is not a defined value.</exception>
    public static int Level(CompressionLevel compression)
    {
        return compression switch
        {
            CompressionLevel.NoCompression => NoCompressionLevel,
            CompressionLevel.Fastest => FastestLevel,
            CompressionLevel.Optimal => ZipWriteOptions.DefaultCompressionLevel,
            CompressionLevel.SmallestSize => SmallestSizeLevel,
            _ => throw new ArgumentOutOfRangeException(nameof(compression)),
        };
    }

    /// <summary>
    /// Gets the timestamp of every entry (FR-XPS-018): the modification time of the document, else 1980-01-01 00:00:00. A time that an MS-DOS
    /// date cannot hold is moved to the nearest one that it can (a time before 1980 to 1980-01-01 00:00:00, a time after 2107 to 2107-12-31
    /// 23:59:58), so that an unusual document property never fails an export. The kind is ignored, and the writer rounds the seconds down to an
    /// even number.
    /// </summary>
    /// <param name="modified">The modification time of the document, or <see langword="null"/> when it has none.</param>
    /// <returns>A time in the range of <see cref="ZipWriteOptions.EntryTimestamp"/>.</returns>
    public static DateTime EntryTimestamp(DateTime? modified)
    {
        if (modified is not { } value || value < ZipWriteOptions.MinEntryTimestamp)
        {
            return ZipWriteOptions.MinEntryTimestamp;
        }

        return value > ZipWriteOptions.MaxEntryTimestamp ? ZipWriteOptions.MaxEntryTimestamp : value;
    }

    /// <summary>Begins the FixedPage part of the next page (<c>/Documents/1/Pages/&lt;n&gt;.fpage</c>).</summary>
    /// <param name="number">The number of the page: 1 for the first, then one more than the page before.</param>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="InvalidOperationException">The page is not the next one, a part that comes later was written, or an entry is open.</exception>
    public Stream BeginPage(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        if (number != _pages + 1)
        {
            throw new InvalidOperationException("Pages are written in page order from 1: the next page is " + Format(_pages + 1) + ", not " + Format(number) + ".");
        }

        RequireRepeatable(Step.Pages);
        Stream entry = Create(Item(XpsPartNames.Page(number)), XpsContentTypes.FixedPage);
        _step = Step.Pages;
        _pages = number;
        _pageAwaitingRelationships = number;
        return entry;
    }

    /// <summary>
    /// Writes the relationships part of the page that was written last, when it has relationships (FR-XPS-016): <c>R1</c>, <c>R2</c>, … to the
    /// fonts, images and dictionaries that it uses, and nothing else.
    /// </summary>
    /// <param name="number">The number of the page, which must be the page just written.</param>
    /// <param name="resources">The names of the parts the page refers to, in any order and with repeats.</param>
    /// <returns><see langword="true"/> when the part was written; <see langword="false"/> when the page uses no resource, and the part is not written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resources"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is not a part in the fonts, images or dictionaries folder.</exception>
    /// <exception cref="InvalidOperationException">The page is not the part written last, or an entry is open.</exception>
    public bool WritePageRelationships(int number, IEnumerable<string> resources)
    {
        if (number < 1 || number != _pageAwaitingRelationships)
        {
            throw new InvalidOperationException("The relationships of a page directly follow the page: page " + Format(number) + " is not the part written last.");
        }

        RelationshipCollection relationships = XpsRelationships.ForPage(_variant, number, resources);
        if (relationships.Count == 0)
        {
            _pageAwaitingRelationships = 0;
            return false;
        }

        using Stream entry = Create(Item(XpsPartNames.RelationshipsOf(XpsPartNames.Page(number))), XpsContentTypes.Relationships);
        _pageAwaitingRelationships = 0;
        return XpsRelationships.Write(relationships, entry);
    }

    /// <summary>Begins an image part (<c>/Documents/1/Resources/Images/&lt;hash&gt;.png</c> or <c>.jpg</c>).</summary>
    /// <param name="partName">The name from <see cref="XpsPartNames.Image"/>.</param>
    /// <param name="format">The encoding, which the extension of the name must match.</param>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="partName"/> is not a valid name in the images folder with the extension of <paramref name="format"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined format.</exception>
    /// <exception cref="InvalidOperationException">A part that comes later was written, or an entry is open.</exception>
    public Stream BeginImage(string partName, XpsImageFormat format)
    {
        string mediaType = XpsContentTypes.Image(format);
        string extension = format == XpsImageFormat.Png ? ".png" : ".jpg";
        string itemName = ResourceItemName(partName, XpsPartNames.ImagesFolder, extension);
        RequireRepeatable(Step.Images);
        Stream entry = Create(itemName, mediaType);
        _step = Step.Images;
        return entry;
    }

    /// <summary>Begins a font part (<c>/Documents/1/Resources/Fonts/&lt;GUID&gt;.odttf</c> or <c>.ttf</c>).</summary>
    /// <param name="partName">The name from <see cref="XpsPartNames.Font"/>.</param>
    /// <param name="obfuscated"><see langword="true"/> for an obfuscated font (<c>.odttf</c>), <see langword="false"/> for a plain one (<c>.ttf</c>).</param>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="partName"/> is not a valid name in the fonts folder with the extension that <paramref name="obfuscated"/> implies.</exception>
    /// <exception cref="InvalidOperationException">A part that comes later was written, or an entry is open.</exception>
    public Stream BeginFont(string partName, bool obfuscated)
    {
        string itemName = ResourceItemName(partName, XpsPartNames.FontsFolder, obfuscated ? ".odttf" : ".ttf");
        RequireRepeatable(Step.Fonts);
        Stream entry = Create(itemName, obfuscated ? XpsContentTypes.ObfuscatedFont : XpsContentTypes.Font);
        _step = Step.Fonts;
        return entry;
    }

    /// <summary>Begins a resource dictionary part (<c>/Documents/1/Resources/Dictionaries/&lt;name&gt;.dict</c>).</summary>
    /// <param name="partName">The name from <see cref="XpsPartNames.ResourceDictionary"/>.</param>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="partName"/> is not a valid name in the dictionaries folder ending in <c>.dict</c>.</exception>
    /// <exception cref="InvalidOperationException">A part that comes later was written, or an entry is open.</exception>
    public Stream BeginDictionary(string partName)
    {
        string itemName = ResourceItemName(partName, XpsPartNames.DictionariesFolder, ".dict");
        RequireRepeatable(Step.Dictionaries);
        Stream entry = Create(itemName, XpsContentTypes.ResourceDictionary);
        _step = Step.Dictionaries;
        return entry;
    }

    /// <summary>Begins the FixedDocument part (<c>/Documents/1/FixedDocument.fdoc</c>).</summary>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="InvalidOperationException">No page was written, the part was written, a part that comes later was written, or an entry is open.</exception>
    public Stream BeginFixedDocument()
    {
        if (_pages == 0)
        {
            throw new InvalidOperationException("The package has no page: the FixedDocument follows at least one page.");
        }

        return BeginOnce(Step.FixedDocument, Item(XpsPartNames.FixedDocument), XpsContentTypes.FixedDocument);
    }

    /// <summary>
    /// Writes the relationships part of the FixedDocument, when it has relationships (FR-XPS-070): the document structure part when the package
    /// has one, then the restricted fonts.
    /// </summary>
    /// <param name="documentStructure"><see langword="true"/> when the package has the document structure part.</param>
    /// <param name="restrictedFonts">The names of the font parts with preview-and-print rights, in any order and with repeats.</param>
    /// <returns><see langword="true"/> when the part was written; <see langword="false"/> when there are no relationships, and the part is not written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="restrictedFonts"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A name is not a part in the fonts folder.</exception>
    /// <exception cref="InvalidOperationException">The FixedDocument is not the part written last, or an entry is open.</exception>
    public bool WriteFixedDocumentRelationships(bool documentStructure, IEnumerable<string> restrictedFonts)
    {
        if (_step != Step.FixedDocument)
        {
            throw new InvalidOperationException("The relationships of the FixedDocument directly follow the FixedDocument.");
        }

        RelationshipCollection relationships = XpsRelationships.ForDocument(_variant, documentStructure, restrictedFonts);
        if (relationships.Count == 0)
        {
            return false;
        }

        using Stream entry = Create(Item(XpsPartNames.RelationshipsOf(XpsPartNames.FixedDocument)), XpsContentTypes.Relationships);
        _step = Step.FixedDocumentRelationships;
        return XpsRelationships.Write(relationships, entry);
    }

    /// <summary>Begins the FixedDocumentSequence part (<c>/FixedDocumentSequence.fdseq</c>).</summary>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="InvalidOperationException">The FixedDocument was not written, the part was written, a part that comes later was written, or an entry is open.</exception>
    public Stream BeginFixedDocumentSequence()
    {
        if (_step < Step.FixedDocument)
        {
            throw new InvalidOperationException("The FixedDocumentSequence follows the FixedDocument.");
        }

        return BeginOnce(Step.FixedDocumentSequence, Item(XpsPartNames.FixedDocumentSequence), XpsContentTypes.FixedDocumentSequence);
    }

    /// <summary>Begins the document structure part (<c>/Documents/1/Structure/DocStructure.struct</c>).</summary>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="InvalidOperationException">The FixedDocumentSequence was not written, the part was written, a part that comes later was written, or an entry is open.</exception>
    public Stream BeginDocumentStructure()
    {
        RequireWritten(Step.FixedDocumentSequence, "The document structure follows the FixedDocumentSequence.");
        return BeginOnce(Step.DocumentStructure, Item(XpsPartNames.DocumentStructure), XpsContentTypes.DocumentStructure);
    }

    /// <summary>Begins the thumbnail part (<c>/Metadata/thumbnail.png</c> or <c>.jpeg</c>).</summary>
    /// <param name="format">The encoding.</param>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined format.</exception>
    /// <exception cref="InvalidOperationException">The FixedDocumentSequence was not written, the part was written, a part that comes later was written, or an entry is open.</exception>
    public Stream BeginThumbnail(XpsImageFormat format)
    {
        string mediaType = XpsContentTypes.Image(format);
        RequireWritten(Step.FixedDocumentSequence, "The thumbnail follows the FixedDocumentSequence.");
        Stream entry = BeginOnce(Step.Thumbnail, Item(XpsPartNames.Thumbnail(format)), mediaType);
        _thumbnail = format;
        return entry;
    }

    /// <summary>Begins the core properties part (<c>/docProps/core.xml</c>).</summary>
    /// <returns>The stream that takes the content; dispose it to end the part.</returns>
    /// <exception cref="InvalidOperationException">The FixedDocumentSequence was not written, the part was written, a part that comes later was written, or an entry is open.</exception>
    public Stream BeginCoreProperties()
    {
        RequireWritten(Step.FixedDocumentSequence, "The core properties follow the FixedDocumentSequence.");
        Stream entry = BeginOnce(Step.CoreProperties, Item(XpsPartNames.CoreProperties), XpsContentTypes.CoreProperties);
        _coreProperties = true;
        return entry;
    }

    /// <summary>
    /// Writes the relationships part of the package (<c>/_rels/.rels</c>, FR-XPS-011): the fixed representation, then the core properties and the
    /// thumbnail when the writer wrote them.
    /// </summary>
    /// <exception cref="InvalidOperationException">The FixedDocumentSequence was not written, the part was written, <c>[Content_Types].xml</c> was written, or an entry is open.</exception>
    public void WritePackageRelationships()
    {
        RequireWritten(Step.FixedDocumentSequence, "The package relationships follow the FixedDocumentSequence.");
        using Stream entry = BeginOnce(Step.PackageRelationships, Item(XpsPartNames.PackageRelationships), XpsContentTypes.Relationships);
        _ = XpsRelationships.Write(XpsRelationships.ForPackage(_variant, _coreProperties, _thumbnail), entry);
    }

    /// <summary>
    /// Writes the content-types stream (<c>[Content_Types].xml</c>, FR-XPS-013): the defaults, and the overrides of the sequence, the document,
    /// the pages that were written and the core properties when the writer wrote them. It is the last entry of the archive.
    /// </summary>
    /// <exception cref="InvalidOperationException">The package relationships were not written, the stream was written, or an entry is open.</exception>
    public void WriteContentTypes()
    {
        RequireWritten(Step.PackageRelationships, "The content types follow the package relationships.");
        using Stream entry = BeginOnce(Step.ContentTypes, ContentTypesItemName, "application/xml");
        XpsContentTypes.Write(_pages, _coreProperties, _thumbnail, entry);
    }

    /// <summary>Writes the central directory and the end records, and flushes the output. Calling it again does nothing.</summary>
    /// <exception cref="InvalidOperationException">A required part is missing (a page, the FixedDocument, the FixedDocumentSequence, the package relationships or the content types), or an entry is open.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public void Finish()
    {
        if (_zip.IsFinished)
        {
            return;
        }

        if (_step != Step.ContentTypes)
        {
            throw new InvalidOperationException("The package is not complete: the last entry is [Content_Types].xml, after the package relationships, the FixedDocumentSequence and the FixedDocument.");
        }

        _zip.Finish();
    }

    /// <summary>Releases the temporary storage and the buffers of the ZIP writer. It neither finishes the archive nor closes the output.</summary>
    public void Dispose()
    {
        _zip.Dispose();
    }

    private static string Format(int number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }

    // The item name of a resource part: the part name checked against the folder and the extension that its kind has.
    private static string ResourceItemName(string partName, string folder, string extension)
    {
        ArgumentNullException.ThrowIfNull(partName);
        if (partName.Length <= folder.Length + 1
            || !partName.StartsWith(folder, StringComparison.Ordinal)
            || partName[folder.Length] != '/'
            || partName.IndexOf('/', folder.Length + 1) >= 0
            || !partName.EndsWith(extension, StringComparison.Ordinal)
            || partName.Length == folder.Length + 1 + extension.Length
            || !PartName.TryParse(partName, out PartName name, out _))
        {
            throw new ArgumentException("The part name must be a file with the extension " + extension + " in " + folder + ".", nameof(partName));
        }

        return name.ToZipItemName();
    }

    private void RequireRepeatable(Step step)
    {
        if (_step > step)
        {
            string current = _step.ToString();
            throw new InvalidOperationException("A part of this kind cannot follow a part that comes later in the order of the package (" + current + ").");
        }
    }

    private void RequireWritten(Step step, string message)
    {
        if (_step < step)
        {
            throw new InvalidOperationException(message);
        }
    }

    private Stream BeginOnce(Step step, string itemName, string mediaType)
    {
        if (_step >= step)
        {
            string current = _step.ToString();
            throw new InvalidOperationException(
                _step == step
                    ? "The entry " + itemName + " was written already."
                    : "The entry " + itemName + " cannot follow a part that comes later in the order of the package (" + current + ").");
        }

        Stream entry = Create(itemName, mediaType);
        _step = step;
        return entry;
    }

    // The ZIP item name of a part: its name without the leading slash.
    private static string Item(string partName)
    {
        return partName[1..];
    }

    // Creates the entry. The ZIP writer refuses a second open entry. No entry but the page itself may follow a page before its relationships.
    private Stream Create(string itemName, string mediaType)
    {
        Stream entry = _zip.CreateEntry(itemName, EntryCompression.Default, mediaType);
        _pageAwaitingRelationships = 0;
        return entry;
    }
}
