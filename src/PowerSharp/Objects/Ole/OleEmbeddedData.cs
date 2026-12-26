// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Objects;

/// <summary>A read-only view of the embedded part of an OLE object (spec 15 section 4.8, FR-MED-110 to FR-MED-113). Nothing in it is ever opened by an application or run (FR-MED-117).</summary>
/// <remarks>Maps to <c>p:oleObj/p:embed</c> (ECMA-376 Part 1, PresentationML).</remarks>
public sealed class OleEmbeddedData
{
    private readonly Lazy<BlobId> _data;
    private readonly Lazy<OleDataKind> _signature;
    private OleObjectInfo? _info;
    private volatile object? _risk;

    internal OleEmbeddedData(BlobId data, OleDataKind kind)
        : this(() => data, () => kind)
    {
    }

    // The part of a loaded file is not read until somebody asks for it (spec 15 section 11, rule 3).
    internal OleEmbeddedData(Func<BlobId> getData, Func<OleDataKind> getKind)
    {
        _data = new Lazy<BlobId>(getData);
        _signature = new Lazy<OleDataKind>(getKind);
    }

    /// <summary>Gets the bytes of the part in the blob store of the presentation. The first use of a part of a loaded file reads it once.</summary>
    /// <remarks>Maps to <c>p:oleObj/p:embed</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public BlobId Data => _data.Value;

    /// <summary>Gets what the bytes are. A compound file that cannot be read is <see cref="OleDataKind.Unknown"/> and is reported as <c>PS1504</c>; its bytes are kept.</summary>
    /// <remarks>A compound file is that of [MS-CFB].</remarks>
    public OleDataKind Kind => SignatureKind == OleDataKind.CompoundFile && Home is not null && !Info.IsValid ? OleDataKind.Unknown : SignatureKind;

    /// <summary>Gets the class identifier of the root storage of a compound file, or <see langword="null"/>.</summary>
    /// <remarks>Read from the root storage ([MS-CFB]).</remarks>
    public Guid? ClassId => Info.ClassId;

    /// <summary>Gets the user type of the <c>\1CompObj</c> stream of a compound file, or <see langword="null"/>.</summary>
    /// <remarks>Read from <c>\1CompObj</c> ([MS-OLEDS]).</remarks>
    public string? UserType => Info.CompObj?.UserType;

    /// <summary>Gets what the <c>\1Ole10Native</c> stream of a <c>Package</c> object says, or <see langword="null"/>. Its texts are data of the document, as they are written.</summary>
    /// <remarks>Read from <c>\1Ole10Native</c> ([MS-OLEDS]).</remarks>
    public OlePackageInfo? Package => Info.Package;

    /// <summary>Gets a name for <see cref="OpenNativeData"/> without any path: the label of a package, else the object name with the extension of the content.</summary>
    public string? FileName => Home is null ? null : NativeDataExtractor.GetFileName(this, Info);

    /// <summary>Gets the extension of <see cref="FileName"/> without a dot, or <see langword="null"/> when it has none.</summary>
    public string? FileExtension => FileName is { } name && Path.GetExtension(name) is { Length: > 1 } extension ? extension[1..] : null;

    /// <summary>Gets the content type of an embedded package, when it is known.</summary>
    internal string? ContentType { get; init; }

    /// <summary>Gets the extension of the part of an embedded package without a dot, when it is known.</summary>
    internal string? Extension { get; init; }

    /// <summary>Gets the programmatic identifier of the object that the data came with.</summary>
    internal string? ProgId { get; init; }

    /// <summary>Gets the name of the object that the data came with.</summary>
    internal string? ObjectName { get; init; }

    /// <summary>Gets the presentation whose blob store holds the data.</summary>
    internal Presentation? Home { get; init; }

    /// <summary>Gets the part of the loaded file that the data is, when it came from one. It can be read without the store, which has to read all of it for its hash.</summary>
    internal OpcPart? Part { get; init; }

    /// <summary>Gets a value that tells whether <see cref="Data"/> is known, so that using it reads nothing.</summary>
    internal bool IsInStore => _data.IsValueCreated;

    /// <summary>Gets or sets what the risk classifier found, or <see langword="null"/> before it ran. The data never changes, so its flags do not either.</summary>
    internal OleRiskFlags? Risk
    {
        get => (OleRiskFlags?)_risk;
        set => _risk = value;
    }

    /// <summary>Gets the kind by the signature alone, which is what a save needs.</summary>
    internal OleDataKind SignatureKind => _signature.Value;

