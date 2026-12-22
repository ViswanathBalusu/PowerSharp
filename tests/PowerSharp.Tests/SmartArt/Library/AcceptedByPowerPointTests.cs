// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>
/// The faults for which PowerPoint 16.0 build 20625 drops a layout definition without a message and uses its own (docs/smartart/engine-notes.md). No layout of
/// the library may have one.
/// </summary>
[TestClass]
[Requirement("FR-SMA-097")]
public sealed class AcceptedByPowerPointTests
{
    public static IEnumerable<object[]> Layouts => SmartArtLibrary.BuiltIn.Layouts.Where(static info => info.IsAvailable).Select(static info => new object[] { info.Layout });

    [TestMethod]
    [DynamicData(nameof(Layouts))]
    public void Layout_HasNoFaultThatPowerPointHides(SmartArtLayout layout)
    {
        Assert.IsTrue(SmartArtLibrary.BuiltIn.TryGetLayout(layout, out LayoutDefinition? definition));

        Assert.AreEqual(string.Empty, Faults(definition));
    }

    [TestMethod]
    [DataRow("<dgm:layoutNode name=\"a\"><dgm:alg type=\"lin\"/><dgm:layoutNode name=\"a\"><dgm:alg type=\"sp\"/></dgm:layoutNode></dgm:layoutNode>", "the name a is there twice")]
    [DataRow("<dgm:layoutNode name=\"a\"><dgm:alg type=\"lin\"/><dgm:forEach name=\"b\" axis=\"ch\"/><dgm:forEach name=\"b\" axis=\"ch\"/></dgm:layoutNode>", "the name b is there twice")]
    [DataRow("<dgm:layoutNode name=\"a\"><dgm:alg type=\"lin\"/><dgm:forEach name=\"a\" axis=\"ch\"/></dgm:layoutNode>", "the name a is there twice")]
    [DataRow("<dgm:layoutNode name=\"a\"/>", "a has no algorithm")]
    [DataRow("<dgm:layoutNode name=\"a\"><dgm:choose name=\"c\"><dgm:if name=\"d\" func=\"cnt\" op=\"gte\" val=\"1\"><dgm:alg type=\"lin\"/></dgm:if></dgm:choose></dgm:layoutNode>", "a has no algorithm")]
    [DataRow("<dgm:layoutNode name=\"a\"><dgm:alg type=\"lin\"/><dgm:choose name=\"c\"><dgm:if name=\"d\" func=\"var\" arg=\"dir\" op=\"equ\" val=\"left\"/></dgm:choose></dgm:layoutNode>", "d compares with left")]
    [DataRow("<dgm:layoutNode name=\"a\"><dgm:alg type=\"lin\"/><dgm:choose name=\"c\"><dgm:if name=\"d\" func=\"cnt\" op=\"equ\" val=\"1.5\"/></dgm:choose></dgm:layoutNode>", "d compares with 1.5")]
    [DataRow("<dgm:layoutNode name=\"a\"><dgm:choose name=\"c\"><dgm:if name=\"d\" func=\"cnt\" op=\"gte\" val=\"1\"><dgm:alg type=\"lin\"/></dgm:if><dgm:else name=\"e\"><dgm:alg type=\"sp\"/></dgm:else></dgm:choose></dgm:layoutNode>", "")]
    public void Faults_AreFound(string root, string expected)
    {
        Assert.AreEqual(expected, Faults(DefinitionXml.Read(root)!));
    }

    private static string Faults(LayoutDefinition definition)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var faults = new List<string>();
        Visit([definition.Root]);
        return string.Join("; ", faults);

        void Visit(IReadOnlyList<LayoutElement> elements)
        {
            foreach (LayoutElement element in elements)
            {
                switch (element)
                {
                    case LayoutNode node:
                        CheckName(node.Name);
                        if (!HasAlgorithm(node.Children))
                        {
                            faults.Add(node.Name + " has no algorithm");
                        }

                        Visit(node.Children);
                        break;
                    case ForEachElement loop:
                        CheckName(loop.Name);
                        Visit(loop.Children);
                        break;
                    case ChooseElement choose:
                        CheckName(choose.Name);
                        foreach (IfElement branch in choose.Branches)
                        {
                            CheckName(branch.Name);
                            if (!IsFunctionValue(branch.Value))
                            {
                                faults.Add(branch.Name + " compares with " + branch.Value);
                            }

                            Visit(branch.Children);
                        }

                        CheckName(choose.Else?.Name);
                        Visit(choose.Else?.Children ?? []);
                        break;
                    default:
                        break;
                }
            }
        }

        // One set for every kind of element: PowerPoint also refuses a loop with the name of a layout node.
        void CheckName(string? name)
        {
            if (!string.IsNullOrEmpty(name) && !names.Add(name))
            {
                faults.Add("the name " + name + " is there twice");
            }
        }
    }

    // Whichever branch counts, there is an algorithm.
    private static bool HasAlgorithm(IReadOnlyList<LayoutElement> elements)
    {
        return elements.Any(static element => element is AlgorithmElement || (element is ChooseElement { Else: { } otherwise } choose && HasAlgorithm(otherwise.Children) && choose.Branches.All(static branch => HasAlgorithm(branch.Children))));
    }

    // ST_FunctionValue of ECMA-376 part 1 section 21.4: an integer, a boolean, or a token of the direction, branch style, animation and resize types.
    private static bool IsFunctionValue(string value)
    {
        return int.TryParse(value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out _)
            || value is "true" or "false" or "norm" or "rev" or "l" or "r" or "hang" or "std" or "init" or "none" or "one" or "branch" or "lvl" or "ctr" or "exact" or "rel";
    }
}
