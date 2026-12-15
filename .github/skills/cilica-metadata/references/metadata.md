# Cilica metadata reference

Revision: `11a58b7220888b713d32ab0b85d63da00a495718`.
Core namespace: `Cilica.AsmIO`. Package: `Cilica.Core`. The checked-out source
targets `net10.0`; confirm the package and target compiler versions independently.
Examples use C# collection expressions and are source-derived, not runtime-tested.

## Module lifecycle and resolution

```csharp
using Cilica.AsmIO;

using var resolver = new ModuleResolver();
resolver.AddTrustedSearchPaths();
resolver.AddSearchPaths([assemblyDirectory]);

ModuleDef module = resolver.Create("Example");
// Alternatively: resolver.Load(assemblyPath) or resolver.Resolve(assemblyName).
module.Save(outputPath, savePdb: false);
```

- `AddTrustedSearchPaths()` adds directories from the **current runtime**.
  Add the target's assembly paths as appropriate; do not assume the host runtime
  matches the target framework.
- `Create(name, version)` creates an assembly with the required `<Module>` type.
  `Load(path)` loads an existing assembly; `Resolve(name)` searches configured
  directories. Resolutions are cached by assembly name.
- `Import(typeof(...))` imports a runtime type, including a constructed generic
  type. For user-defined types that do not exist as host runtime types, resolve
  the target module and call `FindType(namespace, metadataName)`.
- `FindType` returns null by default; pass `throwIfNotFound: true` when failure
  must be surfaced. `Import` and `Resolve` default to throwing on failure.
- `Save` writes metadata and IL bodies. Strong-name and ReadyToRun inputs require
  deliberate `ModuleWriteOptions`; stripping signatures or native code changes
  the output and must not be a silent fallback. PDB rewriting requires supported
  portable symbols.

Sources: [ModuleResolver](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/ModuleResolver.cs),
[ModuleDef](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/ModuleDef.cs),
[write options](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/ModuleWriteOptions.cs).

## Types, arrays, and generic instances

| API | Purpose |
| --- | --- |
| `TypeDesc` | Common type representation, including primitives and compound types. |
| `TypeDef` | A nominal type definition in a module. |
| `TypeSpec` | A generic type definition with type arguments. |
| `PrimType.String`, `Int32`, `Void`, etc. | Built-in signature types. |
| `type.CreateArray()`, `CreateByref()`, `CreatePointer()` | Single-dimensional array, managed reference, pointer. |
| `new MDArrayType(...)` | Multidimensional array; inspect its constructor for rank and bounds. |
| `TypeSig` | A type plus optional custom modifiers; `TypeDesc` converts implicitly. |

```csharp
var listDefinition = resolver.CoreLib.FindType(
    "System.Collections.Generic", "List`1", throwIfNotFound: true);
