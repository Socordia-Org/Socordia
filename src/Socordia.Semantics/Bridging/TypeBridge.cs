using System.Collections.Immutable;
using Cilica.AsmIO;
using Socordia.CodeAnalysis.AST;
using Socordia.Semantics.Binding;
using Socordia.Semantics.Symbols;
using Socordia.Semantics.Types;

namespace Socordia.Semantics.Bridging;

/// <summary>
/// Translates between the semantic type symbols and the compiler's Cilica type descriptions. The compiler resolves
/// names to Cilica types, the language server binds source text to symbols; this table keeps the conversion in one place.
/// </summary>
public static class TypeBridge
{
    private const string AttributeNamespace = "Socordia.Core.CompilerService";
    private const string ReadonlyPointerNamespace = "Socordia.Base.Values";
    private const string ReadonlyPointerName = "ReadonlyPointer`1";

    // Cilica resolves these C# keyword aliases even though they are not Socordia primitive names.
    private static readonly HashSet<string> PrimitiveAliases = new(StringComparer.Ordinal)
    {
        "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double",
        "char", "string", "object", "void", "decimal", "nint", "nuint", "dynamic"
    };

    private static readonly Dictionary<PrimitiveTypeKind, PrimType> PrimTypes = new()
    {
        [PrimitiveTypeKind.Object] = PrimType.Object,
        [PrimitiveTypeKind.None] = PrimType.Void,
        [PrimitiveTypeKind.Bool] = PrimType.Bool,
        [PrimitiveTypeKind.U8] = PrimType.Byte,
        [PrimitiveTypeKind.U16] = PrimType.UInt16,
        [PrimitiveTypeKind.U32] = PrimType.UInt32,
        [PrimitiveTypeKind.U64] = PrimType.UInt64,
        [PrimitiveTypeKind.I8] = PrimType.SByte,
        [PrimitiveTypeKind.I16] = PrimType.Int16,
        [PrimitiveTypeKind.I32] = PrimType.Int32,
        [PrimitiveTypeKind.I64] = PrimType.Int64,
        [PrimitiveTypeKind.F32] = PrimType.Single,
        [PrimitiveTypeKind.F64] = PrimType.Double,
        [PrimitiveTypeKind.Char] = PrimType.Char,
        [PrimitiveTypeKind.String] = PrimType.String
    };

    private static readonly Dictionary<TypeKind, PrimitiveTypeKind> Kinds = CreateKinds();

    /// <summary>
    /// Maps a Socordia primitive name to its Cilica primitive type. <c>f16</c> and <c>decimal</c> are runtime types
    /// rather than Cilica primitives, so they have no entry here.
    /// </summary>
    /// <param name="name">The Socordia primitive name.</param>
    /// <param name="type">The Cilica primitive type when the name has one.</param>
    public static bool TryGetPrimType(string name, out PrimType type)
    {
        if (PrimitiveTypeNames.TryGetKind(name, out var kind) && PrimTypes.TryGetValue(kind, out type!))
            return true;

        type = null!;
        return false;
    }

    /// <summary>
    /// Maps a Cilica primitive type to its Socordia primitive name. Declared types, specifications and generic
    /// parameters also report <c>TypeKind.Object</c>, so only primitive descriptions may map to a primitive name.
    /// </summary>
    /// <param name="type">The Cilica type description.</param>
    /// <param name="name">The Socordia primitive name when the type is a primitive.</param>
    public static bool TryGetPrimitiveName(TypeDesc type, out string name)
    {
        if (type is PrimType && Kinds.TryGetValue(type.Kind, out var kind) && PrimitiveTypeNames.TryGetName(kind, out name!))
            return true;

        name = "";
        return false;
    }

