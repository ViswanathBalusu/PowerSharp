// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The encryption dictionary of the PDF import (T31.05.01 to T31.05.04; spec 31 FR-IMP-080 to FR-IMP-086). The input is an encryption dictionary, which also
/// holds the <c>/ID</c> of the trailer, followed by one separator byte and encrypted data. It is opened with a fixed password, and then the data and the
/// strings of the dictionary itself are decrypted as the object 7 2: with the key that the password gave, and with a fixed key for every version, so that
/// dictionaries whose password check fails reach the decryption too.
/// </summary>
/// <remarks>
/// A run fails (an <see cref="InvalidOperationException"/>, which the oracle does not accept) when decrypted data is longer than the encrypted data.
/// </remarks>
internal sealed class PdfEncryptionTarget : IFuzzTarget
{
    // The user password of the seeds, which is made for them.
    private const string Password = "us\u00E9r";

    private const string Entries4 =
        " /P -3900 /ID [<000102030405060708090A0B0C0D0E0F>] /O <0BA30F5F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671>";

    // The password of these entries is another one, so that they end at the password check; the fixed key reaches AESV3.
    private const string Entries6 =
        "<< /Filter /Standard /V 5 /R 6 /P -3900 /CF << /StdCF << /CFM /AESV3 >> >> /StmF /StdCF /StrF /StdCF"
        + " /O <86324BB58B500689E8D8EA69BBD6ABDB992E02CD0CC65C06793B263148E20AFF6F76616C73616C746F6B657973616C74>"
        + " /U <42B8DEEEE3E15533A11A9C9FD34F9D88CCEA734702129A2757F014AABE16435A7576616C73616C74756B657973616C74>"
        + " /OE <75FD8043FF4060D51391DCDE447EF16FCB76D00981F5F8C44AB5B106BFA69A35>"
        + " /UE <589D6CE1EAEADF734B09CAFFB4781A25B4320CD177D3BF8525582F994D5E485D> /Perms <4A70820696182B0B17C4FC6EAAA243CF> >>";

    private static readonly PdfImportLimits s_limits = new() { MaxObjectNesting = 8 };
    private static readonly PdfReference s_object = new(7, 2);

