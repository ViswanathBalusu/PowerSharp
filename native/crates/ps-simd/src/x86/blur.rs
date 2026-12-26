//! The passes of a blur over 16-bit samples: those of [`crate::scalar`], of which the compiler makes code for the instruction set.

/// The kernels for the instruction set of the module that uses this.
macro_rules! blur_kernels {
    ($feature:literal) => {
        use crate::scalar::blur;

        #[target_feature(enable = $feature)]
        pub(super) fn convolve(
            output: &mut [u16],
            samples: &[u16],
            stride: usize,
            weights: &[u32],
            start: u32,
        ) {
            blur::convolve(output, samples, stride, weights, start);
        }

        #[target_feature(enable = $feature)]
        pub(super) fn halve(output: &mut [u16], taps: [&[u16]; 5]) {
            blur::halve(output, taps);
        }

        #[target_feature(enable = $feature)]
        pub(super) fn double_even(output: &mut [u16], taps: [&[u16]; 3]) {
            blur::double_even(output, taps);
        }

        #[target_feature(enable = $feature)]
        pub(super) fn double_odd(output: &mut [u16], taps: [&[u16]; 2]) {
            blur::double_odd(output, taps);
        }
    };
}
