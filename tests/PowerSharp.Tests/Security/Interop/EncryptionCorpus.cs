// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Corpus;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>
/// Finds the PowerPoint-saved encryption fixtures in the corpus (FR-TST-040, FR-TST-043): the files are not in git, they are in the corpus store as the group
/// <c>team-authored</c>, and the manifests <c>corpus/security/ooxml-agile/manifest.json</c> and <c>corpus/security/ppt-rc4/manifest.json</c> name each by id and
/// SHA-256 with its made-up test password. A test that needs a file ends inconclusive, with the command that fills the cache, where the store does not have it.
/// </summary>
internal static class EncryptionCorpus
{
    /// <summary>The tag query of the agile PPTX fixtures.</summary>
    internal const string AgileQuery = "feature:encryption-agile";

    /// <summary>The tag query of the RC4 PPT fixtures and of their unencrypted twin.</summary>
    internal const string Rc4Query = "feature:encryption-rc4-cryptoapi or feature:encryption-plain-twin";

    /// <summary>Selects a fixture with a tag query and checks it against the manifest.</summary>
    /// <param name="query">The tag query.</param>
    /// <param name="id">The corpus id the manifest names.</param>
    /// <param name="sha256">The SHA-256 the manifest names.</param>
    /// <returns>The corpus file.</returns>
    internal static CorpusFile Require(string query, string id, string sha256)
    {
        CorpusFile? file = Corpus.Query(query).FirstOrDefault(f => f.Id == id);
        if (file is null)
        {
            Assert.Inconclusive($"The corpus has no entry '{id}' for the tag query '{query}': the PowerPoint-saved encryption fixtures are added to the corpus store by a maintainer (add.txt of the task hand-off). {Corpus.FetchCommand}");
        }

        Assert.AreEqual(sha256, file.Sha256, "The manifest of corpus/security and the corpus entry name the same content for " + id);
        return file;
    }

    /// <summary>Reads a fixture; inconclusive when the corpus cache does not have it.</summary>
    /// <param name="query">The tag query.</param>
    /// <param name="id">The corpus id.</param>
    /// <param name="sha256">The SHA-256 of the manifest.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Read(string query, string id, string sha256)
    {
        return Require(query, id, sha256).ReadAllBytes();
    }
}
