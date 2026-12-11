// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Dependencies;

namespace PowerSharp.Eng.Tests.Dependencies;

/// <summary>T02.02.05: the SPDX expression parser behind the license check (operators AND, OR, WITH and parentheses).</summary>
[TestClass]
public sealed class SpdxExpressionTests
{
    private static readonly HashSet<string> s_accepted = new(["MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause"], StringComparer.OrdinalIgnoreCase);

    private static bool Satisfied(string text)
    {
        return SpdxExpression.Parse(text).IsSatisfiedBy(s_accepted.Contains);
    }

    [TestMethod]
    [DataRow("MIT", true)]
    [DataRow("Apache-2.0", true)]
    [DataRow("BSD-2-Clause", true)]
    [DataRow("BSD-3-Clause", true)]
    [DataRow("mit", true)]
    [DataRow("GPL-3.0-only", false)]
    [DataRow("MIT OR GPL-3.0-only", true)]
    [DataRow("GPL-3.0-only OR MIT", true)]
    [DataRow("GPL-3.0-only OR LGPL-2.1-only", false)]
    [DataRow("MIT AND Apache-2.0", true)]
    [DataRow("MIT AND LGPL-2.1-only", false)]
    [DataRow("(MIT AND LGPL-2.1-only)", false)]
    [DataRow("(MIT AND LGPL-2.1-only) OR Apache-2.0", true)]
    [DataRow("MIT AND (LGPL-2.1-only OR BSD-3-Clause)", true)]
    [DataRow("Apache-2.0 WITH LLVM-exception", true)]
    [DataRow("GPL-2.0-only WITH Classpath-exception-2.0", false)]
    [DataRow("MIT or GPL-3.0-only", true)]
    [DataRow("MIT+", false)]
    [DataRow("LicenseRef-Proprietary", false)]
    public void IsSatisfiedBy_FollowsTheOperators(string expression, bool expected)
    {
        Assert.AreEqual(expected, Satisfied(expression), expression);
    }

    [TestMethod]
    public void Precedence_WithBindsTighterThanAndAndAndTighterThanOr()
    {
        // MIT OR (GPL AND GPL) is satisfied by MIT; (MIT OR GPL) AND GPL would not be.
        Assert.IsTrue(Satisfied("MIT OR GPL-3.0-only AND GPL-2.0-only"));
        Assert.IsFalse(Satisfied("(MIT OR GPL-3.0-only) AND GPL-2.0-only"));
    }

    [TestMethod]
    [DataRow("MIT", "MIT")]
    [DataRow("  MIT   OR   Apache-2.0 ", "MIT OR Apache-2.0")]
    [DataRow("(MIT AND LGPL-2.1-only)", "MIT AND LGPL-2.1-only")]
    [DataRow("mit or apache-2.0", "mit OR apache-2.0")]
    [DataRow("MIT OR (Apache-2.0 OR BSD-3-Clause)", "MIT OR Apache-2.0 OR BSD-3-Clause")]
    [DataRow("(MIT OR Apache-2.0) AND BSD-3-Clause", "(MIT OR Apache-2.0) AND BSD-3-Clause")]
    [DataRow("Apache-2.0 with LLVM-exception", "Apache-2.0 WITH LLVM-exception")]
    [DataRow("GPL-2.0+", "GPL-2.0+")]
    [DataRow("DocumentRef-spdx-tool-1.2:LicenseRef-MIT-Style-2", "DocumentRef-spdx-tool-1.2:LicenseRef-MIT-Style-2")]
    public void ToString_WritesTheCanonicalForm(string expression, string expected)
    {
        Assert.AreEqual(expected, SpdxExpression.Parse(expression).ToString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("MIT AND")]
    [DataRow("OR MIT")]
    [DataRow("(MIT")]
    [DataRow("MIT)")]
    [DataRow("MIT Apache-2.0")]
    [DataRow("(MIT OR Apache-2.0) WITH LLVM-exception")]
    [DataRow("MIT WITH")]
    [DataRow("MIT WITH ()")]
    [DataRow("MIT/Apache-2.0")]
    [DataRow("-MIT")]
    [DataRow("()")]
    public void Malformed_IsRejected(string expression)
    {
        Assert.IsFalse(SpdxExpression.TryParse(expression, out SpdxExpression? parsed, out string? error), expression);
        Assert.IsNull(parsed);
        Assert.IsFalse(string.IsNullOrEmpty(error));
        Assert.ThrowsExactly<FormatException>(() => SpdxExpression.Parse(expression));
    }

    [TestMethod]
    public void TryParse_ReportsAMissingExpression()
    {
        Assert.IsFalse(SpdxExpression.TryParse(null, out _, out string? error));
        Assert.AreEqual("the expression is missing", error);
    }
}
