//! Limits, degradation and memory-budget errors (spec 26 FR-NAT-072, FR-NAT-241, FR-NAT-242; T26.03.05).
//!
//! # Values
//!
//! `context_create` copies the caller's limits unchanged into [`crate::context::Limits`] and resolves them once into a
//! [`ResolvedLimits`]: a value of 0 selects the default of chapter 25 `RasterLimits.Default` (the `Server` preset of the
//! chapter 05 catalog for `MemoryBudgetBytes`). `max_threads` above [`MAX_THREADS`] (64) and a `max_effect_radius_px` that
//! is negative or not finite are `PS_ERR_INVALID_ARGUMENT`.
//!
//! | Field | 0 selects |
//! |---|---|
//! | `max_pixels` | 268,435,456 (256 Mi pixels, `MaxRenderPixels`) |
//! | `max_island_pixels` | 67,108,864 (64 Mi pixels, `MaxRasterIslandPixels`) |
//! | `max_layer_depth` | 64 (`MaxRasterLayerDepth`) |
//! | `max_layer_pixels` | 1,073,741,824 (1 Gi pixels, `MaxRasterLayerPixels`) |
//! | `memory_budget_bytes` | 2,147,483,648 (2 GiB, `MemoryBudgetBytes`) |
//! | `max_effect_radius_px` | 500 (`MaxEffectRadiusPoints`, taken as pixels) |
//! | `max_display_list_commands`, `max_display_list_path_points`, `max_display_list_resources_per_kind`, `max_sub_list_depth` | those of [`DecodeLimits`] (the chapter 05 limits of the same names) |
//!
//! The core walks sub-lists by recursion, so it draws at most [`MAX_SUB_LIST_DEPTH`] levels, the `Trusted` preset of
//! `MaxSubListDepth`. A list that is deeper but within a higher limit of the caller is `PS_ERR_UNSUPPORTED`.
//!
//! # Messages
//!
//! Every limit failure starts with the name of the limit, then the requested and the allowed value, so the binding can name
//! the chapter 05 limit in `ResourceLimitExceededException`: `"<token>: requested <n>, allowed <m> (<what>)"`. The tokens are
//! [`TOKEN_MAX_PIXELS`], [`TOKEN_MAX_ISLAND_PIXELS`], [`TOKEN_MEMORY_BUDGET`], [`TOKEN_MAX_LAYER_DEPTH`] and
//! [`TOKEN_MAX_LAYER_PIXELS`]. For `memory_budget_bytes`, "requested" is the number of bytes that would be in use if the
//! request were granted.
//!
//! # Degradation and the exception to FR-NAT-072
//!
//! FR-NAT-072 asks the core to degrade layers beyond `max_layer_depth` and `max_layer_pixels` as the managed backend does
//! (FR-RAS-023: render the content directly into the parent, without effects, with PS2502). The core does not: [`LayerScan`],
//! which the pre-scan of a page runs over its layer commands before anything is written, returns `PS_ERR_UNSUPPORTED` for
//! those two limits, the binding falls back to the managed backend for that page (PS2604), and the managed backend degrades
//! it with PS2502. The target stays unchanged. Only the effect radius is clamped inside the core ([`Degraded`]), which sets
//! `PS_DEGRADED_EFFECT_RADIUS` in `PsRenderResult.degraded_flags`; `PS_DEGRADED_LAYER_DEPTH` and `PS_DEGRADED_LAYER_PIXELS`
//! stay defined for the ABI but the core never sets them.

use ps_dl::DecodeLimits;
use ps_raster::BudgetError;

use crate::abi_types::{PS_DEGRADED_EFFECT_RADIUS, PsContextOptions};
use crate::context::Limits;
use crate::error::Error;

/// The most threads a context may ask for; more is `PS_ERR_INVALID_ARGUMENT`.
pub const MAX_THREADS: u32 = 64;

