# The toolchain for tvOS

Spec: [26 native core](../spec/26-native-core.md) FR-NAT-123 and open question 2. MIT licensed.

**Choice: the pinned stable toolchain of `native/rust-toolchain.toml`.** Its release (1.100.1) ships the standard library for
`aarch64-apple-tvos` and `aarch64-apple-tvos-sim`, so `cargo xtask build --rid tvos-arm64` and `--rid tvossimulator-arm64` need nothing that
the builds for iOS do not. The targets are in the list of `rust-toolchain.toml`.

The other way, `-Zbuild-std` on a pinned nightly, would compile the core of tvOS with another compiler than that of all other systems, and the
pixels of two compilers would have to be compared for each update.

How to look it up for another version: `rustup target list --toolchain <version>` names the two targets, and the manifest of an installed
toolchain (`lib/rustlib/multirust-channel-manifest.toml`) has `available = true` for `pkg.rust-std.target.aarch64-apple-tvos`. If a later
release drops them, `cargo xtask build` stops with the message that the target is not installed; go back to this choice then.
