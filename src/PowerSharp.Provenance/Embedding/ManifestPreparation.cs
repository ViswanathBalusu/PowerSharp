// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Embedding;

/// <summary>What every format does before it embeds: a manifest that the file already has becomes an ingredient, and the space for the new store is measured.</summary>
internal static class ManifestPreparation
{
    // What C2PA suggests to reserve for the signature and its time-stamp.
    private const int TimestampReserve = 25 * 1024;

    // Fits every length of the pad entry, whose sizes have gaps.
    private const int Slack = 64;

    /// <summary>Adds the manifest stores that a file already has to its new manifest, so that none of them is lost.</summary>
    /// <param name="manifest">The new manifest.</param>
    /// <param name="embedded">The store inside the file, or <see langword="null"/>.</param>
    /// <param name="format">The media type of the file.</param>
    /// <param name="options">The options, which can have one more store.</param>
    /// <returns>The manifest with the ingredients.</returns>
    /// <exception cref="FormatException">A store cannot be read, so it could not be kept.</exception>
    internal static ProvenanceManifest AddExisting(ProvenanceManifest manifest, byte[]? embedded, string? format, ProvenanceEmbeddingOptions options)
    {
        ProvenanceManifest result = manifest;
        if (!options.ParentManifest.IsEmpty)
        {
            result = AddParent(result, options.ParentManifest, format, options);
        }

        if (embedded is not null && !options.ParentManifest.Span.SequenceEqual(embedded))
        {
            result = AddParent(result, embedded, format, options);
        }

        return AddOrigin(result);
    }

    /// <summary>
    /// Completes a manifest that tells only of changes or of an author. The first action has to say where the asset comes from: a file that was edited was opened, and the ingredient stands for
    /// the file as it was, of which there is no manifest.
    /// </summary>
    /// <param name="manifest">The manifest.</param>
    /// <returns>The manifest itself when it starts with an asset that was created or opened.</returns>
    private static ProvenanceManifest AddOrigin(ProvenanceManifest manifest)
    {
        int index = manifest.Assertions.ToList().FindIndex(static assertion => assertion is ActionsAssertion);
        IReadOnlyList<ManifestAction> actions = index < 0 ? [] : ((ActionsAssertion)manifest.Assertions[index]).Actions;
        if (actions is [{ Name: ManifestAction.CreatedName or ManifestAction.OpenedName }, ..])
        {
            return manifest;
        }

        var origin = new IngredientAssertion(IngredientRelationship.ParentOf, manifest.Title);
        List<ManifestAssertion> assertions = [.. manifest.Assertions];
        var completed = new ActionsAssertion([ManifestAction.Opened(origin), .. actions]);
        if (index < 0)
        {
            assertions.Add(completed);
        }
        else
        {
            assertions[index] = completed;
        }

        assertions.Add(origin);
        return new ProvenanceManifest(manifest.ContentHash.Span, assertions, manifest.Title, manifest.ClaimGenerator);
    }

    /// <summary>Measures the space that a store needs, with room for the parts whose size is known only after signing.</summary>
    /// <param name="manifest">The manifest without its data hash.</param>
    /// <param name="signer">The signer. Its key is not used.</param>
    /// <param name="exclusions">The number of ranges that the hash will leave out.</param>
    /// <param name="options">The options.</param>
    /// <returns>The number of bytes.</returns>
    /// <exception cref="InvalidOperationException">The store would be larger than <see cref="Enhancements.EnhancementLimits.MaxManifestBytes"/>.</exception>
    internal static int Reserve(ProvenanceManifest manifest, IProvenanceSigner signer, int exclusions, ProvenanceEmbeddingOptions options)
    {
        long size;
        if (options.ReservedSize is { } wanted)
        {
            size = wanted;
        }
        else
        {
            int signatures = 0;
            byte[] placeholder = CoseSign1.CreatePlaceholderParts(signer).Encode();

            // Numbers that take the most bytes in CBOR.
            DataHashRange[] ranges = [.. Enumerable.Range(0, exclusions).Select(static index => new DataHashRange(long.MaxValue / 2, long.MaxValue / 4))];
            var writer = new ManifestStoreWriter(options.TimeProvider, claim =>
            {
                signatures++;
                return placeholder;
            });
            size = writer.Write(DataHashBinding.Bind(manifest, new byte[SHA256.HashSizeInBytes], ranges)).Length + Slack;
            size += (long)signatures * (SignatureGrowth(signer) + (options.TimestampClient is null ? 0 : TimestampReserve));
        }

        return size <= Math.Min(options.Limits.MaxManifestBytes, int.MaxValue / 2)
            ? (int)size
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The manifest store would have {size} bytes; the limit is {options.Limits.MaxManifestBytes}."));
    }

