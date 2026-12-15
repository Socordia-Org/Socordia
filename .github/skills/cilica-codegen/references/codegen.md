# Cilica IR and IL reference

Revision: `11a58b7220888b713d32ab0b85d63da00a495718`.
Relevant namespaces: `Cilica.AsmIO`, `Cilica.IR`, `Cilica.IR.Utils`,
`Cilica.CodeGen.Cil`, and `Cilica.Frontend`. The upstream project targets
`net10.0`. Examples below are source-derived and have not been runtime-tested.

## Representation and lifecycle

| Entity | Use |
| --- | --- |
| `MethodDef` | Metadata declaration, parameters, flags, and body. |
| `MethodDef.Body` / `Cilica.IR.MethodBody` | IR graph consisting of basic blocks, arguments, locals, and instructions. |
| `MethodDef.ILBody` / `ILMethodBody` | Emitted IL instructions, locals, exception clauses, and stack metadata. |
| `IRBuilder` | Insert IR operations into a block. |
| `ILAssembler` | Build a raw CIL instruction sequence. |
| `ILImporter.ParseCode(method)` | Import an existing IL body into IR. |
| `ILGenerator.GenerateCode(body)` | Generate IL from IR; assign it to `method.ILBody`. |

Saving a module emits IL, not an unconverted `MethodDef.Body`. After modifying
IR, generate and assign the IL body before saving. Keep the resolver alive.
For raw IL, assign `assembler.Assemble(...)` to `method.ILBody`.

Sources: [API walkthrough](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/docs/api-walkthrough.md),
[MethodDef](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/MethodDef.cs),
[ILMethodBody](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/ILMethodBody.cs).

## Complete static method example: IR

The example assumes `resolver` has target assembly search paths configured and
is kept alive until after `Save`. It emits a library method `Example.Math.Add`.

```csharp
using System.Reflection;
using Cilica.AsmIO;
using Cilica.CodeGen.Cil;
using Cilica.IR.Utils;
using MethodBody = Cilica.IR.MethodBody;

var module = resolver.Create("Example");
var owner = module.CreateType("Example", "Math");
var add = owner.CreateMethod(
    "Add",
    PrimType.Int32,
    [new ParamDef(PrimType.Int32, "left"), new ParamDef(PrimType.Int32, "right")],
    MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig);

add.Body = new MethodBody(add);
var builder = new IRBuilder(add.Body.CreateBlock());
var sum = builder.CreateAdd(add.Body.Args[0], add.Body.Args[1]);
builder.CreateReturn(sum);

IRVerifier.Verify(add.Body);
add.ILBody = ILGenerator.GenerateCode(add.Body);
module.Save("Example.dll", savePdb: false);
```

`MethodBody.Args` follows `MethodDef.Params`. Instance methods include the
receiver as argument zero; static methods do not. `CreateMethod` requires
`ParamDef` entries for the receiver and arguments, whereas `MethodSig` lookup
signatures omit the receiver. A value-type receiver generally needs a byref.

Sources: [IRBuilder](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/IR/Utils/IRBuilder.cs),
[MethodBody](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/IR/MethodBody.cs),
[IRVerifier](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/IR/Utils/IRVerifier.cs).

## Types, values, fields, calls

- Resolve a `TypeDef` and call `GetSpec([PrimType.String])` for `List<string>`.
  This builds a type, not a runtime object.
- For a constructor, resolve it on the **specialized** type:
  `listType.FindMethod(".ctor", new MethodSig(PrimType.Void, [], isInstance: true))`,
  then `builder.CreateNewObj(ctor)`. It emits a `newobj` IR instruction.
- `CreateCall(method, args)` emits a direct call; `CreateCallVirt` emits a
  virtual call. For instance calls include the receiver as the first IR
  argument; for `CreateNewObj` do not supply a receiver.
- Values include `ConstInt.CreateI`, `ConstFloat.CreateS`/`CreateD`,
  `ConstString.Create`, and `ConstNull.Create`. `CreateDefaultOf` handles a
  default value; `CreateConvert`, `CreateBox`, `CreateUnboxObj`,
  `CreateUnboxRef`, `CreateCastClass`, and `CreateAsInstance` are distinct
  operations. Select the operation that matches language semantics.
- `CreateFieldLoad(field, obj)`, `CreateFieldStore(field, obj, value)`, and
  `CreateFieldAddr(field, obj)` use an object for instance fields and `null`
  for static fields. Struct values and managed references have different
  behavior; inspect the `CreateFieldLoad` implementation before mutating structs.
- `CreateNewArray(elementType, length)`, `CreateArrayLen`, `CreateArrayLoad`,
  `CreateArrayStore`, and `CreateArrayAddr` cover vector-array operations.
  `inBounds: true` is a semantic assertion, not a way to silence checks.
- `CreateVar`, `CreateLoad`, `CreateStore`, and `CreatePtrOffset` operate on
  locals or addresses. Match the address and element types.
- `CreateAdd`, `CreateSub`, `CreateMul`, floating-point variants, comparisons,
  and `CreateBin` may constant-fold and return a general `Value`, not
  necessarily a newly inserted instruction.

Sources: [builder helpers](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/IR/Utils/IRBuilder.cs),
[new object semantics](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/IR/Instructions/MethodInsts.cs#L93),
[generic constructor test](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/tests/Cilica.Tests/IR/ParserTests.cs#L267).

## Control flow and mutation

- `body.CreateBlock()` adds an IR block; the first is the entry block.
  Use `builder.SetBranch(target)` or `SetBranch(condition, thenBlock, elseBlock)`
  and terminate reachable blocks with the appropriate branch, return, or throw.
- `CreatePhi` inserts a phi. Its incoming values must match predecessor edges.
  When modifying a connected CFG, use `BasicBlock.ReplaceTerminator` and
  `RedirectEdge`, supplying incoming phi values where required.
- `ForkIf` can build a simple conditional. Loops, exception handlers, and phi
  edges need explicit correct control-flow construction; do not treat exceptions
  as ordinary branches.
- `IRBuilder(block)` inserts before an existing terminator by default.
  `SetPosition` and `InsertionDir` control insertion; do not insert instructions
  after a terminator.
- When rewriting, use the instruction and CFG mutation APIs so use chains,
  block edges, and analysis invalidation stay consistent. `ReplaceWith` rewrites
  uses and removes the old instruction.
- `IRVerifier.Verify(body)` checks IR invariants; it is not a substitute for
  running the emitted result on the target runtime.

Sources: [BasicBlock](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/IR/BasicBlock.cs),
[IRBuilder](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/IR/Utils/IRBuilder.cs),
[walkthrough](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/docs/api-walkthrough.md).

## Raw IL alternative

Use when the existing compiler emits CIL directly:

```csharp
using Cilica.AsmIO;
using Cilica.CodeGen.Cil;

var il = new ILAssembler();
il.Emit(ILCode.Ldc_I4_1);
il.Emit(ILCode.Ret);
method.ILBody = il.Assemble(null);
```

This body is for a static, parameterless method returning `i32`. For
`new List<string>()`, emit `ILCode.Newobj` with the constructor resolved from
the specialized `TypeSpec`. `Emit` updates stack depth; valid IL still requires
correct operand types, stack balance, branches, exception regions, and method
signature. For labels, locals, and exception regions inspect `ILAssembler`
and the upstream tests rather than inventing APIs.

Sources: [ILAssembler](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/CodeGen/Cil/ILAssembler.cs),
[IL opcodes](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/IL/ILOpcodes.cs),
[writer tests](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/tests/Cilica.Tests/AsmIO/ModuleWriterTests.cs).
