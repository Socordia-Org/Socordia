# Socordia.Runtime

The runtime library that Socordia programs reference. It provides the support code the compiled assemblies use at run time.

## Parse a measurement

```sc
let weight: Measurement = Measurement::Parse("11 kg");
print(weight.Value);
print(weight.Symbol);
```

`Measurement` holds a finite `f64` value and a case-sensitive unit symbol. Use a decimal point
regardless of the system culture. The space is optional: `11kg` and `11 kg` mean the same thing.
Parsing does not convert units. With default imports off, import `Socordia.Core.Units` explicitly.

Each unit type publishes its `ParseSymbol`. The compiler registers these symbols before user module
initializers run. A prefix uses its written form (`kW`, not `KiloWatt`); a product uses the same
canonical name as its generated type. Only units actually declared or synthesized are registered.

Invalid input and unknown symbols raise `FormatException`. Registering the same type twice is harmless.
If different types claim a symbol, parsing it raises `AmbiguousMatchException` rather than picking a
unit based on load order.

## More

Socordia is documented at [github.com/Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia).
