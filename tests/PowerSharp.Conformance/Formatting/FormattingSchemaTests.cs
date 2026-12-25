// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Formatting;

/// <summary>What is written for the formatting corpus is valid against the schemas of ECMA-376 and of the Office extensions (T10.22.03, TR-FMT-016).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-FMT-016")]
public sealed class FormattingSchemaTests
{
    public static IEnumerable<string> Files()
    {
        return FormattingDecks.Corpus.Ids();
    }

    /// <summary>Compiles the schemas, so that they do not count against the time limit of the first file.</summary>
    [ClassInitialize]
    public static void CompileSchemas(TestContext context)
    {
        FeatureCorpus.CompileSchemas();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void Save_FileOfTheFormattingCorpus_IsValid(string id)
    {
        FormattingDecks.Corpus.AssertSchema(id);
    }
}
