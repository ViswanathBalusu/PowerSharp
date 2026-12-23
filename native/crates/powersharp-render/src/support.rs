//! What the core draws (FR-NAT-073, T26.09.06): one table with every opcode, paint kind, blend mode, composite operator, mask kind
//! and effect of the format. A call compares it with the feature set of the list before it asks for anything or writes.
//!
//! For tests, the cargo feature `test-disable-<entry>` takes an entry out of a build.

use ps_dl::{BlendMode, CompositeOperator, EffectKind, FeatureSet, MaskKind, Opcode, PaintKind};

/// Something that a display list can use.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[allow(
    missing_docs,
    reason = "each variant holds the enumeration of its name"
)]
pub enum Feature {
    Opcode(Opcode),
    PaintKind(PaintKind),
    BlendMode(BlendMode),
    CompositeOperator(CompositeOperator),
    MaskKind(MaskKind),
    EffectKind(EffectKind),
}

impl Feature {
    /// Whether a list uses it.
    #[must_use]
    pub const fn is_used(self, features: &FeatureSet) -> bool {
        match self {
            Self::Opcode(value) => features.has_opcode(value),
            Self::PaintKind(value) => features.has_paint(value),
            Self::BlendMode(value) => features.has_blend(value),
            Self::CompositeOperator(value) => features.has_operator(value),
            Self::MaskKind(value) => features.has_mask(value),
            Self::EffectKind(value) => features.has_effect(value),
        }
    }
}

/// A line of the table.
#[derive(Debug, Clone, Copy)]
pub struct Entry {
    /// What the line is about.
    pub feature: Feature,
    /// Its name in messages.
    pub name: &'static str,
    /// Whether this build draws it.
    pub is_implemented: bool,
}

macro_rules! table {
    ($($kind:ident::$member:ident, $name:literal, $entry:literal;)+) => {
        /// The table, in the order in which a missing feature is reported.
        pub const TABLE: &[Entry] = &[$(Entry {
            feature: Feature::$kind($kind::$member),
            name: $name,
            is_implemented: !cfg!(feature = $entry),
        }),+];
    };
}