/// Default of `max_pixels`: 256 Mi pixels (chapter 25 `MaxRenderPixels`).
pub const DEFAULT_MAX_PIXELS: u64 = 268_435_456;
/// Default of `max_island_pixels`: 64 Mi pixels (chapter 25 `MaxRasterIslandPixels`).
pub const DEFAULT_MAX_ISLAND_PIXELS: u64 = 67_108_864;
/// Default of `max_layer_depth` (chapter 25 `MaxRasterLayerDepth`).
pub const DEFAULT_MAX_LAYER_DEPTH: u32 = 64;
/// Default of `max_layer_pixels`: 1 Gi pixels (chapter 25 `MaxRasterLayerPixels`).
pub const DEFAULT_MAX_LAYER_PIXELS: u64 = 1_073_741_824;
/// Default of `memory_budget_bytes`: 2 GiB (chapter 05 `MemoryBudgetBytes`, `Server` preset).
pub const DEFAULT_MEMORY_BUDGET_BYTES: u64 = 2_147_483_648;
/// Default of `max_effect_radius_px` (chapter 25 `MaxEffectRadiusPoints`).
pub const DEFAULT_MAX_EFFECT_RADIUS_PX: f32 = 500.0;

/// The most levels of sub-lists that the core draws.
pub const MAX_SUB_LIST_DEPTH: u32 = 64;

/// Message token of the target-size limit.
pub const TOKEN_MAX_PIXELS: &str = "max_pixels";
/// Message token of the raster-island size limit.
pub const TOKEN_MAX_ISLAND_PIXELS: &str = "max_island_pixels";
/// Message token of the memory budget.
pub const TOKEN_MEMORY_BUDGET: &str = "memory_budget_bytes";
/// Message token of the layer-depth limit.
pub const TOKEN_MAX_LAYER_DEPTH: &str = "max_layer_depth";
/// Message token of the layer-size limit.
pub const TOKEN_MAX_LAYER_PIXELS: &str = "max_layer_pixels";

/// The limits of a context with every 0 replaced by its default.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct ResolvedLimits {
    /// Largest page target in pixels.
    pub max_pixels: u64,
    /// Largest raster-island target in pixels.
    pub max_island_pixels: u64,
    /// Deepest layer nesting the core renders.
    pub max_layer_depth: u32,
    /// Largest layer in pixels.
    pub max_layer_pixels: u64,
    /// Bytes of accounted native memory.
    pub memory_budget_bytes: u64,
    /// Largest effect radius in device pixels.
    pub max_effect_radius_px: f32,
    /// The limits of the decoder; its memory fields are those of no context.
    pub decode: DecodeLimits,
}

const fn or_default(value: u64, default: u64) -> u64 {
    if value == 0 { default } else { value }
}

/// The decoder limits of a context.
fn decode_limits(limits: &Limits) -> DecodeLimits {
    let default = DecodeLimits::default();
    let or = |value: u32, default: u32| if value == 0 { default } else { value };
    DecodeLimits {
        max_commands: or(limits.max_display_list_commands, default.max_commands),
        max_path_points: or(limits.max_display_list_path_points, default.max_path_points),
        max_resources_per_kind: or(
            limits.max_display_list_resources_per_kind,
            default.max_resources_per_kind,
        ),
        max_sub_list_depth: or(limits.max_sub_list_depth, default.max_sub_list_depth),
        ..default
    }
}

impl ResolvedLimits {
    /// Replaces each 0 of `limits` with its default.
    #[must_use]
    pub fn resolve(limits: &Limits) -> Self {
        Self {
            max_pixels: or_default(limits.max_pixels, DEFAULT_MAX_PIXELS),
            max_island_pixels: or_default(limits.max_island_pixels, DEFAULT_MAX_ISLAND_PIXELS),
            max_layer_depth: if limits.max_layer_depth == 0 {
                DEFAULT_MAX_LAYER_DEPTH
            } else {
                limits.max_layer_depth
            },
            max_layer_pixels: or_default(limits.max_layer_pixels, DEFAULT_MAX_LAYER_PIXELS),
            memory_budget_bytes: or_default(
                limits.memory_budget_bytes,
                DEFAULT_MEMORY_BUDGET_BYTES,
            ),
            max_effect_radius_px: if limits.max_effect_radius_px == 0.0 {
                DEFAULT_MAX_EFFECT_RADIUS_PX
            } else {
                limits.max_effect_radius_px
            },
            decode: decode_limits(limits),
        }
    }

