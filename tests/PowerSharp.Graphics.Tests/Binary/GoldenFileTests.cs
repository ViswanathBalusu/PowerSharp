// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Binary;

// The golden PSDL files of tests/fixtures/psdl (T03.10.05, TR-DLS-001, TR-DLS-006): one file per conformance scene that the encoder can write,
// committed, read by these tests and by the decoder tests of the native core. The tests only read the files; the one way to rewrite them is
// the tool tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs, so an encoder change that alters a byte fails here until a person has run the
// tool and reviewed the diff. The expected values are the committed files and the scene texts, not anything computed from the decoder.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DLS-001")]
[Requirement("TR-DLS-006")]
public sealed class GoldenFileTests
{
    private const string Extension = ".psdl";
    private const string RegenerateAdvice = "If the encoder change is intended, run 'dotnet run tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs', review the byte changes and commit the files.";

    // The committed folder: tests/fixtures/psdl, next to the folder of the scenes.
    private static readonly string[] s_otherFiles = ["README.md"];

    private static string GoldenDirectory => Path.GetFullPath(Path.Combine(ConformanceScenes.SceneDirectory, "..", "fixtures", "psdl"));

    // ------------------------------------------------------------------ the encoder writes the committed bytes

    [TestMethod]
    [Requirement("TR-DLS-006")]
    public void EveryEncodableScene_EncodesToTheBytesOfItsGoldenFile()
    {
        int compared = 0;
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            byte[]? encoded = TryEncode(ConformanceScenes.Load(info.Name).List);
            if (encoded is null)
            {
                continue;
            }

            string path = Path.Combine(GoldenDirectory, info.Name + Extension);
            Assert.IsTrue(File.Exists(path), $"The scene \"{info.Name}\" has no golden file '{info.Name}{Extension}'. {RegenerateAdvice}");
            byte[] golden = File.ReadAllBytes(path);
            int difference = FirstDifference(golden, encoded);
            Assert.AreEqual(
                -1,
                difference,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The encoder output for \"{info.Name}\" differs from its golden file at byte {difference} (the golden has {golden.Length} bytes, the encoder wrote {encoded.Length}). {RegenerateAdvice}"));
            compared++;
        }

        Assert.IsGreaterThanOrEqualTo(60, compared);
    }

    [TestMethod]
    [Requirement("TR-DLS-006")]
    public void TheEncoder_WritesTheSameBytesTwice()
    {
        foreach (ConformanceSceneInfo info in ConformanceScenes.All.Take(8))
        {
            byte[]? first = TryEncode(ConformanceScenes.Load(info.Name).List);
            byte[]? second = TryEncode(ConformanceScenes.Load(info.Name).List);

            if (first is null)
            {
                Assert.IsNull(second, info.Name);
                continue;
            }

            CollectionAssert.AreEqual(first, second, info.Name);
        }
    }

    // ------------------------------------------------------------------ the files are the ones of the scenes, and nothing else

    [TestMethod]
    [Requirement("TR-DLS-001")]
    public void TheFolder_HoldsOneFilePerEncodableSceneAndNothingElseButItsReadme()
    {
        var expected = new List<string>();
        var notEncodable = new List<string>();
        foreach (ConformanceSceneInfo info in ConformanceScenes.All)
        {
            if (TryEncode(ConformanceScenes.Load(info.Name).List) is null)
            {
                notEncodable.Add(info.Name);
            }
            else
            {
                expected.Add(info.Name + Extension);
            }
        }

        string[] files = Directory.EnumerateFileSystemEntries(GoldenDirectory).Select(static f => Path.GetFileName(f)).OrderBy(static f => f, StringComparer.Ordinal).ToArray();
        string[] golden = files.Where(static f => f.EndsWith(Extension, StringComparison.Ordinal)).ToArray();

        CollectionAssert.AreEqual(expected.OrderBy(static f => f, StringComparer.Ordinal).ToArray(), golden, $"The golden files and the encodable scenes differ. {RegenerateAdvice}");
        CollectionAssert.AreEqual(s_otherFiles, files.Except(golden).ToArray(), "Only README.md may sit next to the golden files.");

        // Since minor version 1 every scene is encodable, so this loop finds nothing; a scene skipped for a reason other than a later minor
        // version of the format is a hole in the coverage, not a limit of the format.
        foreach (string name in notEncodable)
        {
            string reason = WhyNotEncodable(ConformanceScenes.Load(name).List);
            StringAssert.Contains(reason, "minor version 1", $"The scene \"{name}\" cannot be encoded for a reason other than minor version 1.");
        }
    }

    // ------------------------------------------------------------------ the files decode to the scenes

    [TestMethod]
    [Requirement("TR-DLS-001")]
    public void EveryGoldenFile_DecodesToTheTextOfItsScene()
    {
        int decoded = 0;
        foreach (string path in Directory.EnumerateFiles(GoldenDirectory, "*" + Extension).OrderBy(static f => f, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            ConformanceSceneInfo info = ConformanceScenes.Find(name);
            string sceneText = File.ReadAllText(ConformanceScenes.GetScenePath(ConformanceScenes.SceneDirectory, info), Encoding.UTF8).Replace("\r\n", "\n", StringComparison.Ordinal);
            byte[] golden = File.ReadAllBytes(path);

            DisplayList read = PsdlReader.Read(golden, new PsdlReadOptions { FontFaceResolver = new BoxFaces() });

            Assert.AreEqual(sceneText, DisplayListTextWriter.ToText(read), name);
            Assert.AreEqual(info.PageWidth, read.PageSize.Width, 0.001f, name);
            Assert.AreEqual(info.PageHeight, read.PageSize.Height, 0.001f, name);

            // Decoding and encoding again gives the file back, so the file is the canonical form of what it holds.
            var buffer = new ArrayBufferWriter<byte>();
            PsdlWriter.Write(read, buffer);
            CollectionAssert.AreEqual(golden, buffer.WrittenSpan.ToArray(), name);
            decoded++;
        }

        Assert.IsGreaterThanOrEqualTo(60, decoded);
    }

    [TestMethod]
    [Requirement("TR-DLS-001")]
    public void EveryGoldenFile_StartsWithTheHeaderOfAKnownVersion()
    {
        foreach (string path in Directory.EnumerateFiles(GoldenDirectory, "*" + Extension))
        {
            byte[] file = File.ReadAllBytes(path);

            // docs/formats/psdl.md section 3.1: magic "PSDL", major u16, minor u16, flags u32, section count u32, all little-endian. The
            // minor version is 1 for the scenes with a sweep gradient or a composite operator (T03.14.05), 2 for those with a screen tip or
            // the attributes of table cells and lists, and 0 for the others.
            Assert.IsGreaterThanOrEqualTo(16, file.Length, path);
            CollectionAssert.AreEqual("PSDL"u8.ToArray(), file.AsSpan(0, 4).ToArray(), path);
            Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(4)), path);
            Assert.IsLessThanOrEqualTo((ushort)2, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(6)), path);
            Assert.AreEqual(0u, BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(8)), path);
            Assert.AreEqual(0, file.Length % 8, "Every section is 8-byte aligned, so the file is too: " + path);
        }
    }

    // ------------------------------------------------------------------ helpers

    // The bytes of the encoder for a list, or null when the list needs a later minor version of the format.
    private static byte[]? TryEncode(DisplayList list)
    {
        try
        {
            var buffer = new ArrayBufferWriter<byte>();
            PsdlWriter.Write(list, buffer);
            return buffer.WrittenSpan.ToArray();
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    // The message of the exception that the encoder throws for a list it cannot write.
    private static string WhyNotEncodable(DisplayList list)
    {
        var buffer = new ArrayBufferWriter<byte>();
        return Assert.ThrowsExactly<NotSupportedException>(() => PsdlWriter.Write(list, buffer)).Message;
    }

    // The index of the first byte that differs, the shorter length when one is a prefix of the other, or -1 when they are equal.
    private static int FirstDifference(byte[] a, byte[] b)
    {
        int common = Math.Min(a.Length, b.Length);
        for (int i = 0; i < common; i++)
        {
            if (a[i] != b[i])
            {
                return i;
            }
        }

        return a.Length == b.Length ? -1 : common;
    }

    private sealed class BoxFaces : IFontFaceResolver
    {
        public IFontFaceRef? Resolve(FontFaceIdentity identity)
        {
            var face = new BoxGlyphFontFace(identity.Family, identity.Weight, identity.Style, identity.FaceIndex);
            return identity.Stretch == FontFaceStretch.Normal && face.Identity.Equals(identity) ? face : null;
        }
    }
}