    /// <summary>
    /// Returns the semantic symbol for a compiler type: a primitive by its Socordia name, a source or library type
    /// by its source name and kind, and a composed type by the form source writes it in.
    /// </summary>
    /// <param name="type">The Cilica type description.</param>
    public static TypeSymbol ToSymbol(TypeDesc type)
    {
        if (TryGetPrimitiveName(type, out var primitive))
            return new TypeSymbol(primitive, TypeSymbolKind.Primitive);

        switch (type)
        {
            case ByrefType byref:
                return ToSymbol(byref.ElemType);
            case ArrayType array:
                return new TypeSymbol($"mut {ToSymbol(array.ElemType).Display}[]");
            case MDArrayType array:
                return new TypeSymbol($"{ToSymbol(array.ElemType).Display}[{new string(',', array.Rank - 1)}]");
            case TypeSpec spec when ConversionRules.IsImmutableArray(spec, out var immutableElement):
                return new TypeSymbol($"{ToSymbol(immutableElement).Display}[]");
            case PointerType pointer:
                return new TypeSymbol($"{ToSymbol(pointer.ElemType).Display}*", TypeSymbolKind.Pointer);
            case GenericParamType parameter:
                return new TypeSymbol(parameter.Name);
            case TypeSpec { Definition: { } definition } spec:
            {
                var arguments = spec.GenericParams.Select(ToSymbol).ToList();
                var display = $"{NameOf(definition)}<{string.Join(", ", arguments.Select(argument => argument.Display))}>";
                return SymbolFor(display, definition, arguments);
            }
            case TypeDef definition:
                return IsAnonymousUnion(definition) ? DisjunctionSymbol(definition) : SymbolFor(NameOf(definition), definition);
        }

        return new TypeSymbol(type.Name, TypeSymbolKind.Unknown, type.Namespace);
    }

    /// <summary>
    /// Resolves the compiler type a semantic symbol stands for. Names are looked up in the module's own
    /// declarations before the references, so a source type wins over a library type of the same name.
    /// </summary>
    /// <param name="symbol">The semantic type symbol.</param>
    /// <param name="module">The module to resolve the type in.</param>
    /// <param name="type">The resolved compiler type when the lookup succeeds.</param>
    public static bool TryGetType(TypeSymbol symbol, ModuleDef module, out TypeDesc? type) =>
        TryGetType(symbol, module, null, out type);

