# Semantic model

`Socordia.Semantics` holds the language rules that both the compiler and the language server need: names, types,
members, overloads and how a written type or call resolves. The compiler keeps lowering and Cilica type descriptions;
the language server keeps editor state. The shared layer answers the language questions.

## Where the code lives

- `src/Socordia.Semantics/SemanticCompilation.cs`: builds the model over a snapshot of documents and referenced
  assemblies. One compilation is shared by every query for the same snapshot.
- `src/Socordia.Semantics/SemanticModel.cs`: the query surface (`GetSymbolInfo`, `ResolveName`, `GetTypeInfo`,
  `GetMembers`, `GetOverloads`, `GetMixins`, `GetUnits`, `Diagnostics` and the completion helpers).
- `src/Socordia.Semantics/Symbols/` and `Types/`: immutable symbol and type shapes (`Symbol`, `TypeSymbol`,
  `MemberResult`, `OverloadResult`, `BindingResult`) plus `PrimitiveTypeNames`, `DisjunctionTypeNames` and
  `DisjunctionTypeRules` (anonymous-union detection and recursive member acceptance).
- `src/Socordia.Semantics/Binding/`: resolution rules usable without a full semantic model: `TypeNameSyntax`,
  `TypeLookup`, `TypeNameBinder`/`TypeNameBinderContext`, `TypeParameterDefaults`, `UnitTypes`, `ArgumentBinder`,
  `ParameterRules`, `ArgumentTypeRules`, `OverloadPicker`, `NameText`, `ScopeBuilder`, `ExpressionBinder`,
  `TypeResolver`, `TypeMembers`, `ReceiverAccess`, `TypeHierarchy`, `ConversionRules` and `GenericInference`.
- `src/Socordia.Semantics/Library/`: reflected library data and the language's `print`/`println` aliases.
- `src/Socordia.Semantics/Bridging/TypeBridge.cs`: translation between semantic `TypeSymbol`s and Cilica
  `TypeDesc`/`TypeDef`s.

## Compiler boundary

`SocordiaC` works with Cilica `TypeDesc`, `TypeDef` and `MethodDesc` while lowering to IR. It therefore uses the
shared rules through adapters instead of the editor model:

- `TypeDeducer` maps primitive names through `PrimitiveTypeNames`/`TypeBridge`.
- `Utils.GetTypeFromNode` delegates to the shared `TypeNameBinder` through `CompilerTypeNameContext`, which supplies
  only compiler-specific hooks (scope aliases, generic parameters, units, tags, disjunction creation and generic
  constraint checks).
- `ParameterRules` supplies the shared parameter shape of a Cilica method: required and optional parameters, `params`
  arrays, parameter names, defaults and argument-count acceptance. `Utils.Values` forwards its parameter and default
  lookups to it, and `NamedArgumentBinder` adapts the resulting shapes to `ArgumentBinder`. `CallExpressionListener`
  uses `OverloadPicker.PickExactFirst` and `TypeLookup` for overload selection and print alias targets.
- `ArgumentTypeRules` maps bound source arguments to target parameter types, including `params` elements, single
  `params` array normal form, by-reference parameters and extension receivers, and checks assignability and exact
  overload matches. `Utils.NamedArguments` and `CallExpressionListener` adapt Cilica methods and IR values to it.
- `TypeHierarchy` resolves inherited instance methods and fields along the base class and interface chain. `Utils`
  forwards `InstanceMethods`, `FindFieldInHierarchy` and `InstanceFieldsOf` to it, so member lookup in codegen uses the
  shared hierarchy rule.
- `ImplicitTypeCastTable` forwards conversion and assignability questions to `ConversionRules`, including numeric
  widening/promotion, boxing, variance and disjunction targets.
- `DisjunctionTypes.IsUnion`/`Accepts` forward to `DisjunctionTypeRules`; union creation, wrapping and IR emission
  remain in the compiler, and `ConversionRules` uses the same acceptance rule.
- `ExtensionMethods`, `CallExpressionListener.TryUnify` and `Utils.Values.InferFromConstructor` use
  `GenericInference` for receiver/operand specialization, method type-argument unification and constructor inference.
- `EmitPrefixedUnitConversionsStage` and the unit stages use the shared unit and type lookup rules.

New factual resolution rules (name normalization, lookup precedence, argument matching, overload choice, primitive
names) belong in `Socordia.Semantics`. Lowering, IR construction and Cilica-specific specialization stay in
`SocordiaC`.

## Language server boundary

`WorkspaceSemanticModel` implements the LSP adapter. It caches a `SemanticCompilation` per project or loose-file
scope for the current workspace version. Projects reuse the reflected library data, but a lookup sees only the core
libraries and the assemblies included in its own reference set.

Bound type symbols compare their declaration or CLR definition and type arguments, not their display spelling.
`GetTypeInfo` separates the expression type from its destination type when it recognizes an implicit conversion,
for example from `i32` to the `i64` expected by a variable, return statement or resolved call. Unknown or unsupported
conversions do not overwrite the expression type.

Handlers call `workspace.Semantics.ModelFor(...)` with the current syntax node and offset. Call binding retains
candidates for signature help, but selects no symbol for incomplete, inapplicable or ambiguous calls. The strict
selection path shares the compiler's parameter binding and exact-match preference. The editor does not guess
when candidates still tie; the compiler continues to use its existing lowering-specific selection behavior.

Module queries expose explicit declarations and import spans. The language server uses them for import links;
renaming a file does not rename a module. Type queries narrow stable bindings in positive `is` branches and typed
`match` arms. They keep the declared type where narrowing cannot be justified, including after a possible write.
The flow model is lexical; it does not perform general control-flow or definite-assignment analysis.

## Adding a query

1. Put the language rule in `Socordia.Semantics` (or an existing binding helper) and keep it independent of LSP
   protocol types.
2. Expose it on `SemanticModel` (and the relevant interface if analyzers need it), taking AST nodes, spans or plain
   names and returning semantic symbols/results.
3. Keep the LSP handler thin: resolve the node/position, call the model and map symbols to protocol objects.
4. If the compiler needs the same rule, add an adapter in `SocordiaC` over the shared helper rather than duplicating
   it.
5. Cover both a normal case and an incomplete/malformed case in the semantic-model tests.

## Error handling and performance

Queries never throw on broken source and never trigger a compiler run per keystroke. A compilation is built only
when the workspace snapshot actually changes; repeated queries on the same snapshot reuse it, including parallel
queries. Keep hot lookups free of full document reparsing and keep result construction lazy where possible.
