// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fonts;

/// <summary>The bundled CMaps (T31.12.03).</summary>
[TestClass]
[Requirement("FR-IMP-194")]
[Requirement("FR-IMP-198")]
public sealed class PredefinedCMapTests
{
    // One character of each collection in several encodings: the text of the code must be the character whose code it is.
    // GB 2312 0xB0A1 and U+554A; Big Five 0xA440 and U+4E00; Shift JIS 0x889F, EUC 0xB0A1 and U+4E9C; KS X 1001 0xB0A1 and U+AC00.
    [TestMethod]
    [DataRow("GB-EUC-H", 0xB0A1, "GB1", "\u554A")]
    [DataRow("GBK-EUC-H", 0xB0A1, "GB1", "\u554A")]
    [DataRow("UniGB-UCS2-H", 0x554A, "GB1", "\u554A")]
    [DataRow("UniGB-UTF16-V", 0x554A, "GB1", "\u554A")]
    [DataRow("B5pc-H", 0xA440, "CNS1", "\u4E00")]
    [DataRow("ETen-B5-V", 0xA440, "CNS1", "\u4E00")]
    [DataRow("UniCNS-UCS2-H", 0x4E00, "CNS1", "\u4E00")]
    [DataRow("90ms-RKSJ-H", 0x889F, "Japan1", "\u4E9C")]
    [DataRow("90ms-RKSJ-V", 0x889F, "Japan1", "\u4E9C")]
    [DataRow("EUC-H", 0xB0A1, "Japan1", "\u4E9C")]
    [DataRow("H", 0x3021, "Japan1", "\u4E9C")]
    [DataRow("UniJIS-UTF16-H", 0x4E9C, "Japan1", "\u4E9C")]
    [DataRow("KSC-EUC-H", 0xB0A1, "Korea1", "\uAC00")]
    [DataRow("KSCms-UHC-V", 0xB0A1, "Korea1", "\uAC00")]
    [DataRow("UniKS-UCS2-H", 0xAC00, "Korea1", "\uAC00")]
    public void Samples_LeadToTheirCharacter(string name, int code, string ordering, string text)
    {
        CMap map = PredefinedCMaps.Find(name)!;

        PdfCode read = map.ReadCode([(byte)(code >> 8), (byte)code]);

        Assert.AreEqual(new PdfCode((uint)code, 2), read);
        Assert.IsTrue(map.TryGetCid(read, out int cid));
        Assert.AreEqual(text, PredefinedCMaps.FindUnicode("Adobe", ordering)!.GetText((uint)cid, 2));
        Assert.AreEqual(name.EndsWith('V'), map.IsVertical);
        Assert.IsTrue(PredefinedCMaps.TryGetOrdering(name, out string? implied));
        Assert.AreEqual(ordering, implied);
    }

    [TestMethod]
    public void Archive_HasEveryNameOfTheStandard()
    {
        string[] files = Directory.GetFiles(FontTestDocument.RepositoryPath("eng", "adobe", "cmaps")).Select(Path.GetFileName).Where(n => n != "LICENSE.md").ToArray()!;

        Assert.HasCount(59, files);
        Assert.HasCount(59 + 5, PredefinedCMaps.Names);
        foreach (string name in files)
        {
            Assert.IsNotNull(PredefinedCMaps.Find(name), name);
        }

        Assert.AreSame(CMap.IdentityH, PredefinedCMaps.Find("Identity-H"));
        Assert.AreSame(CMap.IdentityV, PredefinedCMaps.Find("Identity-V"));
        Assert.IsNull(PredefinedCMaps.Find("Identity"));
        Assert.IsNull(PredefinedCMaps.Find(null));
        Assert.IsNull(PredefinedCMaps.FindUnicode("Other", "Japan1"));
        Assert.IsNull(PredefinedCMaps.FindUnicode("Adobe", "Identity"));
    }

    // Reads the files of Adobe with the CMap parser and compares them with the archive, which another reader compiled.
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Archive_HasTheContentOfTheFiles(int part)
    {
        string[] files =
        [
            .. Directory.GetFiles(FontTestDocument.RepositoryPath("eng", "adobe", "cmaps")),
            .. Directory.GetFiles(FontTestDocument.RepositoryPath("eng", "adobe", "ucs2")),
        ];
        foreach (string file in files.Order(StringComparer.Ordinal).Where((f, i) => i % 4 == part && !Path.GetFileName(f).StartsWith("LICENSE", StringComparison.Ordinal)))
        {
            string name = Path.GetFileName(file);
            var context = new PdfOpenContext();
            CMap expected = CMapParser.Parse(File.ReadAllBytes(file), context.Guard, context.Limits, PredefinedCMaps.Find);
            CMap actual = PredefinedCMaps.Find(name)!;

            Assert.AreEqual(0, context.Count("PS3104") + context.Count("PS3119"), name);
            Assert.AreEqual(name, expected.Name);
            Assert.AreEqual(expected.IsVertical, actual.IsVertical, name);
            Assert.AreEqual(expected.Parent?.Name, actual.Parent?.Name, name);
            CollectionAssert.AreEquivalent(expected.Codespaces.ToArray(), actual.Codespaces.ToArray(), name);
            for (int length = 1; length <= 4; length++)
            {
                // All codes of one and two bytes, and a sample of the longer ones.
                uint step = length <= 2 ? 1u : length == 3 ? 977u : 65521u;
                ulong end = 1UL << (8 * length);
                if (expected.Codespaces.ToArray().All(c => c.Length != length))
                {
                    continue;
                }

                for (ulong value = 0; value < end; value += step)
                {
                    var code = new PdfCode((uint)value, length);
                    bool found = expected.TryGetCid(code, out int cid);
                    if (found != actual.TryGetCid(code, out int actualCid) || cid != actualCid || expected.GetNotdefCid(code) != actual.GetNotdefCid(code)
                        || expected.GetText(code.Value, length) != actual.GetText(code.Value, length))
                    {
                        Assert.Fail($"{name} at {value:x}");
                    }
                }
            }
        }
    }
}
