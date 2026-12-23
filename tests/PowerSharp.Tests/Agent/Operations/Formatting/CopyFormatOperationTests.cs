// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Formatting;

/// <summary><c>copyFormat</c> (T10.17.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-416")]
public sealed class CopyFormatOperationTests
{
    [TestMethod]
    public void TheStyleAndTheDeclaredParts_AreCopied()
    {
        Presentation deck = FormatOps.Run("""{ "op": "copyFormat", "source": "@S", "targets": [ "@C", "@K" ] }""");

        Assert.IsNotNull(((AutoShape)FormatOps.ShapeOf(deck, "K")).Style);
        Assert.IsNotNull(((Connector)FormatOps.ShapeOf(deck, "C")).Style);
    }

    [TestMethod]
    public void Parts_LimitWhatIsCopied_AlsoToGroups()
    {
        Presentation deck = FormatOps.Deck();
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setFill", "targets": [ "@S" ], "fill": "accent6" }"""));
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "setLine", "targets": [ "@S" ], "line": { "width": "3pt" } }"""));
        _ = FormatOps.Kit.Engine.ApplyJson(deck, FormatOps.Batch("""{ "op": "copyFormat", "source": "@S", "targets": [ "@C", "@G" ], "parts": [ "fill" ] }"""));

        Fill expected = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent6));
        Assert.AreEqual(expected, ((Connector)FormatOps.ShapeOf(deck, "C")).Format.Fill);
        Assert.AreEqual(expected, ((GroupShape)FormatOps.ShapeOf(deck, "G")).Format.Fill);
        Assert.IsNull(((Connector)FormatOps.ShapeOf(deck, "C")).Format.Line);
    }

    [TestMethod]
    [DataRow("""{ "op": "copyFormat", "source": "@T", "targets": [ "@S" ] }""", "PSA1008", "/source")]
    [DataRow("""{ "op": "copyFormat", "source": "@S", "targets": [ "@G" ], "parts": [ "line" ] }""", "PSA1015", "/targets/0")]
    public void AWrongRequest_IsRefused_WithItsCode(string operation, string code, string at)
    {
        _ = FormatOps.Error(operation, code, at);
    }
}
