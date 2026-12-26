// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the target registry of T36.06.02 (FR-TST-211, NFR-NFR-170) and of the registered targets.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TargetRegistryTests
{
    private static readonly string[] s_expectedTargets =
    [
        "activex", "agent-request", "animation-filter", "animation-formula", "animation-timing", "binding-template", "c2pa-manifest", "ccitt", "cfb", "cff",
        "cff-charstrings", "chart-render", "chart-style", "charts", "color-resolution", "command-line", "crypt-session", "cryptoapi-signature", "css-declarations", "custom-geometry",
        "data-spaces", "deck-as-code", "detector", "detector-cfb", "detector-zip", "document-model", "door-a2a-request", "door-a2ui-action", "door-agui-input",
        "door-interaction-response", "door-operations", "element-ref", "embedded-programs", "emf-export", "encryption-info", "eot", "flat-opc", "formatting", "glb", "gltf-mesh",
        "guide-formula", "html-import", "icc", "image-bmp", "image-decode", "image-gif", "image-ico", "image-import", "image-jpeg", "image-png", "image-sniffer", "image-tiff",
        "image-webp", "inkml", "label-info", "latex", "literals", "markdown", "markdown-blocks", "markdown-import", "markdown-inlines", "markdown-link-references", "markdown-subset",
        "mathml", "mce", "media-probe", "metafile", "metafile-emf", "metafile-emfplus", "metafile-wmf", "motion-path", "mtx", "mtx-blocks", "number-format",
        "odf-document", "odf-encryption", "odf-geometry", "odf-manifest", "odf-package", "ole-compobj", "ole-embedded", "ole-native", "omml", "opc-content-types",
        "opc-core-properties", "opc-part-names", "opc-relationships", "package-options", "pdf-cmap", "pdf-content", "pdf-document", "pdf-encryption", "pdf-export", "pdf-filters",
        "pdf-font-isolation", "pdf-import", "pdf-jbig2", "pdf-jpx", "pdf-objects", "pdf-page", "pdf-type1", "ppt-reader", "pptx-reader", "psdl", "raster", "safe-xml", "scene-build",
        "sfnt", "shape-import", "shape-tree",
        "shaping", "shaping-layout", "signature-xml", "slide-import", "smartart-data", "smartart-definition", "smartart-drawing", "smartart-engine", "spreadsheet-formula", "subrip", "svg", "svg-export", "svg-path", "table-styles", "tables",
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
    [Requirement("FR-TST-211")]
    public void CreateDefault_SharesTheTargets_WhichHaveNoFieldThatChanges()
    {
        IReadOnlyList<IFuzzTarget> targets = TargetRegistry.CreateDefault().Targets;
        CollectionAssert.AreEqual(targets.ToArray(), TargetRegistry.CreateDefault().Targets.ToArray());

        // Campaigns of the same target run side by side. The compiler cannot mark the field of a constructor parameter ("<name>P") as read-only.
        List<string> changing = [];
        foreach (IFuzzTarget target in targets)
        {
            for (Type? type = target.GetType(); type is not null && type != typeof(object); type = type.BaseType)
            {
                changing.AddRange(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(static field => !field.IsInitOnly && !field.Name.EndsWith(">P", StringComparison.Ordinal))
                    .Select(field => target.Name + ": " + field.Name));
            }
        }

        Assert.IsEmpty(changing, string.Join(", ", changing));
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
}
