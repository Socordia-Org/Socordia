namespace Socordia.CodeAnalysis.Parsing;

// A decimal prefix of the metric system. A unit name that starts with the symbol and continues with a known unit of an
// enabled family names a unit of its own: `kW` is Kilo and `W`.
public readonly record struct UnitPrefix(string Symbol, string Name, double Factor);
