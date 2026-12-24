// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Odf;

/// <summary>The packages around the inputs of the OpenDocument targets (T23.26.01). The tests of the library also compile this file, to replay the seeds as the targets read them.</summary>
internal static class OdfFuzzDocuments
{
    /// <summary>The password of the encryption target.</summary>
    public const string Password = "fuzz";

    private const string PresentationType = "application/vnd.oasis.opendocument.presentation";

    /// <summary>A manifest without encryption.</summary>
    public const string PlainManifest =
        "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" manifest:version=\"1.3\">"
        + "<manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.3\" manifest:media-type=\"" + PresentationType + "\"/>"
        + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>"
        + "<manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"/>"
        + "<manifest:file-entry manifest:full-path=\"Object 1/\" manifest:version=\"1.3\" manifest:media-type=\"application/vnd.oasis.opendocument.chart\"/>"
        + "<manifest:file-entry manifest:full-path=\"Pictures/a.png\" manifest:media-type=\"image/png\"/></manifest:manifest>";

    private const string Content =
        "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" office:version=\"1.3\">"
        + "<office:body><office:presentation><draw:page draw:name=\"a\"/></office:presentation></office:body></office:document-content>";

    private static readonly byte[] s_salt = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];

    /// <summary>The content part, deflated.</summary>
    private static readonly byte[] s_deflated = Deflate(Encoding.UTF8.GetBytes(Content));

    /// <summary>The content part, encrypted with AES-256 in CBC mode, one PBKDF2 iteration, the salt also as the initialization vector.</summary>
    private static readonly byte[] s_encrypted = Encrypt(s_deflated);

    /// <summary>A manifest whose <c>content.xml</c> has the encryption data of <see cref="Package"/>.</summary>
    /// <param name="algorithm">The name of the cipher.</param>
    /// <param name="derivation">The attributes of the key derivation.</param>
    /// <param name="checksumType">The type of the checksum.</param>
    /// <returns>The XML.</returns>
    public static string EncryptedManifest(string algorithm, string derivation, string checksumType)
    {
        byte[] head = s_deflated[..Math.Min(1024, s_deflated.Length)];
        string checksum = Convert.ToBase64String(checksumType.Contains("256", StringComparison.Ordinal) ? SHA256.HashData(head) : Sha1(head));
        string salt = Convert.ToBase64String(s_salt);
        return "<manifest:manifest xmlns:manifest=\"urn:oasis:names:tc:opendocument:xmlns:manifest:1.0\" xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\" manifest:version=\"1.3\">"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:version=\"1.3\" manifest:media-type=\"" + PresentationType + "\"/>"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"" + Content.Length.ToString(CultureInfo.InvariantCulture) + "\">"
            + "<manifest:encryption-data manifest:checksum-type=\"" + checksumType + "\" manifest:checksum=\"" + checksum + "\">"
            + "<manifest:algorithm manifest:algorithm-name=\"" + algorithm + "\" manifest:initialisation-vector=\"" + salt + "\"/>"
            + "<manifest:key-derivation " + derivation + " manifest:salt=\"" + salt + "\"/>"
            + "<manifest:start-key-generation manifest:start-key-generation-name=\"http://www.w3.org/2000/09/xmldsig#sha256\" manifest:key-size=\"32\"/>"
            + "</manifest:encryption-data></manifest:file-entry></manifest:manifest>";
    }

    /// <summary>Puts a manifest into a package with a content part.</summary>
    /// <param name="manifest">The bytes of the manifest.</param>
    /// <param name="isEncrypted">Whether the content part is the encrypted one.</param>
    /// <returns>The package.</returns>
    public static byte[] Package(ReadOnlySpan<byte> manifest, bool isEncrypted)
    {
        var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "mimetype", Encoding.ASCII.GetBytes(PresentationType));
            Add(zip, "META-INF/manifest.xml", manifest);
            Add(zip, "content.xml", isEncrypted ? s_encrypted : Encoding.UTF8.GetBytes(Content));
            Add(zip, "styles.xml", "<office:document-styles xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" office:version=\"1.3\"/>"u8);
        }

        return output.ToArray();
    }

    /// <summary>Describes what a load read: every page with its shapes, the transitions, the effects and the repairs.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The number of pages and shapes, and the description.</returns>
    public static (int Elements, string Digest) Describe(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var digest = new StringBuilder();
        int elements = 0;
        foreach (SlideMaster master in presentation.Masters)
        {
            elements += Append(digest, master);
            foreach (SlideLayout layout in master.Layouts)
            {
                elements += Append(digest, layout);
            }
        }

        foreach (Slide slide in presentation.Slides)
        {
            elements += Append(digest, slide);
            _ = digest.Append(slide.Transition?.Kind).Append(slide.Timing is { HasRoot: true } timing ? timing.MainSequence.Effects.Count : 0);
        }

        foreach (LoadRepair repair in presentation.LoadReport.Repairs)
        {
            _ = digest.Append(CultureInfo.InvariantCulture, $"repair|{repair.Code}|{repair.Occurrences}\n");
        }

        return (elements, digest.ToString());
    }

    /// <summary>A package without encryption.</summary>
    /// <returns>The package.</returns>
    public static byte[] PlainPackage()
    {
        return Package(Encoding.UTF8.GetBytes(PlainManifest), isEncrypted: false);
    }

    private static int Append(StringBuilder digest, SlideBase page)
    {
        int count = 0;
        foreach (Shape shape in page.Shapes.Descendants())
        {
            count++;
            _ = digest.Append(shape.Kind).Append('|').Append(shape.GetEffectiveFrame().Value).Append('|');
            if (shape is AutoShape auto)
            {
                _ = digest.Append(auto.GetEffectiveGeometry().Value?.GetType().Name).Append('|').Append(auto.GetEffectiveFormat().Fill.Value?.GetType().Name).Append('|');
                _ = auto.TextBody is { } body ? digest.Append(AgentText.GetText(body)) : digest;
            }

            _ = digest.Append('\n');
        }

        return count + 1;
    }

    private static void Add(ZipArchive zip, string name, ReadOnlySpan<byte> content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, name == "mimetype" ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using Stream stream = entry.Open();
        stream.Write(content);
    }

    private static byte[] Deflate(byte[] content)
    {
        var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(content);
        }

        return output.ToArray();
    }

    private static byte[] Encrypt(byte[] deflated)
    {
        using var aes = Aes.Create();
        aes.Key = Derive(SHA256.HashData(Encoding.UTF8.GetBytes(Password)));
        return aes.EncryptCbc(deflated, s_salt);
    }

#pragma warning disable CA5350, CA5379 // OpenDocument defines the key derivation with HMAC-SHA1 and one of the checksums with SHA-1; nothing is protected here.
    private static byte[] Derive(byte[] startKey)
    {
        return Rfc2898DeriveBytes.Pbkdf2(startKey, s_salt, 1, HashAlgorithmName.SHA1, 32);
    }

    private static byte[] Sha1(byte[] content)
    {
        return SHA1.HashData(content);
    }
#pragma warning restore CA5350, CA5379
}