    /// Refuses a page target of `pixels` above `max_pixels`.
    ///
    /// # Errors
    ///
    /// `PS_ERR_LIMIT` with the token [`TOKEN_MAX_PIXELS`].
    pub fn check_page(&self, pixels: u64) -> Result<(), Error> {
        check(TOKEN_MAX_PIXELS, pixels, self.max_pixels, "page target")
    }

    /// Refuses an island target of `pixels` above `max_island_pixels`.
    ///
    /// # Errors
    ///
    /// `PS_ERR_LIMIT` with the token [`TOKEN_MAX_ISLAND_PIXELS`].
    pub fn check_island(&self, pixels: u64) -> Result<(), Error> {
        check(
            TOKEN_MAX_ISLAND_PIXELS,
            pixels,
            self.max_island_pixels,
            "island target",
        )
    }

    /// Refuses a level of `DrawList` commands above `max_layer_depth`, which the managed backend takes for them too.
    ///
    /// # Errors
    ///
    /// `PS_ERR_UNSUPPORTED` with the token [`TOKEN_MAX_LAYER_DEPTH`].
    pub fn check_sub_list_level(&self, level: u32) -> Result<(), Error> {
        if level > self.max_layer_depth {
            return Err(unsupported_layer(
                TOKEN_MAX_LAYER_DEPTH,
                u64::from(level),
                u64::from(self.max_layer_depth),
            ));
        }
        Ok(())
    }
}

fn check(token: &str, requested: u64, allowed: u64, what: &str) -> Result<(), Error> {
    if requested > allowed {
        Err(limit_error(token, requested, allowed, what))
    } else {
        Ok(())
    }
}

/// `PS_ERR_LIMIT` with the message `"<token>: requested <requested>, allowed <allowed> (<what>)"`.
#[must_use]
pub fn limit_error(token: &str, requested: u64, allowed: u64, what: &str) -> Error {
    Error::limit(format!(
        "{token}: requested {requested}, allowed {allowed} ({what})"
    ))
}

/// Maps a refusal of the memory account to its status: a limit and an overflow are `PS_ERR_LIMIT`, an allocator that says no
/// is `PS_ERR_OUT_OF_MEMORY`.
#[must_use]
pub fn budget_error(error: BudgetError, what: &str) -> Error {
    match error {
        BudgetError::Limit { requested, allowed } => {
            limit_error(TOKEN_MEMORY_BUDGET, requested, allowed, what)
        }
        BudgetError::Overflow => Error::limit(format!(
            "{TOKEN_MEMORY_BUDGET}: the size of the buffer overflows ({what})"
        )),
        BudgetError::OutOfMemory => {
            Error::out_of_memory(format!("could not allocate memory ({what})"))
        }
    }
}

/// Checks the values of a `context_create` request that no later call could repair.
///
/// # Errors
///
/// `PS_ERR_INVALID_ARGUMENT` when `max_threads` is above [`MAX_THREADS`] or `max_effect_radius_px` is negative or not
/// finite.
pub fn check_options(options: &PsContextOptions) -> Result<(), Error> {
    if options.max_threads > MAX_THREADS {
        return Err(Error::invalid_argument(format!(
            "context_create: max_threads {} is above {MAX_THREADS}",
            options.max_threads
        )));
    }
    if !options.max_effect_radius_px.is_finite() || options.max_effect_radius_px < 0.0 {
        return Err(Error::invalid_argument(
            "context_create: max_effect_radius_px is negative or not finite",
        ));
    }
    Ok(())
}

/// The `PS_DEGRADED_*` bits of one render call (`PsRenderResult.degraded_flags`).
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub struct Degraded(u32);

impl Degraded {
    /// Nothing degraded.
    #[must_use]
    pub const fn none() -> Self {
        Self(0)
    }

    /// The bits for `PsRenderResult.degraded_flags`.
    #[must_use]
    pub const fn bits(self) -> u32 {
        self.0
    }

