// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Filters;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>
/// One encryption of the text <see cref="Text"/> in the object 7 2: the entries of the encryption dictionary, the file key and the encrypted text. The values
/// were computed outside this library from the algorithms of ISO 32000-2 section 7.6.4, with an RC4 and an AES that were checked against the published vectors
/// ("Key"/"Plaintext" and FIPS 197 appendix C) and the hashes of the Python standard library.
/// </summary>
internal sealed record EncryptionVector(string Name, int Version, int Revision, string Key, string Owner, string User, string Cipher)
{
    /// <summary>The permissions of every vector: print, and nothing else.</summary>
    public const int Permissions = -3900;

    public const string Text = "Secret text";

    public const string FileId = "000102030405060708090A0B0C0D0E0F";

    public static readonly PdfReference Object = new(7, 2);

    public static readonly EncryptionVector R2 = new(
        "R2", 1, 2, "5BCA57DE33",
        "94E8854419662A774442FB072E3D9F19E9D130EC09A4D0061E78FE920F7AB62F",
        "7583689CBFA52C3A3485ABE4B8F9F02683ED11E66E0D49520E29FF91D4934A1B",
        "7B8393CD553F97DB7044F3");

    public static readonly EncryptionVector R3Short = new(
        "R3-40", 2, 3, "5360565F42",
        "3C48AD62008FAFCB228B7DB3C43A1090BC5B56E9B1556E89FC0656FD291F4908",
        "A4BDD5E5C5EF852D7A2BDBE5E755287300000000000000000000000000000000",
        "8563348DA7EE7E706536D5");

    public static readonly EncryptionVector R3 = new(
        "R3-128", 2, 3, "D8A877668FCA34F823931D1EEF80FE70",
        "0BA30F5F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671",
        "16BD3470261172CCDA56B3BC776585A200000000000000000000000000000000",
        "214758EBDB4EABB8B6011F");

    public static readonly EncryptionVector R4 = new(
        "R4", 4, 4, "D8A877668FCA34F823931D1EEF80FE70",
        "0BA30F5F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671",
        "16BD3470261172CCDA56B3BC776585A200000000000000000000000000000000",
        "303132333435363738393A3B3C3D3E3FE758279E7024327DF734C63AA9CDF98C");

    public static readonly EncryptionVector R4OpenMetadata = new(
        "R4-metadata", 4, 4, "7DFECD55E54707EF3C95C5BF9E48545B",
        "0BA30F5F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671",
        "BC66334E41C7812FBAA7CE3232687FBE00000000000000000000000000000000",
        "303132333435363738393A3B3C3D3E3FDD50E34584D3D22073B8CFB9026A4289")
    { EncryptMetadata = false };

    public static readonly EncryptionVector R6 = new(
        "R6", 5, 6, "808182838485868788898A8B8C8D8E8F909192939495969798999A9B9C9D9E9F",
        "86324BB58B500689E8D8EA69BBD6ABDB992E02CD0CC65C06793B263148E20AFF6F76616C73616C746F6B657973616C74",
        "42B8DEEEE3E15533A11A9C9FD34F9D88CCEA734702129A2757F014AABE16435A7576616C73616C74756B657973616C74",
        "303132333435363738393A3B3C3D3E3F3C0404DBAD9FB98D125C67B13BF4B0B7")
    {
        OwnerKey = "75FD8043FF4060D51391DCDE447EF16FCB76D00981F5F8C44AB5B106BFA69A35",
        UserKey = "589D6CE1EAEADF734B09CAFFB4781A25B4320CD177D3BF8525582F994D5E485D",
    };

    public static IReadOnlyList<EncryptionVector> All { get; } = [R2, R3Short, R3, R4, R4OpenMetadata, R6];

    /// <summary>The <c>/Perms</c> entry of the vector with a 256-bit key.</summary>
    public const string Perms = "4A70820696182B0B17C4FC6EAAA243CF";

    public bool EncryptMetadata { get; init; } = true;

    public string OwnerKey { get; init; } = string.Empty;

    public string UserKey { get; init; } = string.Empty;

    /// <summary>The user password. With 256 bits it has characters that SASLprep changes: a combining diaeresis and the Roman numeral nine.</summary>
    public string UserPassword => Version == 5 ? "pa\u0308ss\u2168" : "us\u00E9r";

    public string OwnerPassword => Version == 5 ? "own\u00E9r" : "owner";

    public byte[] KeyBytes => Convert.FromHexString(Key);

    public byte[] CipherBytes => Convert.FromHexString(Cipher);

    public LegacyEncryption Legacy => new(
        Revision, Key.Length / 2, Convert.FromHexString(Owner), Convert.FromHexString(User), Permissions, Convert.FromHexString(FileId), EncryptMetadata);

    public Aes256Encryption Aes256 => new(
        Convert.FromHexString(Owner), Convert.FromHexString(User), Convert.FromHexString(OwnerKey), Convert.FromHexString(UserKey));

    public string Dictionary
    {
        get
        {
            var text = new StringBuilder(string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Filter /Standard /V {Version} /R {Revision} /Length {Key.Length * 4} /P {Permissions} /O <{Owner}> /U <{User}>"));
            if (Version >= 4)
            {
                _ = text.Append(" /CF << /StdCF << /CFM /").Append(Version == 4 ? "AESV2" : "AESV3").Append(" /AuthEvent /DocOpen >> >> /StmF /StdCF /StrF /StdCF");
            }

            if (Version == 5)
            {
                _ = text.Append(" /OE <").Append(OwnerKey).Append("> /UE <").Append(UserKey).Append("> /Perms <").Append(Perms).Append('>');
            }

            return text.Append(EncryptMetadata ? " >>" : " /EncryptMetadata false >>").ToString();
        }
    }

    public CryptFilterSet Filters(FilterTestContext context)
    {
        return CryptFilterSet.Read(context.Dictionary(Dictionary), Version, Direct);
    }

    /// <summary>Resolves values that are never references.</summary>
    public static PdfObject Direct(PdfObject? value)
    {
        return value ?? PdfNull.Instance;
    }

    public override string ToString()
    {
        return Name;
    }
}
