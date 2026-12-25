// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Conformance.Determinism;

/// <summary>
/// Every output under every instruction set that this processor can be told not to use (FR-TST-280, FR-PDF-391, FR-RAS-420): a kernel for wide vectors that rounds in another way than the one for narrow
/// vectors, or than the scalar one, changes a hash. The other architecture has its own kernels, so the hashes are also compared between the RIDs (<c>tools/determinism/CompareHashes.cs</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("FR-TST-280")]
public sealed class InstructionSetTests
{
    public static IEnumerable<string> Settings => EnvironmentVariation.InstructionSetSettings;

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(600_000)]
    [DynamicData(nameof(Settings))]
    public void EverySubject_GivesTheSameBytesWithoutTheInstructionSets(string setting)
    {
        (string Name, byte[] Data)[] inputs = DeterminismDecks.Built();
        EnvironmentVariation variation = EnvironmentVariation.Altered with { InstructionSets = setting };

        IReadOnlyList<byte[]> child = DeterminismHarness.RunInChild(new DeterminismSubject("all subjects", DeterminismHashes.Produce), inputs, variation);

        List<string> differences = [];
        for (int i = 0; i < inputs.Length; i++)
        {
            string[] expected = Encoding.UTF8.GetString(DeterminismHashes.Produce(inputs[i].Data)).Split('\n');
            string[] actual = Encoding.UTF8.GetString(child[i]).Split('\n');
            Assert.HasCount(expected.Length, actual);
            differences.AddRange(expected.Zip(actual).Where(static pair => pair.First != pair.Second).Select(pair => $"{inputs[i].Name}: {pair.First.Split('\t')[0]}"));
        }

        Assert.IsEmpty(differences, $"These outputs are others under {variation}:\n{string.Join('\n', differences)}");
    }

    /// <summary>Without its letters, the font for machines without the corpus would give pages without text, and the hashes of them say nothing about text.</summary>
    [TestMethod]
    public void TheBuiltFont_HasTheLettersOfTheDecks()
    {
        using var provider = FontProvider.Create(DeterminismFonts.Built);
        FontFace face = provider.Resolve(new FontRequest(DeterminismFonts.Built.DefaultRegularFont)).Face!;

        foreach (int letter in "Office\u00C5\u0428\u4E2D\u65E5\u0627\u05E9")
        {
            Assert.IsTrue(face.TryGetGlyph(letter, out ushort glyph), letter.ToString("X4", CultureInfo.InvariantCulture));
            Assert.IsFalse(face.GetOutline(glyph).Path.IsEmpty);
        }
    }
}
