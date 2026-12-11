// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace PowerSharp.Testing;

/// <summary>
/// The only source of random test input (FR-TST-006). <see cref="Create"/> picks a base seed, prints it to the
/// test output (MSTest keeps the output with a failed test) and returns a <see cref="Random"/> whose sequence
/// depends only on the base seed and the test name. To replay a failure set the environment variable
/// <see cref="SeedEnvironmentVariable"/> to the printed seed.
/// </summary>
/// <remarks>
/// With the variable unset, every call draws a fresh base seed, so each run explores new inputs. With it set,
/// every call uses that base seed and two tests still get different sequences because the test name is mixed
/// in. The mix is a stable hash, never <see cref="string.GetHashCode()"/> (randomized per process).
/// </remarks>
public static class TestRandom
{
    /// <summary>The environment variable that fixes the base seed (a 32-bit signed integer in decimal).</summary>
    public const string SeedEnvironmentVariable = "POWERSHARP_TEST_SEED";

    /// <summary>Creates a random number generator for a test and prints its seed.</summary>
    /// <param name="test">The test name; the compiler fills in the calling method.</param>
    /// <returns>A generator whose sequence is fixed by the base seed and <paramref name="test"/>.</returns>
    /// <exception cref="InvalidOperationException">The environment variable is set but is not an integer.</exception>
    public static Random Create([CallerMemberName] string? test = null)
    {
        return Create(test, Environment.GetEnvironmentVariable(SeedEnvironmentVariable), Console.Out);
    }

    /// <summary>Creates a generator from an explicit base seed, without reading the environment.</summary>
    /// <param name="baseSeed">The base seed to replay; the value printed by an earlier run.</param>
    /// <param name="test">The test name that was used when the seed was printed.</param>
    /// <returns>The same generator that <see cref="Create"/> returned when it printed <paramref name="baseSeed"/>.</returns>
    public static Random CreateWithSeed(int baseSeed, [CallerMemberName] string? test = null)
    {
        return new Random(Mix(baseSeed, test));
    }

    /// <summary>The testable core of <see cref="Create"/>: the environment value and the output are parameters.</summary>
    internal static Random Create(string? test, string? seedText, TextWriter output)
    {
        int baseSeed;
        if (string.IsNullOrWhiteSpace(seedText))
        {
            baseSeed = Random.Shared.Next();
        }
        else if (!int.TryParse(seedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out baseSeed))
        {
            throw new InvalidOperationException(
                $"{SeedEnvironmentVariable} must be a 32-bit integer in decimal, but it is '{seedText}'.");
        }

        output.WriteLine($"TestRandom: {SeedEnvironmentVariable}={baseSeed.ToString(CultureInfo.InvariantCulture)} (test '{test}')");
        return CreateWithSeed(baseSeed, test);
    }

    /// <summary>Mixes the base seed with the FNV-1a hash of the test name.</summary>
    internal static int Mix(int baseSeed, string? test)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in test ?? string.Empty)
            {
                hash = (hash ^ c) * 16777619;
            }

            return (int)(hash ^ ((uint)baseSeed * 2654435761));
        }
    }
}