    /// Clamps an effect radius to `max_effect_radius_px` as FR-RAS-239 does and records `PS_DEGRADED_EFFECT_RADIUS` when it
    /// had to. A radius that is not above the limit (and NaN) is returned unchanged.
    pub fn clamp_effect_radius(&mut self, limits: &ResolvedLimits, radius_px: f32) -> f32 {
        if radius_px > limits.max_effect_radius_px {
            self.0 |= PS_DEGRADED_EFFECT_RADIUS;
            limits.max_effect_radius_px
        } else {
            radius_px
        }
    }
}

/// The pre-scan of the layer commands of a page (see the module comment).
///
/// The walk that prefetches images calls [`LayerScan::enter`] for every layer it opens, with the layer's size in pixels
/// (the bounds hint intersected with the clip and the parent, FR-RAS-023), and [`LayerScan::leave`] when the layer closes.
/// The first layer beyond a limit ends the scan with `PS_ERR_UNSUPPORTED` before the call has written a pixel or invoked a
/// callback.
#[derive(Debug, Clone, Copy)]
pub struct LayerScan {
    max_depth: u32,
    max_pixels: u64,
    depth: u32,
}

impl LayerScan {
    /// A scan at depth 0 under the limits of a context.
    #[must_use]
    pub const fn new(limits: &ResolvedLimits) -> Self {
        Self {
            max_depth: limits.max_layer_depth,
            max_pixels: limits.max_layer_pixels,
            depth: 0,
        }
    }

    /// The current nesting depth.
    #[must_use]
    pub const fn depth(&self) -> u32 {
        self.depth
    }

    /// Opens a layer of `pixels`.
    ///
    /// # Errors
    ///
    /// `PS_ERR_UNSUPPORTED` with the token [`TOKEN_MAX_LAYER_DEPTH`] when this layer is nested deeper than `max_layer_depth`,
    /// or [`TOKEN_MAX_LAYER_PIXELS`] when it has more than `max_layer_pixels`.
    pub fn enter(&mut self, pixels: u64) -> Result<(), Error> {
        let depth = self.depth.saturating_add(1);
        if depth > self.max_depth {
            return Err(unsupported_layer(
                TOKEN_MAX_LAYER_DEPTH,
                u64::from(depth),
                u64::from(self.max_depth),
            ));
        }
        if pixels > self.max_pixels {
            return Err(unsupported_layer(
                TOKEN_MAX_LAYER_PIXELS,
                pixels,
                self.max_pixels,
            ));
        }
        self.depth = depth;
        Ok(())
    }

    /// Closes the innermost layer.
    pub fn leave(&mut self) {
        self.depth = self.depth.saturating_sub(1);
    }
}

fn unsupported_layer(token: &str, requested: u64, allowed: u64) -> Error {
    Error::unsupported(format!(
        "{token}: requested {requested}, allowed {allowed} (the managed backend degrades this page)"
    ))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn zero_selects_the_defaults_and_a_value_is_kept() {
        let resolved = ResolvedLimits::resolve(&Limits::UNSET);

        assert_eq!(resolved.max_pixels, 256 * 1024 * 1024);
        assert_eq!(resolved.max_island_pixels, 64 * 1024 * 1024);
        assert_eq!(resolved.max_layer_depth, 64);
        assert_eq!(resolved.max_layer_pixels, 1 << 30);
        assert_eq!(resolved.memory_budget_bytes, 2 << 30);
        assert_eq!(resolved.max_effect_radius_px.to_bits(), 500.0_f32.to_bits());

        let custom = Limits {
            max_pixels: 7,
            max_effect_radius_px: 3.5,
            ..Limits::UNSET
        };
        assert_eq!(ResolvedLimits::resolve(&custom).max_pixels, 7);
        assert_eq!(
            ResolvedLimits::resolve(&custom)
                .max_effect_radius_px
                .to_bits(),
            3.5_f32.to_bits()
        );
    }

    #[test]
    fn the_layer_scan_counts_depth_and_unwinds() {
        let limits = ResolvedLimits::resolve(&Limits {
            max_layer_depth: 2,
            ..Limits::UNSET
        });
        let mut scan = LayerScan::new(&limits);

        assert!(scan.enter(1).is_ok());
        assert!(scan.enter(1).is_ok());
        assert!(scan.enter(1).is_err());
        scan.leave();
        assert!(scan.enter(1).is_ok());
        assert_eq!(scan.depth(), 2);
    }
}
