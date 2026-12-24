//! The operations of the kernels on the 32-byte registers of AVX2, and the kernels that they make.
//!
//! The names say the type of an item where it matters: `u8`, `u16`, `u32`, `i32` or `f32`.

use core::arch::x86_64::*;

use super::sse41::load_bytes as load_16;

/// The items of 32 bits in a register, which are also the pixels.
pub(super) const LANES: usize = 8;
/// The bytes of a register.
pub(super) const BYTES: usize = 32;
/// The pixels whose four channels take 32 bits each in a register.
pub(super) const WIDE: usize = 2;

pub(super) type Integers = __m256i;
pub(super) type Floats = __m256;

memory!("avx2": load_bytes, store_bytes, [u8; 32], __m256i, _mm256_loadu_si256, _mm256_storeu_si256);
memory!("avx2": load_u32, store_u32, [u32; 8], __m256i, _mm256_loadu_si256, _mm256_storeu_si256);
memory!("avx2": load_half, store_half, [u16; 8], __m128i, _mm_loadu_si128, _mm_storeu_si128);

/// Gives an intrinsic the name that both levels share.
macro_rules! same {
    ($($name:ident = $intrinsic:ident($($argument:ident: $type:ty),*) -> $result:ty;)*) => {$(
        #[inline]
        #[target_feature(enable = "avx2")]
        pub(super) fn $name($($argument: $type),*) -> $result {
            $intrinsic($($argument),*)
        }
    )*};
}

same! {
    splat_u8 = _mm256_set1_epi8(value: i8) -> Integers;
    splat_u16 = _mm256_set1_epi16(value: i16) -> Integers;
    splat_u32 = _mm256_set1_epi32(value: i32) -> Integers;
    add_u16 = _mm256_add_epi16(a: Integers, b: Integers) -> Integers;
    add_u32 = _mm256_add_epi32(a: Integers, b: Integers) -> Integers;
    sub_u32 = _mm256_sub_epi32(a: Integers, b: Integers) -> Integers;
    add_u8 = _mm256_add_epi8(a: Integers, b: Integers) -> Integers;
    add_saturated_u8 = _mm256_adds_epu8(a: Integers, b: Integers) -> Integers;
    multiply_u16 = _mm256_mullo_epi16(a: Integers, b: Integers) -> Integers;
    multiply_high_u16 = _mm256_mulhi_epu16(a: Integers, b: Integers) -> Integers;
    multiply_u32 = _mm256_mullo_epi32(a: Integers, b: Integers) -> Integers;
    multiply_even_u32 = _mm256_mul_epu32(a: Integers, b: Integers) -> Integers;
    multiply_add_i16 = _mm256_madd_epi16(a: Integers, b: Integers) -> Integers;
    min_i32 = _mm256_min_epi32(a: Integers, b: Integers) -> Integers;
    max_i32 = _mm256_max_epi32(a: Integers, b: Integers) -> Integers;
    low_u8 = _mm256_unpacklo_epi8(a: Integers, b: Integers) -> Integers;
    high_u8 = _mm256_unpackhi_epi8(a: Integers, b: Integers) -> Integers;
    low_u16 = _mm256_unpacklo_epi16(a: Integers, b: Integers) -> Integers;
    high_u16 = _mm256_unpackhi_epi16(a: Integers, b: Integers) -> Integers;
    low_u64 = _mm256_unpacklo_epi64(a: Integers, b: Integers) -> Integers;
    high_u64 = _mm256_unpackhi_epi64(a: Integers, b: Integers) -> Integers;
    pack_u16 = _mm256_packus_epi16(a: Integers, b: Integers) -> Integers;
    shuffle_u8 = _mm256_shuffle_epi8(a: Integers, order: Integers) -> Integers;
    invert = _mm256_andnot_si256(a: Integers, b: Integers) -> Integers;
    zero = _mm256_setzero_si256() -> Integers;
    splat_f32 = _mm256_set1_ps(value: f32) -> Floats;
    add_f32 = _mm256_add_ps(a: Floats, b: Floats) -> Floats;
    sub_f32 = _mm256_sub_ps(a: Floats, b: Floats) -> Floats;
    multiply_f32 = _mm256_mul_ps(a: Floats, b: Floats) -> Floats;
    divide_f32 = _mm256_div_ps(a: Floats, b: Floats) -> Floats;
    min_f32 = _mm256_min_ps(a: Floats, b: Floats) -> Floats;
    sqrt_f32 = _mm256_sqrt_ps(a: Floats) -> Floats;
    floor_f32 = _mm256_floor_ps(a: Floats) -> Floats;
    and_f32 = _mm256_and_ps(a: Floats, b: Floats) -> Floats;
    and_not_f32 = _mm256_andnot_ps(a: Floats, b: Floats) -> Floats;
    to_f32 = _mm256_cvtepi32_ps(a: Integers) -> Floats;
    truncate_f32 = _mm256_cvttps_epi32(a: Floats) -> Integers;
}

