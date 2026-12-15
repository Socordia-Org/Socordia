using System.Text.RegularExpressions;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace Socordia.LSP.Analysis;

// Reads the contract of a type declared in the open documents. Interfaces contribute their methods and inherited
// interfaces; classes contribute their overridable members, so the analyzer can compare a derived type with them.
public static class SourceContracts
{
    public static TypeContract? Resolve(TypeName typeName, CompilationUnit context,
        IReadOnlyList<CompilationUnit>? units = null)
    {
        var ordered = OrderedUnits(context, units);
        return ResolveInternal(typeName, ordered, new HashSet<string>(StringComparer.Ordinal));
    }

    public static string SimpleName(TypeName type) => type switch
    {
        GenericTypeName generic => generic.Name,
        SimpleTypeName simple => simple.Name,
        QualifiedTypeName qualified => SimpleName(qualified.Type),
        _ => type.ToString() ?? string.Empty
    };

    public static IReadOnlyList<TypeName> GenericArguments(TypeName type) => type switch
    {
        GenericTypeName generic => generic.GenericArguments,
        QualifiedTypeName qualified => GenericArguments(qualified.Type),
        _ => []
    };

    public static string? NamespaceOf(TypeName type) => type switch
    {
        QualifiedTypeName qualified when qualified.Namespace.Length > 0 => qualified.Namespace,
        GenericTypeName generic when generic.Namespace.Length > 0 => generic.Namespace,
        _ => null
    };

    private static List<CompilationUnit> OrderedUnits(CompilationUnit context, IReadOnlyList<CompilationUnit>? units)
    {
        var ordered = new List<CompilationUnit> { context };
        if (units is null)
            return ordered;

        foreach (var unit in units)
        {
            if (!ordered.Contains(unit))
                ordered.Add(unit);
        }

        return ordered;
    }

    private static TypeContract? ResolveInternal(TypeName typeName, List<CompilationUnit> units,
        HashSet<string> visiting)
    {
        var simple = SimpleName(typeName);
        var args = GenericArguments(typeName).Select(argument => argument.ToString()).ToList();
        var declaration = FindDeclaration(simple, args.Count, units);
        if (declaration is null)
            return null;

        var key = $"{simple}<{string.Join(",", args)}>";
        if (!visiting.Add(key))
            return null;

        try
        {
            var substitutions = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var index = 0; index < Math.Min(declaration.TypeParameters.Count, args.Count); index++)
                substitutions[declaration.TypeParameters[index]] = args[index];

            var kind = declaration switch
            {
                InterfaceDeclaration => ContractKind.Interface,
                StructDeclaration => ContractKind.Struct,
                _ => ContractKind.Class
            };

            var members = new List<ContractMember>();

            if (kind == ContractKind.Interface)
            {
                foreach (var function in declaration.Children.OfType<FunctionDefinition>())
                {
                    if (IsSpecial(function) || function.HasModifier(Modifier.Static))
                        continue;

                    members.Add(FromFunction(function, substitutions));
                }

                foreach (var inheritedName in declaration.Implementations)
                {
                    var inherited = ResolveInternal(inheritedName, units, visiting);
                    if (inherited is { Kind: ContractKind.Interface })
                        AddMapped(members, inherited, substitutions);
                }

                return new TypeContract(declaration.Name, kind, ContractSignature.Distinct(members));
            }

            // A class used as a base type contributes only the members a derived class can override.
            foreach (var function in MethodsOf(declaration, units))
            {
                if (IsOverridable(function))
                    members.Add(FromFunction(function, substitutions));
            }

            foreach (var baseName in declaration.Implementations)
            {
                var inherited = ResolveInternal(baseName, units, visiting);
                if (inherited is { Kind: ContractKind.Class })
                    AddMapped(members, inherited, substitutions);
            }

            return new TypeContract(declaration.Name, kind, ContractSignature.Distinct(members));
        }
        finally
        {
            visiting.Remove(key);
        }
    }

    private static ClassDeclaration? FindDeclaration(string name, int genericArity, List<CompilationUnit> units)
    {
        foreach (var unit in units)
        {
            foreach (var declaration in unit.Declarations.Children.OfType<ClassDeclaration>())
            {
                if (declaration.Name == name && declaration.TypeParameters.Count == genericArity)
                    return declaration;
            }
        }

        return null;
    }

    private static IEnumerable<FunctionDefinition> MethodsOf(ClassDeclaration declaration,
        List<CompilationUnit> units)
    {
        foreach (var function in declaration.Children.OfType<FunctionDefinition>())
            yield return function;

        foreach (var unit in units)
        {
            foreach (var implementation in unit.Declarations.Children.OfType<ImplementationDeclaration>())
            {
                if (SimpleName(implementation.Target) != declaration.Name)
                    continue;

                foreach (var function in implementation.Members.OfType<FunctionDefinition>())
                    yield return function;
            }
        }
    }

    private static bool IsSpecial(FunctionDefinition function) =>
        function is ConstructorDefinition or DestructorDefinition or FinalizerDefinition;

    private static bool IsOverridable(FunctionDefinition function)
    {
        if (IsSpecial(function) || function.HasModifier(Modifier.Static))
            return false;

        if (function.HasModifier(Modifier.Private))
            return false;

        return function.HasModifier(Modifier.Abstract) || function.HasModifier(Modifier.Virtual)
               || function.HasModifier(Modifier.Override);
    }

    private static ContractMember FromFunction(FunctionDefinition function, Dictionary<string, string> substitutions)
    {
        var parameters = new List<ContractParameter>();
        var index = 0;
        foreach (var parameter in function.Signature.Parameters)
        {
            var name = string.IsNullOrWhiteSpace(parameter.Name) ? $"arg{index}" : parameter.Name;
            parameters.Add(new ContractParameter(name, Substitute(parameter.Type.ToString(), substitutions),
                parameter.IsOut, parameter.IsParams));
            index++;
        }

        var returnType = function.Signature.ReturnType is null or NoTypeName
            ? "none"
            : Substitute(function.Signature.ReturnType.ToString(), substitutions);

        var access = function.HasModifier(Modifier.Private) ? "private"
            : function.HasModifier(Modifier.Protected) ? "protected"
            : function.HasModifier(Modifier.Internal) ? "internal"
            : "public";

        return new ContractMember(function.Signature.Name.Name, parameters, returnType,
            function.HasModifier(Modifier.Abstract),
            function.HasModifier(Modifier.Virtual) || function.HasModifier(Modifier.Override),
            function.HasModifier(Modifier.Static), access);
    }

    private static void AddMapped(List<ContractMember> target, TypeContract source,
        Dictionary<string, string> substitutions)
    {
        if (substitutions.Count == 0)
        {
            target.AddRange(source.Members);
            return;
        }

        foreach (var member in source.Members)
        {
            target.Add(member with
            {
                Parameters = member.Parameters
                    .Select(parameter => parameter with { Type = Substitute(parameter.Type, substitutions) })
                    .ToList(),
                ReturnType = Substitute(member.ReturnType, substitutions)
            });
        }
    }

    private static string Substitute(string type, Dictionary<string, string> substitutions)
    {
        if (substitutions.Count == 0 || string.IsNullOrEmpty(type))
            return type;

        return Regex.Replace(type, @"\b[A-Za-z_][A-Za-z0-9_]*\b",
            match => substitutions.TryGetValue(match.Value, out var replacement) ? replacement : match.Value,
            RegexOptions.CultureInvariant);
    }
}