    /// <summary>
    /// Resolves the compiler type a semantic symbol stands for, with the generic parameters of the enclosing
    /// declaration available for matching.
    /// </summary>
    /// <param name="symbol">The semantic type symbol.</param>
    /// <param name="module">The module to resolve the type in.</param>
    /// <param name="genericParams">The generic parameters in scope, when there are any.</param>
    /// <param name="type">The resolved compiler type when the lookup succeeds.</param>
    public static bool TryGetType(TypeSymbol symbol, ModuleDef module, IReadOnlyList<GenericParamType>? genericParams,
        out TypeDesc? type)
    {
        type = null;
        var display = symbol.Display.Trim();
        if (display.Length == 0)
            return false;

        if (DisjunctionTypeNames.TryParse(display, out var parsedMembers))
        {
            var members = symbol.Members.Count == parsedMembers.Count
                ? symbol.Members
                : parsedMembers.Select(name => new TypeSymbol(name)).ToList();
            return TryGetDisjunction(members, module, genericParams, out type);
        }

        if (display[^1] == '*')
        {
            if (!TryGetType(new TypeSymbol(display[..^1].Trim()), module, genericParams, out var element) || element is null)
                return false;

            type = element.CreatePointer();
            return true;
        }

        var isMutableArray = display.StartsWith("mut ", StringComparison.Ordinal);
        var arrayDisplay = isMutableArray ? display["mut ".Length..].TrimStart() : display;

        if (TrySplitArraySuffix(arrayDisplay, out var elementDisplay, out var rank))
        {
            if (!TryGetType(new TypeSymbol(elementDisplay), module, genericParams, out var element) || element is null)
                return false;

            if (rank == 1)
            {
                if (isMutableArray)
                {
                    type = element.CreateArray();
                    return true;
                }

                type = ConversionRules.ImmutableArrayOf(element, module);
                return type is not null;
            }

            if (isMutableArray)
                return false;

            type = new MDArrayType(element, rank, [], [], []);
            return true;
        }

        var arguments = new List<TypeSymbol>();
        var baseDisplay = display;

        if (symbol.TypeArguments.Count > 0)
        {
            arguments.AddRange(symbol.TypeArguments);
            var open = baseDisplay.IndexOf('<');
            if (open >= 0)
                baseDisplay = baseDisplay[..open].Trim();
        }
        else if (NameText.TryGetTypeArguments(baseDisplay, out var parsedArguments))
        {
            baseDisplay = NameText.WithoutTypeArguments(baseDisplay).Trim();
            if (parsedArguments.Any(argument => argument.Length == 0))
                return false;

            arguments.AddRange(parsedArguments.Select(argument => new TypeSymbol(argument)));
        }

        if (baseDisplay.StartsWith("unit ", StringComparison.Ordinal))
            baseDisplay = baseDisplay["unit ".Length..].Trim();

        if (baseDisplay.Length == 0)
            return false;

        if (TryGetPrimType(baseDisplay, out var primitive))
        {
            if (arguments.Count > 0)
                return false;

            type = primitive;
            return true;
        }

        if (arguments.Count == 0 && TryGetRuntimePrimitive(baseDisplay, module.Resolver, out var runtime))
        {
            type = runtime;
            return true;
        }

        if (arguments.Count == 0 && genericParams is not null)
        {
            var simpleName = TypeNameSyntax.LastSegment(baseDisplay);
            foreach (var parameter in genericParams)
            {
                if (parameter.Name == baseDisplay || parameter.Name == simpleName)
                {
                    type = parameter;
                    return true;
                }
            }
        }

        if (PrimitiveAliases.Contains(baseDisplay))
            return false;

        if (symbol.ClrType is { } clrType)
            return TryGetImportedType(clrType, module, arguments, genericParams, out type);

        var definition = FindSourceType(symbol, module, baseDisplay, arguments.Count);
        if (definition is null)
        {
            var referenced = FindReferencedType(module, symbol.Namespace, baseDisplay, arguments.Count);
            return referenced is not null
                && TryApplyArguments(referenced, arguments, module, genericParams, out type);
        }

        return TryApplyArguments(definition, arguments, module, genericParams, out type);
    }

    private static bool TryGetDisjunction(IReadOnlyList<TypeSymbol> members, ModuleDef module,
        IReadOnlyList<GenericParamType>? genericParams, out TypeDesc? type)
    {
        type = null;
        var memberNames = new List<string>(members.Count);
        foreach (var member in members)
        {
            if (!TryGetType(member, module, genericParams, out var memberType) || memberType is null)
                return false;

            memberNames.Add(memberType.Name);
        }

        var name = DisjunctionTypeNames.AnonymousName(memberNames);
        type = module.FindType(DisjunctionTypeNames.AnonymousNamespace, name, includeExports: false,
            throwIfNotFound: false);
        return type is not null;
    }

    private static bool TrySplitArraySuffix(string display, out string element, out int rank)
    {
        element = "";
        rank = 0;

        if (display[^1] != ']')
            return false;

        var open = display.LastIndexOf('[');
        if (open <= 0)
            return false;

        var content = display[(open + 1)..^1];
        if (content.Any(character => character != ','))
            return false;

        element = display[..open].Trim();
        rank = content.Length + 1;
        return element.Length > 0;
    }

    private static bool TryGetRuntimePrimitive(string name, ModuleResolver resolver, out TypeDesc? type)
    {
        type = null;

        if (!PrimitiveTypeNames.TryGetKind(name, out var kind)
            || kind is not (PrimitiveTypeKind.F16 or PrimitiveTypeKind.Decimal)
            || !PrimitiveTypeNames.TryGetClrType(name, out var clrType)
            || clrType.FullName is not { } fullName)
        {
            return false;
        }

        type = resolver.FindType(fullName);
        return type is not null;
    }

