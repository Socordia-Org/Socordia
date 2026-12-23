using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.AST.Expressions;
using Socordia.CodeAnalysis.AST.TypeNames;

namespace SocordiaC.Stages;

// Everything is immutable by default; `mut` is the explicit opt-out. This checks that the keyword is used only where
// the language allows a mutable receiver or storage.
public sealed class MutabilityValidationStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var types = new Dictionary<string, ClassDeclaration>();
        var validated = new HashSet<ClassDeclaration>();

        foreach (var tree in context.Trees)
        {
            foreach (var declaration in tree.Declarations.Children.OfType<ClassDeclaration>())
            {
                types[declaration.Name] = declaration;
            }
        }

        foreach (var tree in context.Trees)
        {
            foreach (var declaration in tree.Declarations.Children)
            {
                switch (declaration)
                {
                    case StructDeclaration or InterfaceDeclaration or ClassDeclaration:
                        var type = (ClassDeclaration)declaration;
                        if (validated.Add(type))
                        {
                            ValidateType(type);
                        }
                        break;
                    case FunctionDefinition function when function.HasModifier(Modifier.Mutable):
                        function.AddError("'mut' can only be used on a member of a 'mut struct'");
                        break;
                }
            }

            foreach (var implementation in tree.Declarations.Children.OfType<ImplementationDeclaration>())
            {
                if (implementation.Target is not SimpleTypeName target
                    || !types.TryGetValue(target.Name, out var type))
                {
                    continue;
                }

                if (validated.Add(type))
                {
                    ValidateType(type);
                }

                foreach (var member in implementation.Members)
                {
                    ValidateMember(type, member);
                }
            }
        }

        return await next.Invoke(context);
    }

    private static bool IsMutableStruct(ClassDeclaration type) =>
        type is StructDeclaration && type.HasModifier(Modifier.Mutable);

    // Reference types do not need a mutable receiver to change their fields; only value-type storage is protected.
    private static bool AllowsMutableStorage(ClassDeclaration type) =>
        type is not StructDeclaration || IsMutableStruct(type);

    private static void ValidateType(ClassDeclaration type)
    {
        if (!(type is StructDeclaration))
        {
            if (type.HasModifier(Modifier.Mutable))
            {
                type.AddError("'mut' can only be used on a struct");
            }
        }

        var mutableStorage = AllowsMutableStorage(type);

        foreach (var field in type.Children.OfType<Socordia.CodeAnalysis.AST.Statements.VariableStatement>())
        {
            if (!field.IsMutable || field.Span is null)
            {
                continue;
            }

            if (field.HasModifier(Modifier.Static))
            {
                field.AddError("'mut' cannot be used on a static member");
            }
            else if (!mutableStorage)
            {
                field.AddError("'mut' can only be used on a field of a 'mut struct'");
            }
        }

        if (!mutableStorage)
        {
            foreach (var parameter in type.PrimaryParameters)
            {
                if (parameter.IsMutable && parameter.Span is not null)
                {
                    parameter.AddError("'mut' can only be used on a member of a 'mut struct'");
                }
            }
        }

        foreach (var member in type.Children)
        {
            ValidateMember(type, member);
        }
    }

    private static void ValidateMember(ClassDeclaration type, AstNode member)
    {
        if (member.Span is null)
        {
            return;
        }

        var mutableStorage = AllowsMutableStorage(type);

        switch (member)
        {
            case PropertyDeclaration property:
                if (property.Setter is not null && property.Setter.Span is not null && !mutableStorage)
                {
                    property.AddError("A property setter can only be declared in a 'mut struct'");
                }

                ValidateFunction(type, property.Getter, isSetter: false);
                ValidateFunction(type, property.Setter, isSetter: true);
                break;

            case IndexerDeclaration indexer:
                if (indexer.Setter is not null && indexer.Setter.Span is not null && !mutableStorage)
                {
                    indexer.AddError("An indexer setter can only be declared in a 'mut struct'");
                }

                ValidateFunction(type, indexer.Getter, isSetter: false);
                ValidateFunction(type, indexer.Setter, isSetter: true);
                break;

            case FunctionDefinition function:
                ValidateFunction(type, function, isSetter: false);
                break;
        }
    }

    private static void ValidateFunction(ClassDeclaration type, FunctionDefinition? function, bool isSetter)
    {
        if (function is null || function.Span is null || !function.HasModifier(Modifier.Mutable))
        {
            return;
        }

        if (isSetter)
        {
            function.AddError("'mut' cannot be used on a setter");
        }
        else if (function is ConstructorDefinition)
        {
            function.AddError("'mut' cannot be used on a constructor");
        }
        else if (function.HasModifier(Modifier.Static))
        {
            function.AddError("'mut' cannot be used on a static member");
        }
        else if (!IsMutableStruct(type))
        {
            function.AddError("'mut' can only be used on a member of a 'mut struct'");
        }
    }
}
