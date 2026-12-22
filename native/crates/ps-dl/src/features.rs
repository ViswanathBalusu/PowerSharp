//! What a display list uses (spec 26 FR-NAT-079).

use crate::commands::Opcode;
use crate::model::{BlendMode, CompositeOperator, EffectKind, MaskKind, PaintKind};

/// The opcodes, paint kinds, blend modes, composite operators, mask kinds and layer effects of a display list, as sets of
/// the numeric values of the format. A table entry counts even when no command reaches it.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub struct FeatureSet {
    opcodes: u32,
    paints: u32,
    blends: u32,
    operators: u32,
    masks: u32,
    effects: u32,
}

const fn bit(value: u8) -> u32 {
    match 1_u32.checked_shl(value as u32) {
        Some(bit) => bit,
        None => 0,
    }
}

impl FeatureSet {
    pub(crate) const EMPTY: Self = Self {
        opcodes: 0,
        paints: 0,
        blends: 0,
        operators: 0,
        masks: 0,
        effects: 0,
    };

    pub(crate) const fn add_opcode(&mut self, opcode: Opcode) {
        self.opcodes |= bit(opcode.value());
    }

    pub(crate) const fn add_paint(&mut self, kind: PaintKind) {
        self.paints |= bit(kind.value());
    }

    pub(crate) const fn add_blend(&mut self, blend: BlendMode) {
        self.blends |= bit(blend.value());
    }

    pub(crate) const fn add_operator(&mut self, operator: CompositeOperator) {
        self.operators |= bit(operator.value());
    }

    pub(crate) const fn add_mask(&mut self, kind: MaskKind) {
        self.masks |= bit(kind.value());
    }

    pub(crate) const fn add_effect(&mut self, kind: EffectKind) {
        self.effects |= bit(kind.value());
    }

    /// Whether a command of the list has the opcode.
    #[must_use]
    pub const fn has_opcode(&self, opcode: Opcode) -> bool {
        self.opcodes & bit(opcode.value()) != 0
    }

    /// Whether the list has a paint of the kind.
    #[must_use]
    pub const fn has_paint(&self, kind: PaintKind) -> bool {
        self.paints & bit(kind.value()) != 0
    }

    /// Whether a layer or a fill overlay uses the blend mode.
    #[must_use]
    pub const fn has_blend(&self, blend: BlendMode) -> bool {
        self.blends & bit(blend.value()) != 0
    }

    /// Whether a layer uses the composite operator.
    #[must_use]
    pub const fn has_operator(&self, operator: CompositeOperator) -> bool {
        self.operators & bit(operator.value()) != 0
    }

    /// Whether a layer uses an operator other than `SourceOver`.
    #[must_use]
    pub const fn has_other_operators(&self) -> bool {
        self.operators & !bit(CompositeOperator::SourceOver.value()) != 0
    }

    /// Whether the list has a soft mask of the kind.
    #[must_use]
    pub const fn has_mask(&self, kind: MaskKind) -> bool {
        self.masks & bit(kind.value()) != 0
    }

    /// Whether a layer has an effect of the kind.
    #[must_use]
    pub const fn has_effect(&self, kind: EffectKind) -> bool {
        self.effects & bit(kind.value()) != 0
    }
}