    private static bool TryGetImportedType(Type clrType, ModuleDef module, IReadOnlyList<TypeSymbol> arguments,
        IReadOnlyList<GenericParamType>? genericParams, out TypeDesc? type)
    {
        TypeDesc? imported;
        try
        {
            imported = module.Resolver.Import(clrType);
        }
        catch (Exception)
        {
            type = null;
            return false;
        }

        if (imported is null)
        {
            type = null;
            return false;
        }

        if (imported is TypeSpec || imported is not TypeDef definition)
        {
            type = imported;
            return true;
        }

        return TryApplyArguments(definition, arguments, module, genericParams, out type);
    }

    private static bool TryApplyArguments(TypeDesc type, IReadOnlyList<TypeSymbol> arguments, ModuleDef module,
        IReadOnlyList<GenericParamType>? genericParams, out TypeDesc? result)
    {
        result = null;
        if (arguments.Count == 0)
        {
            result = type;
            return true;
        }

        if (type is not TypeDef definition || definition.GenericParams.Length != arguments.Count)
            return false;

        var converted = new List<TypeDesc>(arguments.Count);
        foreach (var argument in arguments)
        {
            if (!TryGetType(argument, module, genericParams, out var argumentType) || argumentType is null)
                return false;

            converted.Add(argumentType);
        }

        result = definition.GetSpec(ImmutableArray.CreateRange(converted));
        return true;
    }

    private static TypeDef? FindSourceType(TypeSymbol symbol, ModuleDef module, string display, int argumentCount)
    {
        var (name, prefix) = NameText.SplitLastSegment(display);
        var simple = TypeNameSyntax.StripArity(name);
        if (simple.Length == 0)
            return null;

        var candidates = CandidatesFor(name, simple, argumentCount);

        foreach (var candidate in candidates)
        {
            if (prefix is not null && FindNestedType(module, symbol.Namespace, prefix, candidate) is { } nested)
                return nested;

            var lookupNamespace = symbol.Namespace ?? prefix;
            if (!string.IsNullOrEmpty(lookupNamespace) && module.FindType(lookupNamespace, candidate) is { } local)
                return local;

            if (symbol.Namespace is null && prefix is null
                && TypeLookup.FindSimple(module, module.ModName, null, candidate, []) is { } inModule)
            {
                return inModule;
            }
        }

        if (argumentCount == 0 && module.TypeDefs.FirstOrDefault(candidateType =>
                (symbol.Namespace is null || candidateType.Namespace == symbol.Namespace)
                && TypeNameSyntax.StripArity(candidateType.Name) == simple)
            is { } generic)
        {
            return generic;
        }

        return null;
    }

    private static TypeDef? FindNestedType(ModuleDef module, string? @namespace, string prefix, string name)
    {
        var path = prefix.Split('.');
        if (path.Length == 0)
            return null;

        var lookupNamespace = @namespace ?? module.ModName;
        var declaring = module.FindType(lookupNamespace, path[0]) ?? module.FindType("", path[0]);
        if (declaring is null)
            return null;

        foreach (var segment in path.Skip(1))
        {
            declaring = declaring.FindNestedType(segment);
            if (declaring is null)
                return null;
        }

        return declaring.FindNestedType(name);
    }

    private static TypeDesc? FindReferencedType(ModuleDef module, string? @namespace, string display,
        int argumentCount)
    {
        var (name, prefix) = NameText.SplitLastSegment(display);
        var simple = TypeNameSyntax.StripArity(name);
        if (simple.Length == 0)
            return null;

        var container = prefix is null ? @namespace : NameText.Qualify(@namespace, prefix);
        var candidates = CandidatesFor(name, simple, argumentCount);

        foreach (var candidate in candidates)
        {
            var found = string.IsNullOrEmpty(container)
                ? module.Resolver.FindType(candidate)
                : TypeLookup.FindInReferences(module, [container], candidate);
            if (found is not null)
                return found;
        }

        if (argumentCount == 0)
        {
            for (var arity = 1; arity <= 8; arity++)
            {
                var genericName = $"{simple}`{arity}";
                var generic = string.IsNullOrEmpty(container)
                    ? module.Resolver.FindType(genericName)
                    : TypeLookup.FindInReferences(module, [container], genericName);
                if (generic is not null)
                    return generic;
            }
        }

        return null;
    }

