// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.RichText;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations.Text;

[TestClass]
[Requirement("FR-TXT-434")]
public sealed class FormattingMaintenanceOperationTests
{
    [TestMethod]
    public void CopyFormatMatchesTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "copyFormat", "source": "@B/text/para:0@0..7", "targets": [ "@B/text/para:1@0..5" ] } ] }""",
            static deck =>
            {
                TextBody body = TextOps.Body(deck);
                body.Paragraphs[1].GetRange(0, 5).CopyFormatFrom(body.Paragraphs[0].GetRange(0, 7));
            });
    }

    [TestMethod]
    public void MaterializeFormattingMatchesTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "materializeFormatting", "target": "@B" } ] }""",
            static deck => TextOps.Body(deck).Materialize());
    }

    [TestMethod]
    public void RemoveRedundantFormattingMatchesTheTypedCall()
    {
        _ = TextOps.Same(
            """{ "ops": [ { "op": "removeRedundantFormatting", "target": "@B" } ] }""",
            static deck => Assert.IsGreaterThan(0, TextOps.ShapeOf(deck, "B").RemoveRedundantFormatting()));
    }
}
