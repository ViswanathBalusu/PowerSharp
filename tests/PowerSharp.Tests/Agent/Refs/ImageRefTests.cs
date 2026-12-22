// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.AgentInterface;
using PowerSharp.Pictures;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>T14.23.01: the <c>image:</c> scope (FR-IMG-650).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-650")]
public sealed class ImageRefTests
{
    [TestMethod]
    [DataRow(8)]
    [DataRow(10)]
    [DataRow(64)]
    public void APrefixOfTheHash_Resolves(int digits)
    {
        using var presentation = Presentation.Create();
        byte[] data = PictureDeck.Png(4, 4);
        PresentationImage image = presentation.Images.Add(data);
        string hash = Convert.ToHexStringLower(SHA256.HashData(data));

        bool found = RefResolver.Default.TryResolve(presentation, ElementRef.Parse("image:" + hash[..digits]), out object? node, out _);

        Assert.IsTrue(found);
        Assert.AreSame(image, node);
    }

    [TestMethod]
    public void UnknownAndAmbiguousPrefixes_ListTheClosestRefs()
    {
        using var presentation = Presentation.Create();
        (byte[] first, byte[] second) = Collide();
        PresentationImage a = presentation.Images.Add(first);
        PresentationImage b = presentation.Images.Add(second);
        string shared = Convert.ToHexStringLower(SHA256.HashData(first))[..8];

        Assert.IsFalse(RefResolver.Default.TryResolve(presentation, ElementRef.Parse("image:" + shared), out _, out RefError? ambiguous));
        Assert.HasCount(2, ambiguous!.ClosestNames);
        Assert.Contains("image:" + a.Id.ToString(), ambiguous.ClosestNames);
        Assert.Contains("image:" + b.Id.ToString(), ambiguous.ClosestNames);
        Assert.IsFalse(RefResolver.Default.TryResolve(presentation, ElementRef.Parse("image:00000000"), out _, out RefError? unknown));
        Assert.AreEqual(RefErrorReason.NotFound, unknown!.Reason);
        Assert.HasCount(2, unknown.ClosestNames);
    }

    // Two PNG images whose SHA-256 hashes start with the same 8 digits: a birthday search over a number after the header.
    private static (byte[] First, byte[] Second) Collide()
    {
        var seen = new Dictionary<uint, int>();
        byte[] data = [.. PictureDeck.Png(4, 4), 0, 0, 0, 0];
        for (int i = 0; ; i++)
        {
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(data.Length - 4), i);
            uint start = BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(data));
            if (seen.TryGetValue(start, out int earlier))
            {
                byte[] other = [.. data];
                BinaryPrimitives.WriteInt32BigEndian(other.AsSpan(other.Length - 4), earlier);
                return (other, data);
            }

            seen.Add(start, i);
        }
    }
}
