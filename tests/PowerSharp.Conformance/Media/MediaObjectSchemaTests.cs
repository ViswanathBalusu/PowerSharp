// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Media;

/// <summary>The media, OLE, control, zoom, ink and 3D markup that is written validates against the schemas of ECMA-376 and of the Office extensions (T15.21.03, TR-MED-015).</summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-MED-015")]
public sealed class MediaObjectSchemaTests
{
    public static IEnumerable<string> MediaFiles()
    {
        return MediaDecks.Corpus.Ids();
    }

    public static IEnumerable<string> ObjectFiles()
    {
        return MediaObjectDecks.Corpus.Ids();
    }

    /// <summary>Compiles the schemas, so that they do not count against the time limit of the first file.</summary>
    [ClassInitialize]
    public static void CompileSchemas(TestContext context)
    {
        FeatureCorpus.CompileSchemas();
    }

    [TestMethod]
    [DynamicData(nameof(MediaFiles))]
    public void Save_MediaFile_IsValid(string id)
    {
        MediaDecks.Corpus.AssertSchema(id);
    }

    [TestMethod]
    [DynamicData(nameof(ObjectFiles))]
    public void Save_ObjectFile_IsValid(string id)
    {
        MediaObjectDecks.Corpus.AssertSchema(id);
    }
}
