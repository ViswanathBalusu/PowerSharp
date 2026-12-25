# Fuzz targets of the native core

| Target | What an input is | What it checks |
|---|---|---|
| `decode` | The bytes of a display list | `display_list_load` gives a status that is defined for it, and a text with every error |
| `render_commands` | The choices of a generator ([`src/gen.rs`](../src/gen.rs)) | The list loads, and the page or an island is drawn on 256 x 256 pixels with a defined status, nothing written after a row and every picture given back; the scalar kernels or three threads draw the same pixels |
| `resample` | The choices of a generator ([`src/pixels.rs`](../src/pixels.rs)): a kernel, flags, two bitmaps with strides and sizes that may be wrong | `resample` refuses what the contract refuses and nothing else, writes no byte outside of the rows of the target, and the scalar kernels give the same pixels |
| `blur` | The same for a bitmap and two radii | The same for `blur` |
| `abi_sequence` | The choices of a sequence of calls ([`src/sequence.rs`](../src/sequence.rs)) with handles that live, are null, are of the other kind or are no handles, and structures of any size | Every call gives a status that is defined for it, whatever came before, and an outline written into what is no sink changes nothing |

All run with `panic = "abort"`, with overflow checks, and with an allocator that ends the process when one allocation is above the memory budget of the
context, or all of a call are above the budget and 24 MiB for what the budget does not count (buffers below 4 KB, and the pictures of the callbacks).

## Seeds

`decode` starts from the golden display lists of `tests/fixtures/psdl` and the malformed ones of `native/tests/fixtures/psdl-malformed`, which are not copied
here. The inputs of `render_commands` are no display lists; the target starts from an empty input and the folder `seeds/render_commands`. The same is so for
`resample`, `blur` and `abi_sequence`.

A finding that is fixed stays here as `seeds/<target>/<what was wrong>`, and runs before every campaign.

## Running

`cargo xtask fuzz --target <name> --seconds <n>` does what follows, and reduces the corpus afterwards. By hand:

With the counters of the compiler, which tell the driver what an input reached (`--target`, so that they are not used for build scripts):

```bash
cd native/fuzz
export RUSTFLAGS="-Cpasses=sancov-module -Cllvm-args=-sanitizer-coverage-level=3 -Cllvm-args=-sanitizer-coverage-inline-8bit-counters"
cargo build --release --locked --target "$(rustc --print host-tuple)" --target-dir ../target/fuzz
```

On macOS add ` -Clink-arg=-Wl,-undefined,dynamic_lookup` to `RUSTFLAGS`: the dynamic library is linked too, and has the counters without the driver.

```bash
../target/fuzz/<triple>/release/decode -runs=100000 -artifact_prefix=/tmp/decode- seeds/decode ../../tests/fixtures/psdl ../tests/fixtures/psdl-malformed
```

```bash
../target/fuzz/<triple>/release/render_commands -runs=20000 -artifact_prefix=/tmp/render- seeds/render_commands
```

```bash
../target/fuzz/<triple>/release/abi_sequence -runs=100000 -artifact_prefix=/tmp/sequence- seeds/abi_sequence
```

Without `RUSTFLAGS` the targets work too, but they do not know what an input reached: half of the inputs are random bytes, some of which join the
seeds, and the others are made from a seed. The options are at the top of [`src/driver.rs`](../src/driver.rs).

## As a test

`resample`, `blur` and `abi_sequence` also run 100,000 inputs each as an ordinary test, always the same ones, without the counters. It fails too when
one of the statuses that a target is for comes in fewer than one of a thousand inputs. The input of a finding is in `target/tmp` of the build.

```bash
cd native/fuzz
cargo test --locked --target-dir ../target/fuzz-test
```

`cargo xtask test --sanitize address` runs the seeds and 5,000 new inputs of every target with AddressSanitizer
([`sanitizers.md`](../../docs/sanitizers.md)).

## A finding

The process ends, and the input is in `<prefix>crash-<checksum>`. One seed and one number of runs give the same inputs again.

```bash
../target/fuzz/<triple>/release/decode /tmp/decode-crash-0123456789abcdef
```

```bash
../target/fuzz/<triple>/release/decode -minimize=/tmp/decode-crash-0123456789abcdef
```

Fix the cause with a test of the crate that has it, and add the smaller input to the seeds. A finding that an attacker could use goes the way of
[`SECURITY.md`](../../../SECURITY.md).