    // The names a written type reference can stand for, most specific first: the arity the reference carries, then
    // the written name itself.
    private static List<string> CandidatesFor(string name, string simple, int argumentCount)
    {
        var candidates = new List<string>();
        if (argumentCount > 0)
            candidates.Add($"{simple}`{argumentCount}");
        if (!candidates.Contains(name))
            candidates.Add(name);
        return candidates;
    }

    private static TypeSymbol SymbolFor(string display, TypeDef definition, IReadOnlyList<TypeSymbol>? arguments = null) =>
        new(display, KindOf(definition), definition.Namespace, definition.Module?.AsmName?.Name, arguments);

    private static bool IsAnonymousUnion(TypeDef definition) =>
        definition.Namespace == DisjunctionTypeNames.AnonymousNamespace
        && DisjunctionTypeNames.IsAnonymousName(definition.Name);

    private static TypeSymbol DisjunctionSymbol(TypeDef definition)
    {
        var members = new List<TypeSymbol>();
        foreach (var method in definition.Methods)
        {
            if (!method.IsConstructor || method.ParamSig.Count != 2)
                continue;

            var member = ToSymbol(method.ParamSig[1].Type);
            if (members.All(existing => existing.Display != member.Display))
                members.Add(member);
        }

        members.Sort((left, right) => string.CompareOrdinal(left.Display, right.Display));

        if (members.Count == 0)
        {
            var encoded = definition.Name[DisjunctionTypeNames.AnonymousPrefix.Length..];
            members.AddRange(encoded.Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(name => new TypeSymbol(name)));
        }

        var display = string.Join(" | ", members.Select(member =>
            member.Kind == TypeSymbolKind.Disjunction || member.Members.Count > 0
                ? $"({member.Display})"
                : member.Display));
        return new TypeSymbol(display, TypeSymbolKind.Disjunction, definition.Namespace,
            definition.Module?.AsmName?.Name, members: members);
    }

    private static string NameOf(TypeDef definition)
    {
        var name = TypeNameSyntax.StripArity(definition.Name);
        return definition.IsNested && definition.DeclaringType is { } declaring
            ? $"{NameOf(declaring)}.{name}"
            : name;
    }

    private static TypeSymbolKind KindOf(TypeDef definition)
    {
        var attributes = definition.GetCustomAttribs(false);

        if (attributes.Any(attribute => attribute.Type is { Namespace: AttributeNamespace, Name: "MeasureAttribute" }))
            return TypeSymbolKind.Unit;

        if (attributes.Any(attribute => attribute.Type is { Namespace: AttributeNamespace, Name: "MixinAttribute" }))
            return TypeSymbolKind.Mixin;

        if (attributes.Any(attribute => attribute.Type is { Name: "UnionAttribute" }))
            return TypeSymbolKind.Union;

        if (definition.IsEnum)
            return TypeSymbolKind.Enum;

        if (definition.IsInterface)
            return TypeSymbolKind.Interface;

        if (definition.IsValueType && definition.Namespace == ReadonlyPointerNamespace && definition.Name.StartsWith(ReadonlyPointerName, StringComparison.Ordinal))
            return TypeSymbolKind.ReadonlyPointer;

        return definition.IsValueType ? TypeSymbolKind.Struct : TypeSymbolKind.Class;
    }

    private static Dictionary<TypeKind, PrimitiveTypeKind> CreateKinds()
    {
        var kinds = new Dictionary<TypeKind, PrimitiveTypeKind>();

        foreach (var (kind, type) in PrimTypes)
            kinds[type.Kind] = kind;

        return kinds;
    }
}
