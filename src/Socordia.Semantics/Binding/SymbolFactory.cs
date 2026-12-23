using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.Statements;
using Socordia.CodeAnalysis.AST.TypeNames;
using Socordia.LSP.Core;
using Socordia.Semantics.Symbols;

namespace Socordia.Semantics.Binding;

// Reads source declarations and reflected members into the symbol model. The resolver is optional: without it a
// declared type is just its written name, with it the name is classified against the documents and the libraries.
internal static class SymbolFactory
{
    public static Symbol FromDeclaration(AstNode declaration, CompilationUnit? unit, TypeResolver? resolver = null,
        TypeSymbol? containingType = null, bool containingTypeIsStatic = false)
    {
        switch (declaration)
        {
            case FunctionDefinition function:
            {
                var isConstructor = function is ConstructorDefinition;
                var isMember = containingType is not null;
                var kind = isConstructor ? SymbolKind.Constructor
                    : isMember ? SymbolKind.Method : SymbolKind.Function;
                var name = function.Signature.Name.Name;

                return new Symbol(name, kind, function, unit,
                    TypeOf(function.Signature.ReturnType, resolver, unit), containingType,
                    function.HasModifier(Modifier.Static) || containingTypeIsStatic,
                    function.HasModifier(Modifier.Private),
                    AstShapes.MixinOf(function),
                    parameters: ParametersOf(function.Signature, resolver, unit));
            }
            case VariableStatement variable:
            {
                var isField = variable.Parent is ClassDeclaration or StructDeclaration or ImplementationDeclaration;
                var type = TypeOf(variable.Type, resolver, unit);
                return new Symbol(variable.Name, isField ? SymbolKind.Field : SymbolKind.Local, variable, unit, type,
                    containingType,
                    variable.HasModifier(Modifier.Static) || containingTypeIsStatic,
                    variable.HasModifier(Modifier.Private),
                    AstShapes.MixinOf(variable));
            }
            case PropertyDeclaration property:
                return new Symbol(property.Name, SymbolKind.Property, property, unit,
                    TypeOf(property.Type, resolver, unit), containingType,
                    property.HasModifier(Modifier.Static) || containingTypeIsStatic,
                    property.HasModifier(Modifier.Private),
                    AstShapes.MixinOf(property));
            case EventDeclaration @event:
                return new Symbol(@event.Name, SymbolKind.Event, @event, unit,
                    TypeOf(@event.HandlerType, resolver, unit), containingType,
                    @event.HasModifier(Modifier.Static) || containingTypeIsStatic,
                    @event.HasModifier(Modifier.Private),
                    AstShapes.MixinOf(@event));
            case ParameterDeclaration parameter:
                return new Symbol(parameter.Name, SymbolKind.Parameter, parameter, unit,
                    TypeOf(parameter.Type, resolver, unit), containingType,
                    parameters: [new ParameterSymbol(parameter.Name, TypeOf(parameter.Type, resolver, unit), 0,
                        parameter.DefaultValue is not null, parameter.IsOut, parameter.IsParams)]);
            case EnumMemberDeclaration enumMember:
                return new Symbol(enumMember.Name.Name, SymbolKind.EnumMember, enumMember, unit,
                    new TypeSymbol((enumMember.Parent as EnumDeclaration)?.Name ?? "unknown", TypeSymbolKind.Enum),
                    containingType);
            case MacroDeclaration macro:
                return new Symbol(macro.Signature.Name.Name, SymbolKind.Macro, macro, unit,
                    TypeOf(macro.Signature.ReturnType, resolver, unit), containingType,
                    parameters: ParametersOf(macro.Signature, resolver, unit));
            case DelegateDeclaration @delegate:
                return new Symbol(@delegate.Signature.Name.Name, SymbolKind.Delegate, @delegate, unit,
                    containingType: containingType, parameters: ParametersOf(@delegate.Signature, resolver, unit));
            case MixinDeclaration mixin:
                return new Symbol(mixin.Name, SymbolKind.Mixin, mixin, unit, containingType: containingType);
            case TypeAliasDeclaration alias:
            {
                var target = alias.Type is BinaryOperatorExpression { Right: Identifier targetName }
                    ? targetName.Name
                    : null;
                var type = target is null
                    ? null
                    : resolver is not null ? resolver.CreateSymbol(target, unit) : new TypeSymbol(target, TypeSymbolKind.Unknown);
                return new Symbol(alias.Name.Name, SymbolKind.TypeAlias, alias, unit, type, containingType);
            }
            case UnitDeclaration unitDeclaration:
                return new Symbol(unitDeclaration.Name, SymbolKind.Unit, unitDeclaration, unit,
                    new TypeSymbol("unit " + unitDeclaration.Name, TypeSymbolKind.Unit));
            case UnitGroupDeclaration unitGroup:
                return new Symbol(unitGroup.Name, SymbolKind.UnitGroup, unitGroup, unit,
                    new TypeSymbol(unitGroup.Name, TypeSymbolKind.UnitGroup));
            case InterfaceDeclaration:
            case StructDeclaration:
            case ClassDeclaration:
            case EnumDeclaration:
            case UnionDeclaration:
            case BitFieldDeclaration:
                return new Symbol(DeclarationNames.Of((Declaration)declaration) ?? "unknown", SymbolKind.Type,
                    declaration, unit, containingType: containingType);
            case Identifier identifier:
                return new Symbol(identifier.Name, SymbolKind.Local, identifier, unit, containingType: containingType);
            default:
                return new Symbol(DeclarationNames.Of((Declaration)declaration) ?? "unknown", SymbolKind.Unknown, declaration,
                    unit, containingType: containingType);
        }
    }

    public static IReadOnlyList<ParameterSymbol> ParametersOf(Signature signature, TypeResolver? resolver = null,
        CompilationUnit? unit = null)
    {
        var parameters = signature.Parameters.ToList();
        var symbols = new List<ParameterSymbol>(parameters.Count);

        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            symbols.Add(new ParameterSymbol(parameter.Name, TypeOf(parameter.Type, resolver, unit), i,
                parameter.DefaultValue is not null, parameter.IsOut, parameter.IsParams));
        }

        return symbols;
    }

    public static TypeSymbol? TypeOf(TypeName? typeName, TypeResolver? resolver = null, CompilationUnit? unit = null)
    {
        var display = AstShapes.TypeDisplay(typeName);
        if (display is null)
            return null;

        return resolver is null
            ? new TypeSymbol(display, TypeSymbolKind.Unknown)
            : resolver.CreateSymbol(display, unit);
    }
}