/// Whether `a` is below `b`; not for NaN.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn is_less(a: Floats, b: Floats) -> Floats {
    _mm256_cmp_ps::<_CMP_LT_OQ>(a, b)
}

#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn is_at_most(a: Floats, b: Floats) -> Floats {
    _mm256_cmp_ps::<_CMP_LE_OQ>(a, b)
}

#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn is_equal(a: Floats, b: Floats) -> Floats {
    _mm256_cmp_ps::<_CMP_EQ_OQ>(a, b)
}

/// The items of `a` where the mask is set, else those of `b`.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn select(mask: Floats, a: Floats, b: Floats) -> Floats {
    _mm256_blendv_ps(b, a, mask)
}

/// Shifts each item of 32 bits to the right by the count of [`shift_count`].
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn shift_u32(a: Integers, count: __m128i) -> Integers {
    _mm256_srl_epi32(a, count)
}

#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn shift_right_u16<const BITS: i32>(a: Integers) -> Integers {
    _mm256_srli_epi16::<BITS>(a)
}

#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn shift_right_u32<const BITS: i32>(a: Integers) -> Integers {
    _mm256_srli_epi32::<BITS>(a)
}

#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn shift_right_i32<const BITS: i32>(a: Integers) -> Integers {
    _mm256_srai_epi32::<BITS>(a)
}

#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn shift_right_u64<const BITS: i32>(a: Integers) -> Integers {
    _mm256_srli_epi64::<BITS>(a)
}

/// The odd items of 32 bits of `odd` beside the even ones of `even`.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn interleave_u32(even: Integers, odd: Integers) -> Integers {
    _mm256_blend_epi16::<0b1100_1100>(even, odd)
}

/// The last of each four items of 32 bits, four times.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn last_u32(a: Integers) -> Integers {
    _mm256_shuffle_epi32::<0xFF>(a)
}

/// An order of bytes for [`shuffle_u8`], or 16 other bytes for each half of a register.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn halves(values: &[u8; 16]) -> Integers {
    let half = load_16(values);
    _mm256_set_m128i(half, half)
}

/// A value for all channels of each pixel.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn each_i32([first, second]: [i32; WIDE]) -> Integers {
    _mm256_set_m128i(_mm_set1_epi32(second), _mm_set1_epi32(first))
}

/// A value for all channels of each pixel.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn each_f32([first, second]: [f32; WIDE]) -> Floats {
    _mm256_set_m128(_mm_set1_ps(second), _mm_set1_ps(first))
}

/// Each byte in the lowest bits of an item of 32 bits.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn widen_u8(values: [u8; LANES]) -> Integers {
    _mm256_cvtepu8_epi32(_mm_cvtsi64_si128(i64::from_le_bytes(values)))
}

/// Each sample as an item of 32 bits.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn widen_u16(values: &[u16; LANES]) -> Integers {
    _mm256_cvtepu16_epi32(load_half(values))
}

/// Writes items of 32 bits that are below 2^16.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn narrow_u16(values: &mut [u16; LANES], items: Integers) {
    // The packing works within each half, so that the first and the third quarter have the samples.
    let packed = _mm256_permute4x64_epi64::<0b00_00_10_00>(_mm256_packus_epi32(items, items));
    store_half(values, _mm256_castsi256_si128(packed));
}

/// Pixels whose channels are items of 32 bits below 256.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn narrow_pixels(channels: Integers) -> [[u8; 4]; WIDE] {
    let words = _mm256_packus_epi32(channels, channels);
    let bytes = _mm256_packus_epi16(words, words);
    [
        _mm256_castsi256_si128(bytes),
        _mm256_extracti128_si256::<1>(bytes),
    ]
    .map(|half| _mm_cvtsi128_si32(half).to_le_bytes())
}

pub(super) use super::sse41::bytes_of;

/// 16 bytes for each half of a register.
#[inline]
#[target_feature(enable = "avx2")]
pub(super) fn join([first, second]: [&[u8; 16]; WIDE]) -> Integers {
    _mm256_set_m128i(load_16(second), load_16(first))
}

mod blend {
    blend_kernels!("avx2");
}
mod blur {
    blur_kernels!("avx2");

    #[target_feature(enable = "avx2")]
    pub(in crate::x86) fn mean(
        line: &[u16],
        output: &mut [u16],
        lanes: usize,
        reach: (usize, usize),
    ) {
        match (size_of(reach), lanes) {
            // A pixel of four samples is half a register; AVX2 includes SSE4.1.
            (Some(size), 4) => {
                crate::x86::sse41::blur::mean_of::<1>(line, output, size, reach);
            }
            (Some(size), 16) => mean_of::<2>(line, output, size, reach),
            (Some(size), 64) => mean_of::<8>(line, output, size, reach),
            _ => crate::scalar::mean(line, output, lanes, reach),
        }
    }
}
mod composite {
    composite_kernels!("avx2");
}
mod gradient {
    gradient_kernels!("avx2");
}
mod mask {
    mask_kernels!("avx2");
}
mod sample {
    sample_kernels!("avx2");
}

table!(crate::Level::Avx2);
