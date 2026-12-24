# Fuzz targets of the native core

| Target | What an input is | What it checks |
|---|---|---|
| `decode` | The bytes of a display list | `display_list_load` gives a status that is defined for it, and a text with every error |
| `render_commands` | The choices of a generator ([`src/gen.rs`](../src/gen.rs)) | The list loads, and the page or an island is drawn on 256 x 256 pixels with a defined status, nothing written after a row and every picture given back; the scalar kernels or three threads draw the same pixels |

Both run with `panic = "abort"`, with overflow checks, and with an allocator that ends the process when one allocation is above the memory budget of the
context, or all of a call are above the budget and 24 MiB for what the budget does not count (buffers below 4 KB, and the pictures of the callbacks).

## Seeds

`decode` starts from the golden display lists of `tests/fixtures/psdl` and the malformed ones of `native/tests/fixtures/psdl-malformed`, which are not copied
here. The inputs of `render_commands` are no display lists; the target starts from an empty input and the folder `seeds/render_commands`.

A finding that is fixed stays here as `seeds/<target>/<what was wrong>`, and runs before every campaign.

## Running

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

Without `RUSTFLAGS` the targets work too, but every input is made from a seed. The options are at the top of [`src/driver.rs`](../src/driver.rs).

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
