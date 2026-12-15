---
name: cilica-codegen
description: Use when generating or transforming method bodies, instructions, control flow, IL, or Cilica IR for .NET compiler features.
---

# Cilica: IR and IL generation

Use this skill for method bodies, calls, control flow, instructions, and
assembly emission. For type definitions and signatures, also read the
`cilica-metadata` skill.

1. Read [code generation reference](references/codegen.md) and check the
   compiler's actual Cilica version before using its APIs. The reference targets
   upstream commit `11a58b7220888b713d32ab0b85d63da00a495718`.
2. Choose either raw CIL (`ILAssembler`) or Cilica's SSA-style IR (`IRBuilder`)
   according to the existing compiler pipeline; do not mix the two accidentally.
3. Emit correct method flags, parameter and return types, receiver, branch
   terminators, and constructor calls. Generate `MethodDef.ILBody` before saving.
4. Preserve semantic behavior, including exceptions, value/reference types,
   and initialization. Do not mark accesses in-bounds without proof.
5. Verify the IR, emit an assembly, inspect its metadata/IL, and run focused
   target-runtime tests. Source-derived examples are not proof of execution.

The examples have not been run locally because the .NET SDK was unavailable.
Cilica is experimental; its API and behavior may differ across revisions.
