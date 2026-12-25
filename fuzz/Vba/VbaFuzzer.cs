// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Vba;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;
using PowerSharp.Vba.Risk;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Fuzz.Vba;

// The targets of the VBA readers (T33.10.05, FR-VBA-184, TR-VBA-007). A reader that refuses its input through the error model ends the run with a PowerSharpException, which the
// oracle accepts; anything else that escapes is a finding. No target runs a macro: there is no code that could. Regression seeds are under seeds/<target> next to this file, and
// tests/PowerSharp.Tests/Vba/FuzzRegressionTests.cs replays them.

/// <summary>Base of the VBA targets.</summary>
internal abstract class VbaFuzzTarget : IFuzzTarget
{
    public abstract string Name { get; }

    public abstract FuzzInputFormat InputFormat { get; }

    public abstract IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; }

    public virtual IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => true;

    public abstract FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope);

    private protected static FuzzRunResult Result(int elements, string content)
    {
        string hash = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(content.AsSpan())));
        return new FuzzRunResult(elements, TextInput.Ok, string.Create(CultureInfo.InvariantCulture, $"{elements}|{hash}"));
    }
}

/// <summary>The compressed container of a module or of the <c>dir</c> stream ([MS-OVBA] 2.4.1). What a container decompresses to is compressed again and has to come back.</summary>
internal sealed class VbaCompressionTarget : VbaFuzzTarget
{
    public override string Name => "vba-compression";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // The normal and the maximum compression examples of [MS-OVBA] 3.2.
        (byte[])[0, .. Convert.FromHexString("012FB000236161616263646582660070616768696A013808616B6C00206D6E6F700671027004007273747576107778797A002C")],
        (byte[])[0, 0x01, 0x03, 0xB0, 0x02, 0x61, 0x45, 0x00],
        (byte[])[0, .. VbaCompressor.Compress(Encoding.ASCII.GetBytes(VbaFuzzInputs.SampleSource()))],

        // Built: a full stored chunk, a chunk of literals and copies, a short stored chunk.
        (byte[])[1, 0, 1, 0x61, 0x62, 3, 6, 0x08, 0x61, 0x62, 0x63, 0x05, 0x20, 0x64, 1, 2, 0x0D, 0x0A, 0x20],
    ];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("Module1");
        stream.SetContent(VbaFuzzInputs.Container(input));
        using VbaDecompressedBuffer? source = ModuleReader.ReadSourceBytes(stream, 0, scope, "VBA/Module1");
        if (source is null)
        {
            return Result(0, string.Empty);
        }

        using VbaDecompressedBuffer again = VbaDecompressor.Decompress(VbaCompressor.Compress(source.Span));
        if (!again.Span.SequenceEqual(source.Span))
        {
            throw new InvalidOperationException("What was compressed again does not decompress to the same bytes.");
        }

        return Result(source.Length, Encoding.Latin1.GetString(source.Span));
    }
}

/// <summary>The records of the <c>dir</c> stream: the project information, the references and the modules ([MS-OVBA] 2.3.4.2).</summary>
internal sealed class VbaDirTarget : VbaFuzzTarget
{
    public override string Name => "vba-dir";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        (byte[])[0, .. VbaFuzzInputs.SampleDir()],

        // Built: a code page, a name, a registered reference and one module.
        (byte[])[1, 2, 2, 0xE4, 0x04, 3, 1, 0x50, 10, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12, 2, 1, 0, 17, 1, 0x4D, 29, 4, 0, 0, 0, 0, 21, 0, 25, 0, 13, 0],
    ];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var dir = new DirStreamReader(VbaFuzzInputs.DirRecords(input), scope);
        DirProjectInformation information = dir.ReadProjectInformation();
        DirReferences references = ReferenceReader.Read(dir);
        DirModulesSection section = ModuleReader.ReadRecords(dir, scope);
        return Result(
            references.Items.Count + section.Modules.Count,
            string.Join('|', [information.Name, .. references.Items.Select(static r => r.Reference.Name), .. section.Modules.Select(static m => m.Name)]));
    }
}

/// <summary>The <c>PROJECT</c> and <c>PROJECTwm</c> streams ([MS-OVBA] 2.3.1 and 2.3.3): the first byte selects one.</summary>
internal sealed class VbaProjectTextTarget : VbaFuzzTarget
{
    public override string Name => "vba-project-text";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Encoding.ASCII.GetBytes(VbaFuzzInputs.SampleProjectText),
        (byte[])[0xFF, .. "Module1\0"u8, .. Encoding.Unicode.GetBytes("Module1\0"), .. "Class1\0"u8, .. Encoding.Unicode.GetBytes("Class1\0"), 0, 0],
    ];

    public override IReadOnlyList<string> Dictionary { get; } =
        ["Document=", "/&H", "Module=", "Class=", "BaseClass=", "Package={", "CMG=\"", "DPB=\"", "GC=\"", "[Host Extender Info]", "[Workspace]", "\r\n", "HelpContextID=\"", "ExeName32="];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!input.IsEmpty && input[0] == 0xFF)
        {
            ProjectWmData names = ProjectWmReader.Parse(input[1..], Encoding.Latin1);
            return Result(names.Entries.Count, string.Join('|', names.Entries.Select(static entry => entry.UnicodeName)));
        }

        ProjectStreamData data = ProjectStreamReader.Parse(input, Encoding.Latin1);
        data.ApplyTo(new VbaProject());
        return Result(data.Lines.Count, string.Join('|', data.Lines.Select(static line => line.Text)));
    }
}

