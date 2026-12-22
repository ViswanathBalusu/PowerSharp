# Cross-language kernel fixtures

Plain-text files that pin the native kernels to the managed ones bit for bit (spec 26 RR-NAT-001, FR-NAT-151).
`tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter.cs` is their only generator: the expected values are
what the managed code computes. The Rust tests read them.

## Cases

Each kernel is checked on 100,000 cases by both sides. The first cases are the boundary inputs, listed with their outputs in
the readable file; the rest are generated from a fixed seed per kernel with SplitMix64, bit operations and IEEE arithmetic,
identically in `KernelFixtureWriter.cs` and in the Rust test. A change to the generator changes both.

| File | Content |
|---|---|
| `math.txt` | Every boundary case of `exp`, `ln`, `pow` (x, y), `sin`, `cos`, `tan` and `atan2` (y, x), at most a few hundred per kernel |
| `math.sums` | Per kernel and per block of 1,000 cases, a checksum of the input bits and one of the output bits |

## Format

One entry per line, LF line ends:

```
<case id> <input> [<input>] => <expected output>        (math.txt)
<kernel>.<block> <input checksum> => <output checksum>  (math.sums)
```

A case id is `<kernel>.<number>`. Numbers are the IEEE 754 bit patterns of `f64` values as 16 hexadecimal digits. A checksum
is FNV-1a 64 over the eight bytes (lowest first) of every value of the block. A failing block `sin.7` is cases 7,000 to 7,999:
a different input checksum means the two generators differ, a different output checksum means the kernels do.

## Updating

A change to a managed kernel fails `KernelFixtureTests`. Regenerate, review and commit the files, and port the change to the
native kernel:

```
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test --project tests/PowerSharp.Rendering.Tests -c Release -- --filter "FullyQualifiedName~KernelFixtureTests"
```