    public string Name => "pdf-encryption";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed(
            "<< /Filter /Standard /V 1 /R 2 /P -3900 /ID [<000102030405060708090A0B0C0D0E0F>] /O <94E8854419662A774442FB072E3D9F19E9D130EC09A4D0061E78FE920F7AB62F>"
            + " /U <7583689CBFA52C3A3485ABE4B8F9F02683ED11E66E0D49520E29FF91D4934A1B> >>",
            "7B8393CD553F97DB7044F3"),
        Seed("<< /Filter /Standard /V 2 /R 3 /Length 128" + Entries4 + " /U <16BD3470261172CCDA56B3BC776585A200000000000000000000000000000000> >>", "214758EBDB4EABB8B6011F"),
        Seed(
            "<< /Filter /Standard /V 4 /R 4" + Entries4 + " /U <16BD3470261172CCDA56B3BC776585A200000000000000000000000000000000>"
            + " /CF << /StdCF << /CFM /AESV2 >> >> /StmF /StdCF /StrF /StdCF >>",
            "303132333435363738393A3B3C3D3E3FE758279E7024327DF734C63AA9CDF98C"),
        Seed(
            "<< /Filter /Standard /V 4 /R 4 /EncryptMetadata false" + Entries4 + " /U <BC66334E41C7812FBAA7CE3232687FBE00000000000000000000000000000000>"
            + " /CF << /StdCF << /CFM /V2 >> >> /StmF /StdCF /StrF /Identity /EFF /StdCF /Type /EmbeddedFile >>",
            "303132333435363738393A3B3C3D3E3F"),
        Seed(Entries6, "303132333435363738393A3B3C3D3E3F3C0404DBAD9FB98D125C67B13BF4B0B7"),
        Seed("<< /Filter /Adobe.PubSec /SubFilter /adbe.pkcs7.s5 /V 4 >>", "00"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "/Filter", "/Standard", "/V", "/R", "/Length", "/P", "/O", "/U", "/OE", "/UE", "/Perms", "/ID", "/CF", "/StdCF", "/CFM", "/V2", "/AESV2", "/AESV3", "/None",
        "/Identity", "/StmF", "/StrF", "/EFF", "/EncryptMetadata", "/Type", "/Metadata", "/XRef", "/Sig", "/ByteRange", "/Contents", "/Crypt", "/DecodeParms",
        "/Name", "true", "false", "null", "<<", ">>", "[", "]", "<", ">", "()", "0", "1", "2", "3", "4", "5", "6", "40", "128", "256", "-1", "4294967295",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name) };
        var names = new PdfNameTable(s_limits, guard);
        var parser = new PdfObjectParser(input, names, guard, s_limits, 0, null);
        PdfDictionary dictionary = parser.ReadObject().AsDictionary() ?? PdfDictionary.Empty;
        byte[] encrypted = input[Math.Min(parser.Position + 1, input.Length)..].ToArray();
        var store = new PdfObjectStore(encrypted, new NoObjects(), guard, s_limits, names);

        var digest = new StringBuilder();
        foreach (long version in (long[])[1, 4, 5])
        {
            var filters = CryptFilterSet.Read(dictionary, version, store.Resolve);
            using var decryptor = new ObjectDecryptor(new byte[version == 5 ? 32 : 16], filters, encryptMetadata: false, guard, store.Resolve);
            Decrypt(decryptor, dictionary, encrypted, digest);
        }

        // The behaviours that the engine looks for: the methods, whether data was damaged, and how the password check ended.
        var methods = CryptFilterSet.Read(dictionary, 4, store.Resolve);
        bool damaged = guard.Aggregator.GetCount(DiagnosticDescriptors.PdfDecodeError.Code) > 0;
        string outcome;
        try
        {
            using var password = PowerSharp.Security.SecretValue.FromChars(Password);
            using PdfSecurity? security = SecurityHandlerFactory.Open(store, dictionary, store.Resolve(dictionary.Get("ID"u8)).AsArray(), password, scope.Diagnostics);
            Decrypt(security!.Decryptor!, dictionary, encrypted, digest);
            outcome = string.Create(CultureInfo.InvariantCulture, $"{TextInput.Ok}-r{security.Revision}-{security.Access}").ToLowerInvariant();
        }
        catch (InvalidPasswordException)
        {
            outcome = TextInput.Ok + "-wrong-password";
        }
        catch (FeatureNotSupportedException)
        {
            outcome = TextInput.Ok + "-unsupported";
        }

        outcome += $"-{methods.Streams}-{methods.Strings}{(damaged ? "-damaged" : string.Empty)}".ToLowerInvariant();
        return new FuzzRunResult(1, outcome, digest.ToString());
    }

    private static void Decrypt(ObjectDecryptor decryptor, PdfDictionary dictionary, byte[] encrypted, StringBuilder digest)
    {
        ReadOnlyMemory<byte> data = decryptor.DecryptStream(dictionary, encrypted, s_object);
        if (data.Length > encrypted.Length)
        {
            throw new InvalidOperationException("The decrypted data is longer than the encrypted data.");
        }

        _ = digest.Append(Convert.ToHexString(SHA256.HashData(data.Span))).Append(' ');
        PdfDictionary strings = decryptor.DecryptStrings(dictionary, s_object).AsDictionary()!;
        if (strings.Count != dictionary.Count)
        {
            throw new InvalidOperationException("The decrypted dictionary has another number of entries.");
        }
    }

    private static ReadOnlyMemory<byte> Seed(string dictionary, string data)
    {
        return (byte[])[.. Encoding.ASCII.GetBytes(dictionary + "\n"), .. Convert.FromHexString(data)];
    }

    private sealed class NoObjects : IPdfObjectLocator
    {
        public int Size => 1;

        public PdfXrefEntry GetEntry(int objectNumber)
        {
            return PdfXrefEntry.Free;
        }
    }
}
