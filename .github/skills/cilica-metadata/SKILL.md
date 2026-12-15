---
name: cilica-metadata
description: Use when generating or resolving .NET assemblies, types, generics, fields, methods, properties, events, or attributes with Cilica.Core for a compiler.
---

# Cilica: types and metadata

Use this skill for compiler features that create or resolve Cilica metadata. For
method bodies and control flow, also read the `cilica-codegen` skill.

1. Read [metadata reference](references/metadata.md) for APIs, examples, and
   limitations relevant to the task.
2. Check the actual Cilica version used by the target compiler before coding.
   The reference describes upstream commit
   `11a58b7220888b713d32ab0b85d63da00a495718`, not every Cilica release.
3. Keep the `ModuleResolver` alive while accessing metadata and saving modules;
   resolution is lazy. Configure search paths for the target assemblies.
4. Distinguish a generic definition (`TypeDef`) from an instantiated type
   (`TypeSpec`) and a runtime object. Use `GetSpec` for type arguments and
   generate a constructor call separately.
5. Do not invent a public property-creation API: in the reference revision
   `PropertyDef` has an internal constructor. Getter/setter methods alone do
   not produce a CLR property.
6. Validate emitted assemblies with the target runtime, inspect their metadata,
   and add focused compiler tests. Source inspection is not execution evidence.

The examples are based on source inspection; they were not run locally because
the .NET SDK was unavailable. Cilica is experimental and APIs can change.
