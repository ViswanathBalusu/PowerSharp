// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Fuzz;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-012")]
public sealed class RandomDisplayListGeneratorTests
{
    [TestMethod]
    public void TheSameSeed_GivesTheSameList()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            GeneratedScene first = RandomDisplayListGenerator.Generate(seed);
            GeneratedScene second = RandomDisplayListGenerator.Generate(seed);
            Assert.IsNull(DisplayListComparer.FindFirstDifference(first.Page, second.Page), $"seed {seed}");
            Assert.AreEqual((first.Width, first.Height, first.DeviceTransform), (second.Width, second.Height, second.DeviceTransform), $"seed {seed}");
        }

        Assert.IsNotNull(DisplayListComparer.FindFirstDifference(RandomDisplayListGenerator.Generate(1).Page, RandomDisplayListGenerator.Generate(2).Page));
    }

    [TestMethod]
    public void AThousandSeeds_CoverEveryCommandAndPaintKind_AndPassTheValidator()
    {
        var opcodes = new HashSet<Opcode>();
        var paints = new HashSet<PaintKind>();
        var sizes = new HashSet<(int, int)>();
        bool vector = false;
        for (int seed = 0; seed < 1000; seed++)
        {
            GeneratedScene scene = RandomDisplayListGenerator.Generate(seed);
            DisplayListValidator.Validate(scene.Page);
            sizes.Add((scene.Width, scene.Height));
            Add(opcodes, scene.Page.Commands);
            for (int i = 0; i < scene.Page.Resources.SubListCount; i++)
            {
                Add(opcodes, scene.Page.Resources.SubLists[new SubListId(i)].Commands);
            }

            for (int i = 0; i < scene.Page.Resources.PaintCount; i++)
            {
                paints.Add(scene.Page.Resources.Paints[new PaintId(i)].Kind);
            }

            for (int i = 0; i < scene.Page.Resources.ImageCount; i++)
            {
                vector |= scene.Page.Resources.Images[new ImageId(i)] is ImageResource { IsVector: true };
            }
        }

        foreach (Opcode opcode in Enum.GetValues<Opcode>())
        {
            Assert.IsTrue(opcode == Opcode.None || opcodes.Contains(opcode), opcode.ToString());
        }

        CollectionAssert.AreEquivalent(Enum.GetValues<PaintKind>(), new List<PaintKind>(paints));
        Assert.IsTrue(vector);
        Assert.IsTrue(sizes.Contains((1, 1)));
        Assert.IsTrue(sizes.Contains((RandomDisplayListGenerator.Widest, 1)));
    }

    [TestMethod]
    public void EveryInvalidInput_IsRejectedByTheValidator()
    {
        var kinds = new HashSet<InvalidKind>();
        for (int seed = 0; seed < 100; seed++)
        {
            InvalidScene scene = RandomDisplayListGenerator.GenerateInvalid(seed);
            kinds.Add(scene.Kind);
            _ = Assert.Throws<ArgumentException>(() => DisplayListValidator.Validate(scene.Commands, scene.Payloads, scene.Resources), $"seed {seed} {scene.Kind}");
        }

        Assert.AreEqual(Enum.GetValues<InvalidKind>().Length, kinds.Count);
    }

    private static void Add(HashSet<Opcode> opcodes, ReadOnlySpan<Command> commands)
    {
        foreach (Command command in commands)
        {
            opcodes.Add(command.Opcode);
        }
    }
}
