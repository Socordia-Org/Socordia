---
name: socordia-language-syntax
description: Use whenever writing, editing or reviewing Socordia source code (.scs), compiler fixtures, tests or language documentation. Ensures generated Socordia code uses the real language syntax, especially class inheritance with ":" instead of "extends".
---

# Socordia language syntax conventions

## Inheritance uses `:`, never `extends` or `implements`
Socordia has neither an `extends` nor an `implements` keyword in type declarations. As in C#, the base class (if any) and all implemented interfaces are listed after `:` separated by commas:

```sc
public class Dog : Mammal
{
}

public class StringBox : BaseBox<string>, IBox<string>
{
}

public class Square : IShape
{
}
```

The first non-interface type in the list is the base class; at most one base class is allowed. Interfaces inherit with `:` the same way (`interface IStringReadable : IReadable<string>`). Never use `extends` or `implements` in `.scs` files, fixtures, tests, examples or docs for type declarations; rewrite existing occurrences to `:`.

## Generics on types
Enums are **never generic** (`enum E<T>` is not part of the language and must not be planned in roadmap/learn docs).
Only classes, structs, interfaces, functions, methods and mixins can declare type parameters; generic unions remain an
open roadmap item.

## Before inventing syntax
Do not guess language syntax. Check in this order:

1. `learn/src/**` for user-facing syntax and examples.
2. `Socordia/src/CompilerCompatibility.Tests/Fixtures/**` for working `.scs` examples.
3. `Socordia/src/Socordia.CodeAnalysis/Parsing/ParsePoints/**` for the actual parser.

If docs, fixtures and parser disagree, fix the parser/fixture/docs together and add or update a fixture under
`Socordia/src/CompilerCompatibility.Tests/Fixtures/Features/` (see the `feature-fixtures` skill).