/// <summary>The stored signature of a project ([MS-OSHARED] 2.3.2), verified against an empty trust store.</summary>
internal sealed class VbaSignatureTarget : VbaFuzzTarget
{
    private static readonly byte[] s_projectText = Encoding.ASCII.GetBytes(VbaFuzzInputs.SampleProjectText);
    private static readonly byte[] s_dir = VbaFuzzInputs.SampleDir();

    public override string Name => "vba-signature";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // The lengths and offsets of DigSigInfoSerialized with a signature that is an empty ContentInfo of signedData, and an empty certificate store.
        (byte[])
        [
            0x40, 0, 0, 0, 8, 0, 0, 0, 0x11, 0, 0, 0, 0x2C, 0, 0, 0, 0x14, 0, 0, 0, 0x3D, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0x30, 0x0F, 0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x07, 0x02, 0xA0, 0x02, 0x30, 0x00,
            0, 0, 0, 0, 0x43, 0x45, 0x52, 0x54, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        ],

        // The content that is signed: the digest of the first form, SHA-256.
        (byte[])
        [
            0xFF, 0x30, 0x29, 0x30, 0x0E, 0x06, 0x0A, 0x2B, 0x06, 0x01, 0x04, 0x01, 0x82, 0x37, 0x02, 0x01, 0x1D, 0x04, 0x00, 0x30, 0x17, 0x30, 0x0D, 0x06, 0x09, 0x60, 0x86, 0x48, 0x01, 0x65, 0x03, 0x04, 0x02, 0x01, 0x05, 0x00,
            0x04, 0x06, 1, 2, 3, 4, 5, 6,
        ],
    ];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!input.IsEmpty && input[0] == 0xFF)
        {
            VbaSignedDigest? digest = VbaSignatureBlob.ReadDigest(input[1..].ToArray());
            return Result(digest is null ? 0 : 1, digest is null ? string.Empty : digest.AlgorithmOid + Convert.ToHexString(digest.Digest));
        }

        // A trust store of its own with nothing in it: the certificate store of the machine is never read.
        var options = new VerificationOptions
        {
            ChainPolicy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true },
            VerificationTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        };
        var blob = VbaSignatureBlob.Read(input.ToArray());
        using var reader = new VbaProjectReader(VbaFuzzInputs.Source(VbaFuzzInputs.Project(s_dir, s_projectText, input.ToArray())), scope);
        IReadOnlyList<VbaSignatureResult> results = VbaSignatureVerifier.Verify(reader, options);
        return Result(blob is null ? 0 : 1 + blob.Certificates.Count, string.Join('|', results.Select(static result => result.Validity)));
    }
}

/// <summary>A whole <c>vbaProject.bin</c>: it is read, scanned, edited, written and read again.</summary>
internal sealed class VbaProjectTarget : VbaFuzzTarget
{
    public override string Name => "vba-project";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Cfb;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
        [VbaFuzzInputs.Project(VbaFuzzInputs.SampleDir(), Encoding.ASCII.GetBytes(VbaFuzzInputs.SampleProjectText), [1, 2, 3])];

    public override IReadOnlyList<string> Dictionary { get; } =
        [CfbSeeds.Wide("VBA"), CfbSeeds.Wide("dir"), CfbSeeds.Wide("PROJECT"), CfbSeeds.Wide("PROJECTwm"), CfbSeeds.Wide("Module1"), CfbSeeds.Wide("UserForm1"), CfbSeeds.Wide("__SRP_0")];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        VbaProject project = VbaProjectLoader.FromBinary(input.ToArray(), VbaReadOptions.Default, scope);
        int macros = MacroEnumerator.Enumerate(project).Count;
        int findings = MacroScanner.Scan(project).Findings.Count;
        int modules = project.Modules.Count;
        if (project.Modules.Find("Fuzzed") is null)
        {
            project.Modules.AddStandardModule("Fuzzed").SourceCode = "Sub Added()\r\nEnd Sub\r\n";
            byte[] written;
            try
            {
                written = project.ToBinary(scope);
            }
            catch (InvalidOperationException)
            {
                // An entry of the damaged file has a name that a compound file cannot hold: the documented refusal of the writer (FR-PKG-364).
                return Result(modules, "unwritable");
            }

            VbaProject again = VbaProjectLoader.FromBinary(written, VbaReadOptions.Default, scope);
            if (again.Modules.Find("Fuzzed") is null)
            {
                throw new InvalidDataException("The written project has lost the module that was added.");
            }
        }

        return Result(modules, string.Create(CultureInfo.InvariantCulture, $"{project.Name}|{macros}|{findings}"));
    }
}

/// <summary>The source of a module: the list of macros and the static scan.</summary>
internal sealed class VbaSourceTarget : VbaFuzzTarget
{
    public override string Name => "vba-source";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [Encoding.UTF8.GetBytes(VbaFuzzInputs.SampleSource())];

    public override IReadOnlyList<string> Dictionary { get; } =
        ["Sub ", "End Sub", "Function ", "Declare PtrSafe ", " Lib \"", " _\r\n", "\"\"", "Rem ", "'", "Chr(", "CreateObject(", "Shell ", "Auto_Open", "Attribute VB_Name = \"", ": ", "#If ", "\r\n"];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var project = new VbaProject();
        project.Modules.AddStandardModule("Module1").SourceCode = TextInput.Decode(input);
        IReadOnlyList<VbaMacro> macros = MacroEnumerator.Enumerate(project);
        MacroScanResult scan = MacroScanner.Scan(project, cancellationToken: scope.Cancellation);
        return Result(macros.Count + scan.Findings.Count, string.Join('|', scan.Findings.Select(static finding => finding.RuleId)));
    }
}