    private OleObjectInfo Info
    {
        get
        {
            if (_info is null)
            {
                _ = Interlocked.CompareExchange(ref _info, Read(), null);
            }

            return _info;
        }
    }

    /// <summary>Opens the original file where it is known: the file of a package, an OOXML package, the content stream of a known type, else the whole part (FR-MED-113). Nothing is run.</summary>
    /// <returns>A read-only stream that the caller disposes.</returns>
    /// <exception cref="InvalidOperationException">The data is not part of a presentation.</exception>
    /// <remarks>Reads <c>\1Ole10Native</c> ([MS-OLEDS]) of a package and the streams of a compound file ([MS-CFB]).</remarks>
    public Stream OpenNativeData()
    {
        Presentation home = Home ?? throw new InvalidOperationException("The data is not part of a presentation.");
        return NativeDataExtractor.Open(this, Info, home);
    }

    /// <summary>Gives the same data in the store of another presentation.</summary>
    /// <param name="home">The presentation.</param>
    /// <param name="data">The bytes in its store.</param>
    /// <returns>The data.</returns>
    internal OleEmbeddedData CopyTo(Presentation home, BlobId data)
    {
        OleDataKind kind = SignatureKind;
        return new OleEmbeddedData(data, kind) { ContentType = ContentType, Extension = Extension, ProgId = ProgId, ObjectName = ObjectName, Home = home };
    }

    /// <summary>Opens a compound file of the store. Damage that the container reader can repair is repaired.</summary>
    /// <param name="content">The seekable bytes, which the caller disposes after the result.</param>
    /// <returns>The file, or <see langword="null"/> when it cannot be read.</returns>
    internal static CompoundFile? TryOpen(Stream content)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Callback(static _ => DiagnosticAction.Continue)));
        try
        {
            return CompoundFile.Open(content, scope);
        }
        catch (PowerSharpException)
        {
            return null;
        }
    }

    // Only the directory, \1CompObj and the header of \1Ole10Native are read (NFR-MED-006).
    private OleObjectInfo Read()
    {
        if (SignatureKind != OleDataKind.CompoundFile || Home is null)
        {
            return new OleObjectInfo(IsValid: false, null, null, null, 0);
        }

        using Stream content = Home.Blobs.Get(Data).OpenRead();
        using CompoundFile? file = TryOpen(content);
        if (file is null)
        {
            Home.EditDiagnostics?.Report(DiagnosticDescriptors.InvalidOLECompoundFilePreserved);
            return new OleObjectInfo(IsValid: false, null, null, null, 0);
        }

        Guid? classId = file.Root.ClassId == Guid.Empty ? null : file.Root.ClassId;
        CompObjStream? compObj = null;
        OlePackageInfo? package = null;
        long offset = 0;
        try
        {
            if (file.Root.GetStream(CompObjStream.Name) is { } compObjEntry)
            {
                using Stream stream = compObjEntry.OpenRead();
                compObj = CompObjStream.Read(stream);
            }

            bool isPackage = classId == PackageObjectWriter.PackageClassId || ProgId == PackageObjectWriter.PackageProgId || compObj?.ProgId == PackageObjectWriter.PackageProgId;
            if (isPackage && file.Root.GetStream(Ole10NativeStream.Name) is { } native)
            {
                using Stream stream = native.OpenRead();
                package = Ole10NativeStream.Read(stream, out offset);
            }
        }
        catch (PowerSharpException)
        {
            // A damaged stream leaves its values unknown; the part is kept.
            Home.EditDiagnostics?.Report(DiagnosticDescriptors.InvalidOLECompoundFilePreserved);
        }

        return new OleObjectInfo(IsValid: true, classId, compObj, package, offset);
    }
}

/// <summary>What a <c>\1Ole10Native</c> package says about the embedded file. The texts are untrusted data of the document.</summary>
/// <param name="Label">The label, which in files of Windows' packager is the name of the source file.</param>
/// <param name="SourcePath">The path of the file that was packaged.</param>
/// <param name="TempPath">The temporary path that the package names.</param>
/// <param name="DataLength">The length of the embedded file in bytes.</param>
/// <remarks>Read from <c>\1Ole10Native</c> ([MS-OLEDS]).</remarks>
public sealed record OlePackageInfo(string Label, string? SourcePath, string? TempPath, long DataLength);

/// <summary>What was read from a compound file.</summary>
internal sealed record OleObjectInfo(bool IsValid, Guid? ClassId, CompObjStream? CompObj, OlePackageInfo? Package, long PackageDataOffset);
