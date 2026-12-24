//! The operations of the kernels on the 16-byte registers of SSE4.1, and the kernels that they make.
//!
//! The names say the type of an item where it matters: `u8`, `u16`, `u32`, `i32` or `f32`.

use core::arch::x86_64::*;

/// The items of 32 bits in a register, which are also the pixels.
pub(super) const LANES: usize = 4;
/// The bytes of a register.
pub(super) const BYTES: usize = 16;
/// The pixels whose four channels take 32 bits each in a register.
pub(super) const WIDE: usize = 1;

pub(super) type Integers = __m128i;
pub(super) type Floats = __m128;

memory!("sse4.1": load_bytes, store_bytes, [u8; 16], __m128i, _mm_loadu_si128, _mm_storeu_si128);
memory!("sse4.1": load_u32, store_u32, [u32; 4], __m128i, _mm_loadu_si128, _mm_storeu_si128);
memory!("sse4.1": load_half, store_half, [u16; 4], __m128i, _mm_loadl_epi64, _mm_storel_epi64);

/// Gives an intrinsic the name that both levels share.
macro_rules! same {
    ($($name:ident = $intrinsic:ident($($argument:ident: $type:ty),*) -> $result:ty;)*) => {$(
        #[inline]
        #[target_feature(enable = "sse4.1")]
        pub(super) fn $name($($argument: $type),*) -> $result {
            $intrinsic($($argument),*)
        }
    )*};
}

same! {
    splat_u8 = _mm_set1_epi8(value: i8) -> Integers;
    splat_u16 = _mm_set1_epi16(value: i16) -> Integers;
    splat_u32 = _mm_set1_epi32(value: i32) -> Integers;
    add_u16 = _mm_add_epi16(a: Integers, b: Integers) -> Integers;
    add_u32 = _mm_add_epi32(a: Integers, b: Integers) -> Integers;
    sub_u32 = _mm_sub_epi32(a: Integers, b: Integers) -> Integers;
    add_u8 = _mm_add_epi8(a: Integers, b: Integers) -> Integers;
    add_saturated_u8 = _mm_adds_epu8(a: Integers, b: Integers) -> Integers;
    multiply_u16 = _mm_mullo_epi16(a: Integers, b: Integers) -> Integers;
    multiply_high_u16 = _mm_mulhi_epu16(a: Integers, b: Integers) -> Integers;
    multiply_u32 = _mm_mullo_epi32(a: Integers, b: Integers) -> Integers;
    multiply_even_u32 = _mm_mul_epu32(a: Integers, b: Integers) -> Integers;
    multiply_add_i16 = _mm_madd_epi16(a: Integers, b: Integers) -> Integers;
    min_i32 = _mm_min_epi32(a: Integers, b: Integers) -> Integers;
    max_i32 = _mm_max_epi32(a: Integers, b: Integers) -> Integers;
    low_u8 = _mm_unpacklo_epi8(a: Integers, b: Integers) -> Integers;
    high_u8 = _mm_unpackhi_epi8(a: Integers, b: Integers) -> Integers;
    low_u16 = _mm_unpacklo_epi16(a: Integers, b: Integers) -> Integers;
    high_u16 = _mm_unpackhi_epi16(a: Integers, b: Integers) -> Integers;
    low_u64 = _mm_unpacklo_epi64(a: Integers, b: Integers) -> Integers;
    high_u64 = _mm_unpackhi_epi64(a: Integers, b: Integers) -> Integers;
    pack_u16 = _mm_packus_epi16(a: Integers, b: Integers) -> Integers;
    shuffle_u8 = _mm_shuffle_epi8(a: Integers, order: Integers) -> Integers;
    invert = _mm_andnot_si128(a: Integers, b: Integers) -> Integers;
    zero = _mm_setzero_si128() -> Integers;
    splat_f32 = _mm_set1_ps(value: f32) -> Floats;
    add_f32 = _mm_add_ps(a: Floats, b: Floats) -> Floats;
    sub_f32 = _mm_sub_ps(a: Floats, b: Floats) -> Floats;
    multiply_f32 = _mm_mul_ps(a: Floats, b: Floats) -> Floats;
    divide_f32 = _mm_div_ps(a: Floats, b: Floats) -> Floats;
    min_f32 = _mm_min_ps(a: Floats, b: Floats) -> Floats;
    sqrt_f32 = _mm_sqrt_ps(a: Floats) -> Floats;
    floor_f32 = _mm_floor_ps(a: Floats) -> Floats;
    and_f32 = _mm_and_ps(a: Floats, b: Floats) -> Floats;
    and_not_f32 = _mm_andnot_ps(a: Floats, b: Floats) -> Floats;
    to_f32 = _mm_cvtepi32_ps(a: Integers) -> Floats;
    truncate_f32 = _mm_cvttps_epi32(a: Floats) -> Integers;
    is_less = _mm_cmplt_ps(a: Floats, b: Floats) -> Floats;
    is_at_most = _mm_cmple_ps(a: Floats, b: Floats) -> Floats;
    is_equal = _mm_cmpeq_ps(a: Floats, b: Floats) -> Floats;
}

