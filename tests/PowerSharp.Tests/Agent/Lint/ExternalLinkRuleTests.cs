// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The lint rules of linked resources, PSL0501 to PSL0503 (T05.07.04), over links that a fake source lists.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-313")]
[Requirement("TR-DIA-012")]
public sealed class ExternalLinkRuleTests
{
    private const string Shape = "slide:256/shape:2";

    private static readonly Uri s_folder = new("file:///C:/decks/talk.pptx");

    [TestMethod]
    public void Unresolvable_ReportsTheLinkThatTheResolverDoesNotFind()
    {
        int calls = 0;
        IResourceResolver resolver = ResourceResolvers.Callback((request, _) =>
        {
            calls++;
            Assert.AreEqual(ResourcePurpose.Lint, request.Purpose);
            return new ValueTask<ResourceResolution>(request.Target.EndsWith("here.png", StringComparison.Ordinal)
                ? new ResourceResolution.Provided(ResourceContent.FromBytes(new byte[] { 1 }, "image/png"))
                : new ResourceResolution.NotFound());
        });
        var options = new LintOptions { CheckExternalLinks = true, Resources = new ResourceResolutionOptions { Resolver = resolver } };

        LintFinding finding = Findings("PSL0501", options, Picture("https://example.com/here.png"), Picture("https://example.com/gone.png?key=secret")).Single();

        Assert.AreEqual(Shape, finding.Ref.ToString());
        Assert.AreEqual("https://example.com/gone.png", Value(finding, "target"));
        Assert.AreEqual("NotFound", Value(finding, "status"));
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public void Unresolvable_WithoutCheckExternalLinks_CallsNoResolver()
    {
        IResourceResolver resolver = ResourceResolvers.Callback(static (_, _) => throw new AssertFailedException("called"));
        var options = new LintOptions { Resources = new ResourceResolutionOptions { Resolver = resolver } };

        Assert.IsEmpty(Findings("PSL0501", options, Picture("https://example.com/gone.png")));
    }

    [TestMethod]
    public void Dependencies_AreCountedByKindInOneFinding()
    {
        LintFinding finding = Findings(
            "PSL0502",
            null,
            Picture("https://example.com/a.png"),
            new ExternalResourceInfo(ResourceKind.Video, Shape, "clip.mp4", null),
            Picture("b.png"),
            Hyperlink("https://example.com/")).Single();

        Assert.AreEqual("deck", finding.Ref.ToString());
        Assert.AreEqual(3, finding.Values.Single(static value => value.Name == "count").Number);
        Assert.AreEqual("Image 2, Video 1", Value(finding, "kinds"));
    }

    [TestMethod]
    [DataRow(@"\\server\share\a.png", "a UNC path")]
    [DataRow("//server/share/a.png", "a UNC path")]
    [DataRow("file://server/share/a.png", "a UNC path")]
    [DataRow("file:///C:/other/a.png", "a file outside the document folder")]
    [DataRow(@"C:\other\a.png", "a file outside the document folder")]
    [DataRow(@"..\a.png", "a file outside the document folder")]
    [DataRow("media/%2E%2E/%2E%2E/a.png", "a file outside the document folder")]
    [DataRow("ftp://example.com/a.png", "the scheme ftp")]
    public void UnsafeLink_IsReportedWithItsReason(string target, string reason)
    {
        LintOptions options = new() { Resources = new ResourceResolutionOptions { BaseUri = s_folder } };

        LintFinding finding = Findings("PSL0503", options, Picture(target)).Single();

        Assert.AreEqual(Shape, finding.Ref.ToString());
        Assert.AreEqual(reason, Value(finding, "reason"));
    }

    [TestMethod]
    [DataRow("https://example.com/a.png", true)]
    [DataRow("http://example.com/a.png", false)]
    [DataRow("media/a.png", false)]
    [DataRow(@"media\..\a.png", false)]
    [DataRow("file:///C:/decks/media/a.png", true)]
    [DataRow(@"C:\decks\a.png", true)]
    public void SafeLink_IsNotReported(string target, bool needsFolder)
    {
        var options = new LintOptions { Resources = new ResourceResolutionOptions { BaseUri = needsFolder ? s_folder : null } };

        Assert.IsEmpty(Findings("PSL0503", options, Picture(target)));
    }

    [TestMethod]
    public void Fixtures_EachRuleHasAPositiveAndANegativeDeck()
    {
        var kit = LintTestKit.For();
        var check = new LintOptions { CheckExternalLinks = true };
        foreach ((string rule, LintOptions? options, string target) in new (string, LintOptions?, string)[]
        {
            ("PSL0501", check, "https://example.com/a.png"),
            ("PSL0502", null, "a.png"),
            ("PSL0503", null, "ftp://example.com/a.png"),
        })
        {
            kit.Verify(new LintFixture
            {
                RuleId = rule,
                Options = options,
                Positive = () => Deck(Picture(target)),
                Negative = static () => Deck(Hyperlink("ftp://example.com/")),
            });
        }
    }

    private static ExternalResourceInfo Picture(string target)
    {
        return new ExternalResourceInfo(ResourceKind.Image, Shape, target, "rId3");
    }

    private static ExternalResourceInfo Hyperlink(string target)
    {
        return new ExternalResourceInfo(ResourceKind.Other, Shape, target, "rId4") { IsHyperlink = true };
    }

    private static Presentation Deck(params ExternalResourceInfo[] links)
    {
        Presentation presentation = ProbeEngine.Deck();
        presentation.RegisterExternalResourceSource(new Source(links));
        return presentation;
    }

    private static LintFinding[] Findings(string rule, LintOptions? options, params ExternalResourceInfo[] links)
    {
        using Presentation presentation = Deck(links);
        LintReport report = new DeckLinter().Lint(presentation, options);
        Assert.IsEmpty(report.Notes);
        return [.. report.Findings.Where(finding => finding.RuleId == rule)];
    }

    private static string? Value(LintFinding finding, string name)
    {
        return finding.Values.Single(value => value.Name == name).Text;
    }

    private sealed class Source(ExternalResourceInfo[] links) : IExternalResourceSource
    {
        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            return links;
        }
    }
}
