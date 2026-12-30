using Cilica;
using Cilica.AsmIO;
using Cilica.IR;
using Flo;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Parsing;
using SocordiaC.Analysis;
using SocordiaC.Compilation;
using System.Reflection;

namespace SocordiaC.Stages;

// SOC039: a `private` member of a type is reached only by that type, which includes its class, its implement blocks and
// the lambdas and iterators written in them. Another assembly reaches neither private nor internal members.
// The compiled instructions are checked, so every way of writing an access is covered.
public sealed class ValidatePrivateAccessStage : IHandler<Driver, Driver>
{
    public async Task<Driver> HandleAsync(Driver context, Func<Driver, Task<Driver>> next)
    {
        var privateMembers = PrivateMembers();
        var module = context.Compilation.Module;
        var reported = new HashSet<(MethodDef, TypeDef, string)>();

        foreach (var type in module.TypeDefs.ToList())
        {
            foreach (var method in type.Methods.ToList())
            {
                if (method.Body is null)
                    continue;

                var origin = Mappings.OriginOf(method);

                foreach (var instruction in method.Body.Instructions())
                {
                    MemberDesc? member = instruction switch
                    {
                        CallInst call => call.Method,
                        NewObjInst creation => creation.Constructor,
                        FuncAddrInst address => address.Method,
                        FieldAddrInst field => field.Field,
                        FieldExtractInst field => field.Field,
                        FieldInsertInst field => field.Field,
                        _ => null
                    };

                    var indexer = member is MethodDefOrSpec accessor
                        ? Mappings.IndexerUses.GetValueOrDefault((origin, accessor.Definition))
                        : null;
                    Check(origin, member, indexer, indexer is not null);
                }
            }
        }

        foreach (var use in Mappings.ReflectedUses)
        {
            Check(use.Origin, use.Member, use.At, use.IsIndexer);
        }

        return await next.Invoke(context);

        void Check(MethodDef origin, MemberDesc? member, AstNode? at, bool isIndexer)
        {
            var (definition, declaring, name) = member switch
            {
                FieldDefOrSpec field => ((object)field.Definition, field.Definition.DeclaringType,
                    field.Definition.Name),
                MethodDefOrSpec called => (called.Definition, called.Definition.DeclaringType, called.Definition.Name),
                _ => (null!, null!, null!)
            };

            if (definition is null)
                return;

            var allowed = ReferenceEquals(declaring.Module, module)
                ? !privateMembers.Contains(definition) || IsWithin(origin.DeclaringType, declaring)
                : !IsHidden(member!, name);

            if (allowed)
                return;

            var written = isIndexer ? "this" : WrittenName(name);

            // Reading and writing in one access, as in `+=`, is one error.
            if (reported.Add((origin, declaring, written)))
                Report(context, origin, declaring, written, at, isIndexer);
        }
    }

    // The members declared `private`, emitted as internal so that the lambdas and iterators of their type, which are
    // types of their own, can still reach them at run time.
    private static HashSet<object> PrivateMembers()
    {
        var members = new HashSet<object>(Mappings.PrivateMembers, ReferenceEqualityComparer.Instance);

        foreach (var method in members.OfType<MethodDef>().ToList())
        {
            Hide(method, members);
        }

        var functions = Mappings.Functions.Select(pair => (pair.Key, pair.Value))
            .Concat(Mappings.FunctionCopies.SelectMany(pair => pair.Value.Select(copy => (pair.Key, copy))));

        foreach (var (function, method) in functions)
        {
            // A free function has no owning type that could restrict it.
            var isMember = function.Parent is ClassDeclaration or ImplementationDeclaration or PropertyDeclaration
                or IndexerDeclaration;
            // The modifier of a property or an indexer is written on it, not on its accessors.
            var isPrivate = function.HasModifier(Modifier.Private)
                            || (function.Parent is PropertyDeclaration or IndexerDeclaration
                            && ((Declaration)function.Parent).HasModifier(Modifier.Private));

            if (isMember && isPrivate)
                Hide(method, members);
        }

        return members;
    }

    private static void Hide(MethodDef method, HashSet<object> members)
    {
        method.Attribs = (method.Attribs & ~MethodAttributes.MemberAccessMask) | MethodAttributes.Assembly;
        members.Add(method);
    }

    private static bool IsWithin(TypeDef? type, TypeDef owner)
    {
        for (; type is not null; type = type.DeclaringType)
        {
            if (ReferenceEquals(type, owner))
                return true;
        }

        return false;
    }

    // Names with `<` are written by a compiler, which reads them itself, such as the value of a union.
    private static bool IsHidden(MemberDesc member, string name)
    {
        var access = member switch
        {
            FieldDesc field => (int)(field.Attribs & FieldAttributes.FieldAccessMask),
            MethodDesc method => (int)(method.Attribs & MethodAttributes.MemberAccessMask),
            _ => 0
        };

        // The access levels of fields and methods share their values.
        return !name.Contains('<')
               && access is (int)FieldAttributes.Private or (int)FieldAttributes.Assembly;
    }

    private static string WrittenName(string name) =>
        name == ".ctor" ? "new"
        : name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal)
            ? name[4..]
            : name;

    private static void Report(Driver context, MethodDef origin, TypeDef declaring, string written, AstNode? at, bool isIndexer)
    {
        var member = !isIndexer ? $"'{written}'" : "The indexer of";
        var text = !isIndexer
            ? $"SOC039: {member} is private to '{declaring.Name}' and cannot be used from here."
            : $"SOC039: {member} '{declaring.Name}' is private and cannot be used from here.";

        if (!Mappings.FunctionNodes.TryGetValue(origin, out var function))
        {
            context.Messages.Add(Message.Error(text));
            return;
        }

        // An indexer has no name to search for, so its own access is the place.
        var use = isIndexer
            ? at
            : AstTraversal.DescendantsAndSelfDistinct(at ?? function)
                  .OfType<Identifier>()
                  .FirstOrDefault(identifier => identifier.Name == written) ?? at;

        AstNode root = function;
        while (root.HasParent)
        {
            root = root.Parent;
        }

        var unit = context.Trees.FirstOrDefault(tree => ReferenceEquals(tree.Declarations, root));
        var message = unit is not null && (use?.Span ?? function.Span) is { } span
            ? Message.Error(text, AnalyzerRunner.PositionOf(unit, span))
            : Message.Error(text);
        message.Code = "SOC039";
        context.Messages.Add(message);
    }
}
