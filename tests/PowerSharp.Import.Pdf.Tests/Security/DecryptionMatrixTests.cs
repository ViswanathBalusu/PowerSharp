// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>
/// The decryption matrix (T31.05.06, TR-IMP-004): one document that qpdf encrypted with every method, revision and kind of password, with clear metadata, and, made by a script and
/// checked with qpdf, with crypt filters that differ. Each file is opened with each of its passwords, and its page, title, metadata, attachment and signature have to be those of the
/// document. The files are in <c>corpus/pdf/encrypted/manifest.json</c>, which <c>eng/interop/make-pdf-encryption-fixtures.py</c> writes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-004")]
[Requirement("FR-IMP-080")]
[Requirement("FR-IMP-082")]
[Requirement("FR-IMP-083")]
public sealed class DecryptionMatrixTests
{
    private static readonly Lazy<Manifest> s_manifest = new(Read);

    public static IEnumerable<object[]> Files => s_manifest.Value.Files.Where(static file => file.Supported).Select(static file => new object[] { file.Name });

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void EachFile_DecryptsToTheDocumentWithEachPassword(string name)
    {
        Fixture fixture = s_manifest.Value.Files.Single(file => file.Name == name);
        foreach ((string password, PdfAccess access) in new[] { (fixture.UserPassword, PdfAccess.User), (fixture.OwnerPassword, PdfAccess.Owner) })
        {
            var context = new PdfOpenContext();
            using var document = new PdfDocument(context.Open(fixture.Bytes, password.Length == 0 ? null : password));

            PdfSecurity security = document.Open.Security!;
            Assert.AreEqual(fixture.Revision, security.Revision);
            Assert.AreEqual(fixture.KeyBits, security.KeyBits);
            if (fixture.Producer == "script")
            {
                Assert.AreEqual(s_manifest.Value.Permissions, security.Permissions);
            }

            Assert.AreEqual(access, security.Access);
            Assert.AreEqual(fixture.Method, security.Method switch { PdfCryptMethod.Rc4 => "V2", PdfCryptMethod.AesV2 => "AESV2", PdfCryptMethod.AesV3 => "AESV3", _ => "Identity" });
            foreach ((string part, byte[] data) in Parts(document))
            {
                Assert.AreEqual(s_manifest.Value.Parts[part], Convert.ToHexStringLower(SHA256.HashData(data)), part + " with the password of the " + access);
            }

            Assert.IsFalse(document.Open.Repaired);
            Assert.AreEqual(0, context.Count("PS3106"));
        }
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void EachFile_RefusesAnotherPassword(string name)
    {
        Fixture fixture = s_manifest.Value.Files.Single(file => file.Name == name);
        if (fixture.UserPassword.Length == 0)
        {
            // The empty password opens the file, so another one only leaves the permissions in force.
            using var document = new PdfDocument(new PdfOpenContext().Open(fixture.Bytes, "another"));
            Assert.AreEqual(PdfAccess.User, document.Open.Security!.Access);
            return;
        }

        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => new PdfOpenContext().Open(fixture.Bytes, "another"));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => new PdfOpenContext().Open(fixture.Bytes));
    }

    // Revision 5 has no published definition of its password hash that the project may use (FR-IMP-080, open question 31 of spec 31): it is refused and not read wrongly.
    [TestMethod]
    [Requirement("FR-IMP-086")]
    public void RevisionFive_IsRefused()
    {
        Fixture fixture = s_manifest.Value.Files.Single(static file => !file.Supported);
        var context = new PdfOpenContext();

        Assert.AreEqual(5, fixture.Revision);
        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => context.Open(fixture.Bytes, fixture.UserPassword));
        Assert.AreEqual("PS3117", exception.Code.ToString());
    }

    [TestMethod]
    public void TheMatrix_IsComplete()
    {
        Fixture[] files = s_manifest.Value.Files;
        foreach ((string method, int revision, int bits) in new[] { ("V2", 2, 40), ("V2", 3, 128), ("V2", 4, 128), ("AESV2", 4, 128), ("AESV3", 5, 256), ("AESV3", 6, 256) })
        {
            Fixture[] made = [.. files.Where(file => file.Producer == "qpdf" && file.Method == method && file.Revision == revision && file.KeyBits == bits)];
            string cell = method + " revision " + revision;
            Assert.IsTrue(made.Any(static file => file.UserPassword.Length > 0 && file.OwnerPassword != file.UserPassword), cell + " with a user and an owner password");
            if (revision is 2 or 3 or 6 || method == "AESV2")
            {
                Assert.IsTrue(made.Any(static file => file.UserPassword.Length == 0), cell + " with an empty user password");
            }

            if (revision is 4 or 6)
            {
                Assert.IsTrue(made.Any(static file => !file.EncryptMetadata), cell + " with clear metadata");
            }
        }

        // Each place of a crypt filter has Identity in one file and a method in another, for both kinds of key.
        foreach (int revision in new[] { 4, 6 })
        {
            IReadOnlyDictionary<string, string>[] filters = [.. files.Where(file => file.Revision == revision && file.CryptFilters.Count > 0).Select(static file => file.CryptFilters)];
            foreach (string place in new[] { "streams", "strings" })
            {
                Assert.IsTrue(filters.Any(filter => filter[place] == "Identity"), place + " with Identity in revision " + revision);
                Assert.IsTrue(filters.Any(filter => filter[place] != "Identity"), place + " with a method in revision " + revision);
            }

            Assert.IsTrue(filters.Any(static filter => filter.ContainsKey("embeddedFiles")), "embedded files in revision " + revision);
            Assert.IsTrue(filters.Any(static filter => filter.ContainsKey("metadata")), "a stream with a Crypt filter in revision " + revision);
        }

        Assert.IsTrue(files.Any(static file => file.UserPassword.Any(static c => c is > '\u007F' and <= '\u00FF')), "a password outside of ASCII");
        Assert.IsTrue(files.Any(static file => file.UserPassword.Any(static c => c > '\u00FF')), "a password outside of Latin-1");
    }

    private static IEnumerable<(string Part, byte[] Data)> Parts(PdfDocument document)
    {
        PdfObject page = document.Store.Resolve(Entry(document, "Pages", "Kids").AsArray()![0]);
        yield return ("content", Decode(document, Child(document, page, "Contents")));
        yield return ("title", Child(document, document.Store.Resolve(document.Open.Info), "Title").AsString()!.Bytes.ToArray());
        yield return ("metadata", Decode(document, Entry(document, "Metadata")));
        PdfArray names = Entry(document, "Names", "EmbeddedFiles", "Names").AsArray()!;
        Assert.AreEqual("note.txt", Encoding.ASCII.GetString(names[0]!.AsString()!.Bytes));
        yield return ("attachment", Decode(document, Child(document, document.Store.Resolve(names[1]), "EF", "F")));
        PdfObject field = document.Store.Resolve(Entry(document, "AcroForm", "Fields").AsArray()![0]);
        yield return ("signature", Child(document, field, "V", "Contents").AsString()!.Bytes.ToArray());
    }

    private static PdfObject Entry(PdfDocument document, params string[] path)
    {
        return Child(document, document.Open.Catalog, path);
    }

    private static PdfObject Child(PdfDocument document, PdfObject parent, params string[] path)
    {
        return path.Aggregate(parent, (current, key) => document.Store.Resolve(current.AsDictionary()!.Get(Encoding.ASCII.GetBytes(key))));
    }

    private static byte[] Decode(PdfDocument document, PdfObject stream)
    {
        return document.Streams.Decode(stream.AsStream()!).Data.ToArray();
    }

    private static Manifest Read()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        string path = Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "corpus", "pdf", "encrypted", "manifest.json");
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        JsonElement root = json.RootElement;
        return new Manifest(
            root.GetProperty("permissions").GetInt32(),
            root.GetProperty("parts").EnumerateObject().ToDictionary(static part => part.Name, static part => part.Value.GetProperty("sha256").GetString()!),
            [.. root.GetProperty("files").EnumerateArray().Select(static file => new Fixture(
                file.GetProperty("name").GetString()!,
                file.GetProperty("producer").GetString()!,
                file.GetProperty("method").GetString()!,
                file.GetProperty("revision").GetInt32(),
                file.GetProperty("keyBits").GetInt32(),
                file.GetProperty("encryptMetadata").GetBoolean(),
                !file.TryGetProperty("supported", out _),
                file.TryGetProperty("cryptFilters", out JsonElement filters)
                    ? filters.EnumerateObject().ToDictionary(static filter => filter.Name, static filter => filter.Value.GetString()!)
                    : [],
                file.GetProperty("userPassword").GetString()!,
                file.GetProperty("ownerPassword").GetString()!,
                file.GetProperty("pdf").GetBytesFromBase64()))]);
    }

    private sealed record Manifest(int Permissions, IReadOnlyDictionary<string, string> Parts, Fixture[] Files);

    private sealed record Fixture(
        string Name,
        string Producer,
        string Method,
        int Revision,
        int KeyBits,
        bool EncryptMetadata,
        bool Supported,
        IReadOnlyDictionary<string, string> CryptFilters,
        string UserPassword,
        string OwnerPassword,
        byte[] Bytes);
}
