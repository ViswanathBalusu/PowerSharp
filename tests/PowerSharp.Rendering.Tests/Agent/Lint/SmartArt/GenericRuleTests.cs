// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Lint;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent.Lint.SmartArt;

/// <summary>The generic rules on SmartArt and the catalog of its codes (T18.26.05, FR-SMA-333, FR-SMA-334).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-333")]
[Requirement("FR-SMA-334")]
public sealed partial class GenericRuleTests
{
    [TestMethod]
    public void ASmartArtFrameWithoutAlternativeText_IsReported()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4));
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicBlockList);
        var linter = new DeckLinter(new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build());

        LintFinding finding = linter.Lint(presentation).Findings.Single(static each => each.RuleId == "PSL3810");
        frame.AltText = "Steps";

        Assert.AreEqual(ElementRef.Of(frame).ToString(), finding.Ref.ToString());
        Assert.IsFalse(linter.Lint(presentation).Findings.Any(static each => each.RuleId == "PSL3810"));
    }

    [TestMethod]
    public void EverySmartArtCodeOfTheRegistry_HasACatalogEntryWithRemediation()
    {
        string root = RepositoryRoot();
        string catalog = File.ReadAllText(Path.Combine(root, "docs", "agents", "catalog", "smartart.md"));
        string registry = File.ReadAllText(Path.Combine(root, "eng", "diagnostics", "registry.json"));
        string[] codes = [.. SmartArtCode().Matches(registry).Select(static match => match.Groups[1].Value)];

        Assert.IsGreaterThan(40, codes.Length);
        foreach (string code in codes)
        {
            string? row = catalog.Split('\n').SingleOrDefault(line => line.StartsWith("| [" + code + "]", System.StringComparison.Ordinal));
            Assert.IsNotNull(row, code);
            string remediation = row.TrimEnd().TrimEnd('|');
            Assert.IsGreaterThan(8, remediation[(remediation.LastIndexOf('|') + 1)..].Trim().Length, code);
        }
    }

    [GeneratedRegex("\"code\": \"(PS(?:A|L)?18\\d\\d)\"")]
    private static partial Regex SmartArtCode();

    private static string RepositoryRoot()
    {
        for (var folder = new DirectoryInfo(System.AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException("The repository root was not found.");
    }
}
