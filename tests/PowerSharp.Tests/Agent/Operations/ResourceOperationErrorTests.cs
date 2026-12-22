// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The operation errors PSA0501 to PSA0507 (T05.07.03, spec 05 section 12.2). The operation is a probe that resolves a picture source
/// the way <c>addPicture</c> does; the real one does not exist yet.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-312")]
[Requirement("FR-DIA-196")]
public sealed class ResourceOperationErrorTests
{
    private static readonly string[] s_pictureTypes = ["image/png", "image/jpeg"];

    [TestMethod]
    public void Limit_IsPsa0501WithTheLimitAndTheObservedValue()
    {
        OpError error = ApplyFailing((_, _) => throw new ResourceLimitExceededException(LimitIds.MaxExternalResources, 10, 11));

        Assert.AreEqual("PSA0501", error.Code);
        Assert.AreEqual("MaxExternalResources = 10", error.Expected.Single());
        Assert.AreEqual("11", error.Found);
        Assert.AreEqual("/ops/0", error.JsonPointer);
        Assert.AreEqual("Split the work into smaller batches, or ask the host to raise the limit.", error.Hint);
    }

    [TestMethod]
    public void TimeBudget_IsPsa0507WithTheBudgetAndTheElapsedTime()
    {
        OpError error = ApplyFailing((_, _) => throw new ResourceLimitExceededException(LimitIds.MaxDuration, 1000, 1500));

        Assert.AreEqual("PSA0507", error.Code);
        Assert.AreEqual("MaxDuration = 1000 ms", error.Expected.Single());
        Assert.AreEqual("1500 ms", error.Found);
    }

    [TestMethod]
    public void Cancellation_IsPsa0502AndRollsBack()
    {
        using var cancellation = new CancellationTokenSource();
        using Presentation deck = ProbeEngine.Deck();
        OperationEngine engine = ProbeEngine.Create((operation, context) =>
        {
            ProbeEngine.Rename(operation, context);
            cancellation.Cancel();
            cancellation.Token.ThrowIfCancellationRequested();
        });

        ApplyResult result = engine.Apply(deck, [new ProbeOperation { Target = ProbeEngine.ShapeRef(deck), N = 1 }], null, cancellation.Token);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA0502", result.Errors[0].Code);
        Assert.AreEqual("S", ProbeEngine.ShapeOf(deck).Name);
    }

    [TestMethod]
    public void AddPictureWithADeniedPath_IsPsa0503()
    {
        string root = Directory.CreateTempSubdirectory("psa0503").FullName;
        try
        {
            IResourceResolver resolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([Path.Combine(root, "allowed")]));
            Directory.CreateDirectory(Path.Combine(root, "allowed"));
            string outside = Path.Combine(root, "secret.png");
            File.WriteAllBytes(outside, [1, 2, 3]);

            OpError error = Resolve(new Uri(outside).AbsoluteUri, resolver);

            Assert.AreEqual("PSA0503", error.Code);
            Assert.AreEqual("/ops/0/source", error.JsonPointer);
            CollectionAssert.Contains(error.Expected.ToArray(), "file");
            StringAssert.StartsWith(error.Found!, "file:///", StringComparison.Ordinal);
            Assert.AreEqual("Use an embedded image or a path inside the allowed roots and schemes.", error.Hint);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void MissingResource_IsPsa0504()
    {
        OpError error = Resolve("https://example.invalid/a.png", Answer(new ResourceResolution.NotFound()));

        Assert.AreEqual("PSA0504", error.Code);
        Assert.AreEqual("https://example.invalid/a.png", error.Found);
    }

    [TestMethod]
    public void OversizedResource_IsPsa0505WithTheByteLimit()
    {
        var content = new ResourceContent(static _ => new ValueTask<Stream>(new MemoryStream()), long.MaxValue, "image/png");

        OpError error = Resolve("https://example.invalid/a.png", Answer(new ResourceResolution.Provided(content)));

        Assert.AreEqual("PSA0505", error.Code);
        CollectionAssert.AreEqual(
            new[] { ResourceLimits.Server.MaxExternalResourceBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes" },
            error.Expected.ToArray());
    }

    [TestMethod]
    public void WrongMediaType_IsPsa0506WithTheAcceptedTypes()
    {
        var content = ResourceContent.FromBytes(new byte[] { 1 }, "text/html");

        OpError error = Resolve("https://example.invalid/a.png", Answer(new ResourceResolution.Provided(content)));

        Assert.AreEqual("PSA0506", error.Code);
        CollectionAssert.AreEqual(s_pictureTypes, error.Expected.ToArray());
        Assert.AreEqual("text/html", error.Found);
    }

    private static IResourceResolver Answer(ResourceResolution resolution)
    {
        return ResourceResolvers.Callback((_, _) => new ValueTask<ResourceResolution>(resolution));
    }

    private static OpError ApplyFailing(Action<ProbeOperation, ApplyContext> apply)
    {
        using Presentation deck = ProbeEngine.Deck();
        ApplyResult result = ProbeEngine.Create(apply).Apply(deck, [new ProbeOperation()]);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.HasCount(1, result.Errors);
        return result.Errors[0];
    }

    // The validation of a picture source, as addPicture does it.
    private static OpError Resolve(string target, IResourceResolver resolver)
    {
        var options = new ResourceResolutionOptions { Resolver = resolver, AllowedSchemes = new HashSet<string> { "file", "https" } };
        using Presentation deck = ProbeEngine.Deck();
        OperationEngine engine = ProbeEngine.Create(
            static (_, _) => { },
            (_, context) =>
            {
                using var blobs = new BlobStore();
                using var cache = new ResourceCache();
                var reference = new ResourceReference(ResourceKind.Image, ResourcePurpose.Operation, target) { AcceptedMediaTypes = s_pictureTypes };
                ResourceOutcome outcome = new ResourceResolutionService(options, context.Scope, blobs, cache)
                    .ResolveAsync(reference).AsTask().GetAwaiter().GetResult();
                Assert.IsTrue(ResourceOperationErrors.Report(context, "/source", reference, outcome, options), outcome.Status.ToString());
            });

        ApplyResult result = engine.Apply(deck, [new ProbeOperation()]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.HasCount(1, result.Errors);
        return result.Errors[0];
    }
}
