// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the target registry of T36.06.02 (FR-TST-211, NFR-NFR-170) and of the registered targets.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TargetRegistryTests
{
    private const int CampaignParts = 8;

    private static readonly string[] s_expectedTargets =
    [
        "activex", "agent-request", "animation-filter", "animation-formula", "animation-timing", "binding-template", "c2pa-manifest", "ccitt", "cfb", "cff",
        "cff-charstrings", "chart-render", "chart-style", "charts", "command-line", "crypt-session", "cryptoapi-signature", "css-declarations", "custom-geometry",
        "data-spaces", "deck-as-code", "detector", "detector-cfb", "detector-zip", "document-model", "door-a2a-request", "door-a2ui-action", "door-agui-input",
        "door-interaction-response", "door-operations", "element-ref", "embedded-programs", "emf-export", "encryption-info", "eot", "flat-opc", "formatting", "glb", "gltf-mesh",
        "guide-formula", "html-import", "icc", "image-bmp", "image-decode", "image-gif", "image-ico", "image-import", "image-jpeg", "image-png", "image-sniffer", "image-tiff",
        "image-webp", "inkml", "label-info", "latex", "markdown", "markdown-blocks", "markdown-import", "markdown-inlines", "markdown-link-references", "markdown-subset",
        "mathml", "mce", "media-probe", "metafile", "metafile-emf", "metafile-emfplus", "metafile-wmf", "motion-path", "mtx", "mtx-blocks", "number-format",
        "odf-document", "odf-encryption", "odf-geometry", "odf-manifest", "odf-package", "ole-compobj", "ole-embedded", "ole-native", "omml", "opc-content-types",
        "opc-core-properties", "opc-part-names", "opc-relationships", "pdf-cmap", "pdf-content", "pdf-document", "pdf-encryption", "pdf-export", "pdf-filters",
        "pdf-font-isolation", "pdf-import", "pdf-jbig2", "pdf-jpx", "pdf-objects", "pdf-page", "pdf-type1", "pptx-reader", "psdl", "raster", "safe-xml", "scene-build",
        "sfnt", "shape-import", "shape-tree",
        "shaping", "shaping-layout", "signature-xml", "slide-import", "spreadsheet-formula", "subrip", "svg", "svg-export", "svg-path", "table-styles", "tables",
        "template-binding", "text-body", "theme-load", "unicodemath", "vba-compression", "vba-dir", "vba-project", "vba-project-text", "vba-signature", "vba-source", "web-template", "webvtt", "woff", "woff2", "woff2-tables", "workbook-import", "workbook-package", "xliff", "xps-export",
        "zip-differential", "zip-entries", "zip-prescan", "zip-recovery",
    ];

    [TestMethod]
    [Requirement("FR-TST-211")]
    public void CreateDefault_RegistersEveryTargetByName()
    {
        var registry = TargetRegistry.CreateDefault();

        CollectionAssert.AreEqual(s_expectedTargets, registry.Targets.Select(static target => target.Name).ToArray());
        foreach (string name in s_expectedTargets)
        {
            Assert.IsTrue(registry.TryGet(name, out IFuzzTarget? target));
            Assert.AreEqual(name, target.Name);
        }

        Assert.IsFalse(registry.TryGet("Markdown", out _), "Names are case-sensitive.");
    }

    [TestMethod]
    public void Register_DuplicateName_Throws()
    {
        TargetRegistry registry = new TargetRegistry().Register(new RecordingTarget("same"));

        Assert.ThrowsExactly<ArgumentException>(() => registry.Register(new RecordingTarget("same")));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("../escape")]
    [DataRow("-leading")]
    [DataRow("with space")]
    public void Register_InvalidName_Throws(string name)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new TargetRegistry().Register(new RecordingTarget(name)));
    }

    [TestMethod]
    [Requirement("FR-TST-213")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void DefaultTargets_Seeds_PassTheOracle()
    {
        List<string> failures = [];
        foreach (IFuzzTarget target in TargetRegistry.CreateDefault().Targets)
        {
            Assert.IsNotEmpty(target.Seeds, $"{target.Name} has no seed.");
            foreach (ReadOnlyMemory<byte> seed in target.Seeds)
            {
                FuzzExecution execution = Engine.RunInput(target, seed.Span);
                if (execution.Verdict.Primary is { } violation)
                {
                    failures.Add($"{target.Name}: {violation.Kind} {violation.Message}");
                }
            }
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }

    [TestMethod]
    [Requirement("FR-TST-218")]
    [TestCategory(TestCategories.Fuzz)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(CampaignParts - 1)]
    public void DefaultTargets_ShortCampaign_FindsNothingAndGrowsTheCorpus(int part)
    {
        // All targets in one test take longer than a test may on a slow runner, so each part runs every eighth target. The rows have to be all parts.
        Assert.AreEqual(CampaignParts, typeof(TargetRegistryTests).GetMethod(nameof(DefaultTargets_ShortCampaign_FindsNothingAndGrowsTheCorpus))!.GetCustomAttributes(typeof(DataRowAttribute), false).Length);

        // A small, fixed-seed version of the smoke run: every target accepts the mutated inputs of 500 steps without a finding.
        var engine = new Engine();
        List<string> failures = [];
        foreach (IFuzzTarget target in TargetRegistry.CreateDefault().Targets.Where((_, index) => index % CampaignParts == part))
        {
            FuzzCampaignResult result = engine.Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 500, MaxDuration = TimeSpan.FromSeconds(60) });
            failures.AddRange(result.Findings.Select(finding => $"{target.Name}: {finding.Kind} {finding.Message}"));
            Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, $"{target.Name} found no new behaviour in 500 inputs.");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
    }
}