/// The items of `a` where the mask is set, else those of `b`.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn select(mask: Floats, a: Floats, b: Floats) -> Floats {
    _mm_blendv_ps(b, a, mask)
}

/// Shifts each item of 32 bits to the right by the count of [`shift_count`].
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn shift_u32(a: Integers, count: __m128i) -> Integers {
    _mm_srl_epi32(a, count)
}

#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn shift_right_u16<const BITS: i32>(a: Integers) -> Integers {
    _mm_srli_epi16::<BITS>(a)
}

#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn shift_right_u32<const BITS: i32>(a: Integers) -> Integers {
    _mm_srli_epi32::<BITS>(a)
}

#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn shift_right_i32<const BITS: i32>(a: Integers) -> Integers {
    _mm_srai_epi32::<BITS>(a)
}

#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn shift_right_u64<const BITS: i32>(a: Integers) -> Integers {
    _mm_srli_epi64::<BITS>(a)
}

/// The odd items of 32 bits of `odd` beside the even ones of `even`.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn interleave_u32(even: Integers, odd: Integers) -> Integers {
    _mm_blend_epi16::<0b1100_1100>(even, odd)
}

/// The last of each four items of 32 bits, four times.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn last_u32(a: Integers) -> Integers {
    _mm_shuffle_epi32::<0xFF>(a)
}

/// An order of bytes for [`shuffle_u8`], or 16 other bytes for each half of a register.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn halves(values: &[u8; 16]) -> Integers {
    load_bytes(values)
}

/// A value for all channels of each pixel.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn each_i32([value]: [i32; WIDE]) -> Integers {
    _mm_set1_epi32(value)
}

/// A value for all channels of each pixel.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn each_f32([value]: [f32; WIDE]) -> Floats {
    _mm_set1_ps(value)
}

/// Each byte in the lowest bits of an item of 32 bits.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn widen_u8(values: [u8; LANES]) -> Integers {
    _mm_cvtepu8_epi32(_mm_cvtsi32_si128(i32::from_le_bytes(values)))
}

/// Each sample as an item of 32 bits.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn widen_u16(values: &[u16; LANES]) -> Integers {
    _mm_cvtepu16_epi32(load_half(values))
}

/// Writes items of 32 bits that are below 2^16.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn narrow_u16(values: &mut [u16; LANES], items: Integers) {
    store_half(values, _mm_packus_epi32(items, items));
}

/// Pixels whose channels are items of 32 bits below 256.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn narrow_pixels(channels: Integers) -> [[u8; 4]; WIDE] {
    let words = _mm_packus_epi32(channels, channels);
    let bytes = _mm_packus_epi16(words, words);
    [_mm_cvtsi128_si32(bytes).to_le_bytes()]
}

/// Four pixels as bytes.
pub(super) fn bytes_of(pixels: &[crate::kernels::Pixel; 4]) -> [u8; 16] {
    let mut bytes = [0; 16];
    for (byte, &value) in bytes.iter_mut().zip(pixels.as_flattened()) {
        *byte = value;
    }
    bytes
}

/// 16 bytes for each half of a register.
#[inline]
#[target_feature(enable = "sse4.1")]
pub(super) fn join([bytes]: [&[u8; 16]; WIDE]) -> Integers {
    load_bytes(bytes)
}

pub(super) mod blend {
    blend_kernels!("sse4.1");
}
pub(super) mod blur {
    blur_kernels!("sse4.1");

    #[target_feature(enable = "sse4.1")]
    pub(in crate::x86) fn mean(
        line: &[u16],
        output: &mut [u16],
        lanes: usize,
        reach: (usize, usize),
    ) {
        match (size_of(reach), lanes) {
            (Some(size), 4) => mean_of::<1>(line, output, size, reach),
            (Some(size), 16) => mean_of::<4>(line, output, size, reach),
            (Some(size), 64) => mean_of::<16>(line, output, size, reach),
            _ => crate::scalar::mean(line, output, lanes, reach),
        }
    }
}
mod composite {
    composite_kernels!("sse4.1");
}
mod gradient {
    gradient_kernels!("sse4.1");
}
mod mask {
    mask_kernels!("sse4.1");
}
mod sample {
    sample_kernels!("sse4.1");
}

table!(crate::Level::Sse41);
