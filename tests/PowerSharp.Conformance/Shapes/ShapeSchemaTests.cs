// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Shapes;

/// <summary>What is written for the shape corpus is valid against the schemas of ECMA-376 and of the Office extensions (T09.18.03, TR-SHP-015).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-SHP-015")]
public sealed class ShapeSchemaTests
{
    public static IEnumerable<string> Files()
    {
        return ShapeDecks.Corpus.Ids();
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
        ShapeDecks.Corpus.AssertSchema(id);
    }
}