TypeSpec listOfString = listDefinition.GetSpec([PrimType.String]);
TypeDesc arrayOfLists = listOfString.CreateArray();
```

In this runtime example, `List<T>` is in `System.Private.CoreLib`; resolve the
appropriate defining module for other types. The backtick suffix is metadata
arity (`Dictionary` with two parameters is `Dictionary` followed by backtick
and `2`). `GetSpec` requires a generic type and the matching argument count.
It does not itself validate generic constraints. It creates a type
representation, not an object. Emit a `newobj` with a constructor on the
specialized type to create an object.

Alternatively, if the closed type is known in the host program:
`resolver.Import(typeof(List<string>))`. Do not use this shortcut for types
that exist only in the target compilation.

To define a generic type:

```csharp
var parameter = new GenericParamType(0, isMethodParam: false, name: "T");
var box = module.CreateType("Example", "Box`1", genericParams: [parameter]);
box.CreateField("Value", parameter);
var boxOfString = box.GetSpec([PrimType.String]);
```

`GenericParamType` distinguishes type parameters (`!0`) and method parameters
(`!!0`) using `isMethodParam`. It exposes variance/special-constraint flags
and `Constraints`; `GenericParamConstraint` carries a `TypeSig` and custom
attributes. `GenericContext` substitutes parameters in types and signatures.
Generic methods use `CreateMethod(..., genericPars: ...)`, then
`method.GetSpec([argument])` for a generic method specialization.

For an instance method of a generic declaring type, Cilica requires its `this`
parameter to use the appropriately specialized open type; a value-type receiver
uses a byref as appropriate. Do not substitute a closed type into a definition
that must remain generic.

Sources: [TypeDef and TypeSpec](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/TypeDef.cs),
[generic parameters](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Types/GenericParamType.cs),
[generic context](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Types/GenericContext.cs),
[type encoding](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/ModuleWriter.Signatures.cs).

## Definitions, members, and signatures

- `module.CreateType(ns, name, attrs, baseType, genericParams)` creates a type.
  `TypeDef.CreateNestedType`, `SetBaseType`, and `Interfaces` support nesting,
  base types, and implemented interfaces. Set CLR flags and base type explicitly
  when the defaults do not match the language construct.
- `type.CreateField(name, typeSig, attributes, ...)` creates a field.
  Default attributes are public. Use `FieldAttributes.Private` explicitly for
  private backing storage.
- `type.CreateMethod(name, returnSig, parameters, attributes, genericPars)`
  creates a method. For an instance method, `parameters` includes `this` first;
  for a static method, omit it and include `MethodAttributes.Static`.
  `ParamDef` carries the signature, name, and parameter attributes.
- `MethodSig(returnType, parameterTypes, isInstance, numGenPars)` describes a
  lookup or property signature. Unlike `CreateMethod`, its parameter list
  **excludes `this`**. `isInstance: null` matches either kind during lookup;
  serialized property signatures need an explicit instance/static value.
- `FindMethod(name, sig)` and `FindField(name)` resolve members. Supply a
  signature when overloads exist. In this revision `TypeSpec.FindMethod`
  searches the definition before mapping the result, so a signature involving
  type parameters may need the unbound form; alternatively inspect the
  specialized `Methods` list and its substituted signatures.
- `type.MethodImpls` records explicit method implementations. Use CLR-compatible
  signatures and method flags; adding an interface name alone does not generate
  its implementations.

Sources: [type members](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/TypeDef.cs),
[method definitions](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/MethodDef.cs),
[method signatures](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/MethodSig.cs).

## Properties and events

An actual CLR property has a property metadata row plus links to its accessor
methods. `type.Properties` is public and the writer emits its entries, but
`PropertyDef`'s constructor is **internal** and there is no public
`CreateProperty` in this revision. Tests can call the constructor because
`Cilica.Tests` is a friend assembly; that does not make it public to a compiler.
Existing `PropertyDef` instances can be inspected or updated through public
members. Creating just `get_X`/`set_X` does not expose a property to reflection
or consumers that require property metadata.

For full property creation, first expose a supported Cilica factory or upgrade
to a version that provides one. For example, a **proposed**, not currently
available, minimal method inside Cilica's `TypeDef` would be:

```csharp
public PropertyDef CreateProperty(
    string name, MethodSig sig, MethodDef? getter = null, MethodDef? setter = null)
{
    var property = new PropertyDef(this, name, sig, getter, setter);
    Properties.Add(property);
    return property;
}
```

Production code should validate ownership, signatures, flags, duplicates, and
indexer parameters. With such a factory, an instance `i32` auto-property could
be emitted as follows; `type` is an existing class `TypeDef`:

```csharp
using System.Reflection;
using Cilica.AsmIO;
using Cilica.CodeGen.Cil;

var field = type.CreateField("_value", PrimType.Int32, FieldAttributes.Private);
var flags = MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName;
var getter = type.CreateMethod("get_Value", PrimType.Int32,
    [new ParamDef(type, "this")], flags);
var setter = type.CreateMethod("set_Value", PrimType.Void,
    [new ParamDef(type, "this"), new ParamDef(PrimType.Int32, "value")], flags);

var getIL = new ILAssembler();
getIL.Emit(ILCode.Ldarg_0);
getIL.Emit(ILCode.Ldfld, field);
getIL.Emit(ILCode.Ret);
getter.ILBody = getIL.Assemble(null);

var setIL = new ILAssembler();
setIL.Emit(ILCode.Ldarg_0);
setIL.Emit(ILCode.Ldarg_1);
setIL.Emit(ILCode.Stfld, field);
setIL.Emit(ILCode.Ret);
setter.ILBody = setIL.Assemble(null);

// Requires the proposed factory above; this call is not in upstream Cilica.
type.CreateProperty("Value",
    new MethodSig(PrimType.Int32, [], isInstance: true), getter, setter);
```

For generic classes or structs, the receiver signature needs additional care.
Do not claim that the proposed factory already exists.

`EventDef` differs: its constructor is public. Add the event to `type.Events`
and provide appropriate add/remove accessors and bodies. As with properties,
the metadata alone does not implement the behavior.

Sources: [PropertyDef](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/PropertyDef.cs),
[EventDef](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/EventDef.cs),
[writer](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/ModuleWriter.cs#L218),
[friend assembly](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AssemblyInfo.cs).

## Attributes and resources

`new CustomAttrib(ctor, fixedArgs, namedArgs)` represents a custom attribute.
Resolve its constructor with the correct signature, and add it to
`entity.GetCustomAttribs(readOnly: false)`. Module/assembly attributes use
`module.GetCustomAttribs(forAssembly: ...)`. Named arguments are
`CustomAttribProp` values with `Name`, `Type`, `IsField`, and `Value`.
The fixed argument count must match the constructor.
`module.CreateEmbeddedResource(name, bytes, overwrite: false)` adds a resource.

Source: [CustomAttrib](https://github.com/hez2010/Cilica/blob/11a58b7220888b713d32ab0b85d63da00a495718/src/Cilica/AsmIO/Entities/CustomAttrib.cs).
