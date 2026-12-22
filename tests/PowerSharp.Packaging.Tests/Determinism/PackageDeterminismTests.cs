// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Determinism;

/// <summary>
/// The cross-RID determinism of the packages that the layer writes (T06.12.04, TR-PKG-015): a fixed set of ZIP packages, flat OPC documents and
/// compound files is written and the SHA-256 of each is compared with <c>package-golden.sha256</c>, which holds one value for all runtimes. CI runs
/// this test on every Tier 1 RID (the <c>test</c> matrix of <c>ci.yml</c>), so the same golden file is compared on each of them.
/// </summary>
/// <remarks>
/// A <c>deflate</c> package holds output of the Deflate encoder of the runtime (decision D-034), so a difference in it alone can come from the
/// runtime; every other difference is a defect of a writer. The ZIP writer by itself has its own golden set (<c>ZipDeterminismTests</c>). To renew
/// the file after an intended change, run this test: the failure message prints the observed lines in the format of the file.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("TR-PKG-015")]
public sealed class PackageDeterminismTests
{
    private static readonly IReadOnlyList<(string Name, string Kind, Func<byte[]> Write)> s_cases =
    [
        ("zip-stored", "fixed", static () => Zip(0)),
        ("zip-deflate6", "deflate", static () => Zip(6)),
        ("flat-opc", "fixed", Flat),
        ("cfb-v3", "fixed", static () => Compound(CfbVersion.V3)),
        ("cfb-v4", "fixed", static () => Compound(CfbVersion.V4)),
    ];

    [TestMethod]
    public void Golden_EveryPackageOfTheSet_HasTheHashOfTheGoldenFile()
    {
        Dictionary<string, (string Sha256, string Kind)> golden = File.ReadAllLines(GoldenPath())
            .Select(static l => l.Trim())
            .Where(static l => l.Length > 0 && l[0] != '#')
            .Select(static l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(static p => p[2], static p => (p[0], p[1]), StringComparer.Ordinal);
        var problems = new List<string>();
        var observed = new List<string>();
        foreach ((string name, string kind, Func<byte[]> write) in s_cases)
        {
            string actual = Sha256(write());
            observed.Add(actual + " " + kind + " " + name);
            if (!golden.TryGetValue(name, out (string Sha256, string Kind) line) || line.Kind != kind || line.Sha256 != actual)
            {
                problems.Add("'" + name + "' differs from the golden file" + (kind == "deflate" ? "; it holds output of the Deflate encoder of the runtime " + Environment.Version.ToString() + " (D-034)." : "."));
            }
        }

        CollectionAssert.AreEquivalent(s_cases.Select(static c => c.Name).ToArray(), golden.Keys.ToArray(), "Observed:" + Environment.NewLine + string.Join(Environment.NewLine, observed));
        Assert.IsEmpty(problems, string.Join(Environment.NewLine, [.. problems, "Observed, in the format of package-golden.sha256:", .. observed]));
    }

    [TestMethod]
    public void Packages_WrittenAgainUnderOtherCultures_AreIdentical()
    {
        var first = s_cases.ToDictionary(static c => c.Name, static c => Sha256(c.Write()), StringComparer.Ordinal);
        CultureInfo culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in TestGlobalization.IsInvariant ? [string.Empty] : new[] { "tr-TR", "de-DE", "ar-SA" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                foreach ((string Name, string Kind, Func<byte[]> Write) package in s_cases)
                {
                    Assert.AreEqual(first[package.Name], Sha256(package.Write()), package.Name + " under " + name);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static string Sha256(byte[] data)
    {
        return Convert.ToHexStringLower(SHA256.HashData(data));
    }

    private static string GoldenPath()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
        return Path.Combine(root, "tests", "PowerSharp.Packaging.Tests", "Determinism", "package-golden.sha256");
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    // A small presentation package with a non-ASCII part name, an external relationship, XML with characters that must be escaped, and binary content.
    private static OpcPackage Package()
    {
        const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
        var package = OpcPackage.Create();
        OpcPart main = Add(package, "/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", Xml("<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:sldIdLst/></p:presentation>"));
        var long_ = new StringBuilder("<t>");
        for (int i = 0; i < 4_000; i++)
        {
            _ = long_.Append(CultureInfo.InvariantCulture, $"<r n=\"{i}\">slide &amp; shape {i % 97} é 日本 &#x9;</r>");
        }

        OpcPart slide = Add(package, "/ppt/slides/slide1.xml", "application/vnd.openxmlformats-officedocument.presentationml.slide+xml", Xml(long_.Append("</t>").ToString()));
        OpcPart media = Add(package, "/ppt/media/image%C3%A9.bin", "application/octet-stream", [.. Enumerable.Range(0, 100_000).Select(static i => (byte)(((i * 31) + (i / 97)) % 251))]);
        _ = package.Relationships.AddInternal(Relationships + "officeDocument", main.Name, "rId1");
        _ = main.Relationships.AddInternal(Relationships + "slide", slide.Name, "rId2");
        _ = slide.Relationships.AddInternal(Relationships + "image", media.Name, "rId1");
        _ = slide.Relationships.Add(Relationships + "hyperlink", "https://example.org/?a=1&b=%20", TargetMode.External, "rId2");
        return package;
    }

    private static byte[] Xml(string root)
    {
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n" + root);
    }

    private static OpcPart Add(OpcPackage package, string name, string contentType, byte[] content)
    {
        OpcPart part = package.AddPart(PartName.Parse(name), contentType);
        using Stream stream = part.OpenWrite();
        stream.Write(content);
        return part;
    }

    private static byte[] Zip(int level)
    {
        using OpcPackage package = Package();
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();
        package.Save(output, new PackageWriteOptions { CompressionLevel = level }, partOrder: null, scope);
        return output.ToArray();
    }

    private static byte[] Flat()
    {
        using OpcPackage package = Package();
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();
        FlatOpcWriter.Write(package, output, new PackageWriteOptions(), partOrder: null, scope);
        return output.ToArray();
    }

    // Storages, a stream below the mini stream cutoff, one above it and an empty one, added in an order that is not the order of the directory.
    private static byte[] Compound(CfbVersion version)
    {
        using var file = CompoundFile.Create(version);
        file.Root.AddStream("Zulu").SetContent(new byte[] { 1, 2, 3 });
        CfbStorage storage = file.Root.AddStorage("Alpha");
        storage.AddStream("large").SetContent(Enumerable.Range(0, 70_000).Select(static i => (byte)(i % 253)).ToArray());
        storage.AddStream("empty").SetContent(ReadOnlyMemory<byte>.Empty);
        _ = storage.AddStorage("Nested").AddStream("\u0006DataSpaces");
        file.Root.AddStream("small").SetContent(new byte[4_095]);
        using OperationScope scope = NewScope();
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }
}