table! {
    Opcode::PushTransform, "the command PushTransform", "test-disable-push-transform";
    Opcode::PopTransform, "the command PopTransform", "test-disable-pop-transform";
    Opcode::PushClip, "the command PushClip", "test-disable-push-clip";
    Opcode::PushClipGlyphs, "the command PushClipGlyphs", "test-disable-push-clip-glyphs";
    Opcode::PopClip, "the command PopClip", "test-disable-pop-clip";
    Opcode::PushLayer, "the command PushLayer", "test-disable-push-layer";
    Opcode::PopLayer, "the command PopLayer", "test-disable-pop-layer";
    Opcode::FillPath, "the command FillPath", "test-disable-fill-path";
    Opcode::StrokePath, "the command StrokePath", "test-disable-stroke-path";
    Opcode::DrawImage, "the command DrawImage", "test-disable-draw-image";
    Opcode::DrawGlyphRun, "the command DrawGlyphRun", "test-disable-draw-glyph-run";
    Opcode::DrawList, "the command DrawList", "test-disable-draw-list";
    Opcode::BeginTag, "the command BeginTag", "test-disable-begin-tag";
    Opcode::EndTag, "the command EndTag", "test-disable-end-tag";
    Opcode::BeginArtifact, "the command BeginArtifact", "test-disable-begin-artifact";
    Opcode::EndArtifact, "the command EndArtifact", "test-disable-end-artifact";
    Opcode::Link, "the command Link", "test-disable-link";
    Opcode::BeginElement, "the command BeginElement", "test-disable-begin-element";
    Opcode::EndElement, "the command EndElement", "test-disable-end-element";
    PaintKind::Solid, "the paint Solid", "test-disable-solid-paint";
    PaintKind::LinearGradient, "the paint LinearGradient", "test-disable-linear-gradient";
    PaintKind::RadialGradient, "the paint RadialGradient", "test-disable-radial-gradient";
    PaintKind::RectGradient, "the paint RectGradient", "test-disable-rect-gradient";
    PaintKind::ShapeGradient, "the paint ShapeGradient", "test-disable-shape-gradient";
    PaintKind::Pattern, "the paint Pattern", "test-disable-pattern-paint";
    PaintKind::Image, "the paint Image", "test-disable-image-paint";
    PaintKind::SweepGradient, "the paint SweepGradient", "test-disable-sweep";
    BlendMode::Normal, "the blend mode Normal", "test-disable-normal-blend";
    BlendMode::Multiply, "the blend mode Multiply", "test-disable-multiply";
    BlendMode::Screen, "the blend mode Screen", "test-disable-screen";
    BlendMode::Overlay, "the blend mode Overlay", "test-disable-overlay-blend";
    BlendMode::Darken, "the blend mode Darken", "test-disable-darken";
    BlendMode::Lighten, "the blend mode Lighten", "test-disable-lighten";
    BlendMode::ColorDodge, "the blend mode ColorDodge", "test-disable-color-dodge";
    BlendMode::ColorBurn, "the blend mode ColorBurn", "test-disable-color-burn";
    BlendMode::HardLight, "the blend mode HardLight", "test-disable-hard-light";
    BlendMode::SoftLight, "the blend mode SoftLight", "test-disable-soft-light";
    BlendMode::Difference, "the blend mode Difference", "test-disable-difference";
    BlendMode::Exclusion, "the blend mode Exclusion", "test-disable-exclusion";
    BlendMode::Hue, "the blend mode Hue", "test-disable-hue";
    BlendMode::Saturation, "the blend mode Saturation", "test-disable-saturation";
    BlendMode::Color, "the blend mode Color", "test-disable-color-blend";
    BlendMode::Luminosity, "the blend mode Luminosity", "test-disable-luminosity-blend";
    CompositeOperator::SourceOver, "the operator SourceOver", "test-disable-source-over";
    CompositeOperator::Clear, "the operator Clear", "test-disable-operators";
    CompositeOperator::Copy, "the operator Copy", "test-disable-operators";
    CompositeOperator::Destination, "the operator Destination", "test-disable-operators";
    CompositeOperator::DestinationOver, "the operator DestinationOver", "test-disable-operators";
    CompositeOperator::SourceIn, "the operator SourceIn", "test-disable-operators";
    CompositeOperator::DestinationIn, "the operator DestinationIn", "test-disable-operators";
    CompositeOperator::SourceOut, "the operator SourceOut", "test-disable-operators";
    CompositeOperator::DestinationOut, "the operator DestinationOut", "test-disable-operators";
    CompositeOperator::SourceAtop, "the operator SourceAtop", "test-disable-operators";
    CompositeOperator::DestinationAtop, "the operator DestinationAtop", "test-disable-operators";
    CompositeOperator::Xor, "the operator Xor", "test-disable-operators";
    CompositeOperator::PlusLighter, "the operator PlusLighter", "test-disable-operators";
    MaskKind::Alpha, "the soft mask Alpha", "test-disable-alpha-mask";
    MaskKind::Luminosity, "the soft mask Luminosity", "test-disable-luminosity-mask";
    EffectKind::OuterShadow, "the effect OuterShadow", "test-disable-outer-shadow";
    EffectKind::InnerShadow, "the effect InnerShadow", "test-disable-inner-shadow";
    EffectKind::Glow, "the effect Glow", "test-disable-glow";
    EffectKind::SoftEdge, "the effect SoftEdge", "test-disable-soft-edge";
    EffectKind::Reflection, "the effect Reflection", "test-disable-reflection";
    EffectKind::Blur, "the effect Blur", "test-disable-blur";
    EffectKind::FillOverlay, "the effect FillOverlay", "test-disable-fill-overlay";
}

/// The first feature that a list uses and the core does not draw.
#[must_use]
pub fn first_unsupported(features: &FeatureSet) -> Option<&'static Entry> {
    TABLE
        .iter()
        .find(|entry| !entry.is_implemented && entry.feature.is_used(features))
}