    // The placeholder of an RSA signature has the size of the smallest key.
    private static int SignatureGrowth(IProvenanceSigner signer)
    {
        if (CoseSign1.GetFixedSignatureLength(signer.Algorithm) != 0)
        {
            return 0;
        }

        using X509Certificate2 certificate = X509CertificateLoader.LoadCertificate(signer.CertificateChain[0].Span);
        using RSA? key = certificate.GetRSAPublicKey();
        return key is null ? 0 : Math.Max(0, ((key.KeySize + 7) / 8) - 256);
    }

    private static ProvenanceManifest AddParent(ProvenanceManifest manifest, ReadOnlyMemory<byte> store, string? format, ProvenanceEmbeddingOptions options)
    {
        var limits = JumbfReaderOptions.FromEnhancementLimits(options.Limits);
        try
        {
            _ = ManifestStoreWriter.ReadManifests(store, limits);
        }
        catch (FormatException exception)
        {
            throw new FormatException("The file already has a manifest that cannot be read, so it cannot be kept as an ingredient: " + exception.Message, exception);
        }

        if (manifest.Assertions.OfType<IngredientAssertion>().Any(ingredient => ingredient.ManifestStore.Span.SequenceEqual(store.Span)))
        {
            // The caller has put it in already.
            return manifest;
        }

        List<ManifestAssertion> assertions = [.. manifest.Assertions];
        int index = assertions.FindIndex(static assertion => assertion is ActionsAssertion);
        ManifestAction[] actions = index < 0 ? [] : [.. ((ActionsAssertion)assertions[index]).Actions];
        bool hasParent = actions is [{ Name: ManifestAction.OpenedName }, ..];
        var ingredient = new IngredientAssertion(hasParent ? IngredientRelationship.ComponentOf : IngredientRelationship.ParentOf, format: format)
        {
            ManifestStore = store,
            ReaderOptions = limits,
        };
        if (hasParent)
        {
            // An asset is opened once. What it also came from is a part of it.
            actions = [.. actions, new ManifestAction(ManifestAction.PlacedName, ingredients: [ingredient])];
        }
        else
        {
            // What was made from something else was not created. The source type, the time and the software of the step stay.
            if (actions is [{ Name: ManifestAction.CreatedName } created, ..])
            {
                actions[0] = new ManifestAction(ManifestAction.EditedName, created.DigitalSourceType, created.When, created.SoftwareAgent, created.Description, created.Ingredients);
            }

            actions = [ManifestAction.Opened(ingredient), .. actions];
        }

        if (index < 0)
        {
            assertions.Add(new ActionsAssertion(actions));
        }
        else
        {
            assertions[index] = new ActionsAssertion(actions);
        }

        assertions.Add(ingredient);

        // The identifiers of a manifest come from this hash, and the new manifest must not have those of the old one.
        byte[] identity = SHA256.HashData([.. manifest.ContentHash.Span, .. SHA256.HashData(store.Span)]);
        return new ProvenanceManifest(identity, assertions, manifest.Title, manifest.ClaimGenerator);
    }
}
