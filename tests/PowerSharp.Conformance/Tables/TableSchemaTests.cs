// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance;

/// <summary>What is written for the table corpus is valid against the schemas of ECMA-376 and of the Office extensions (T13.15.03, TR-TBL-012).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-TBL-012")]
public sealed class TableSchemaTests
{
    public static IEnumerable<string> Files()
    {
        return TableDecks.Corpus.Ids();
    }

    /// <summary>Compiles the schemas, so that they do not count against the time limit of the first file.</summary>
    [ClassInitialize]
    public static void CompileSchemas(TestContext context)
    {
        FeatureCorpus.CompileSchemas();
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    public void Save_FileOfTheCorpus_IsValid(string id)
    {
        TableDecks.Corpus.AssertSchema(id);
    }
}
