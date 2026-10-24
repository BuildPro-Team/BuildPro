---
name: ui-ux-consistency-review
description: "Review BuildPro screens or shared UI changes for visual, form, navigation, feedback, responsive and accessibility consistency across developers and clients."
---

# Ui Ux Consistency Review

## Trigger and preconditions

Changed screens/diff, target tasks/viewports and available screenshots; distinguish implemented tokens from proposed design sign-off. Activate for the request described in the metadata above. Inherit [root boundaries](../../../AGENTS.md) and read the relevant [source authority](../../../docs/ai/SOURCE_OF_TRUTH.md).

## Required references

- [Proposed design authority](../../../docs/ui/BUILDPRO_DESIGN_SYSTEM.md)
- [Proposed token metadata](../../../docs/ui/buildpro.tokens.json)
- [Web baseline](../../../web/src/styles/tokens.css)
- [Flutter baseline](../../../mobile/lib/shared/theme/build_pro_theme.dart)
- [Business role context](../../../docs/ROLE_PERMISSION_MATRIX.md)

## Workflow

1. Compare layout, hierarchy, typography/colors/spacing, reusable components, forms/tables and navigation against existing implementation and the proposed UI rules.
2. Check field validation, loading/error/empty/denied/success feedback, keyboard/focus/labels/contrast and responsive/mobile behavior. Desktop and Flutter may differ in layout while preserving meaning.
3. Identify drift, duplicate component patterns, invented branding/data/permissions and inaccessible interactions with actionable file/screen evidence.

## Verification

Inspect representative viewport/keyboard states where tools allow; do not claim visual/device checks from source inspection alone.

## Deliverables

Read-only consistency findings with location, user impact, proposed correction and evidence gaps.

## Safety boundaries

The design system is a proposal until team sign-off. Do not approve tokens/mockups/branding or silently redesign business workflows.
