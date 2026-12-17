using Cilica.AsmIO;
using Cilica.IR;
using MrKWatkins.Ast.Listening;
using System.Reflection;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;

namespace SocordiaC.Compilation.Listeners;

// Creates the type of a `delegate` declaration: a sealed class derived from System.MulticastDelegate, the base of every
// delegate in the runtime. Its members are added later, from the signature, by CollectDelegateMembersListener.
public class CollectDelegatesListener : Listener<Driver, AstNode, DelegateDeclaration>
{
    protected override void ListenToNode(Driver context, DelegateDeclaration node)
    {
        var ns = context.GetNamespaceOf(node);
        var name = node.Signature.Name.Name;
        var type = context.Compilation.Module.CreateType(ns, name,
            Utils.GetTypeModifiers(node) | TypeAttributes.Sealed,
            context.Compilation.Resolver.Import(typeof(MulticastDelegate)));

        Mappings.Delegates[node] = type;

        // Invoke takes the receiver first, then the parameters of the signature, and returns the declared type. A delegate
        // is called through Invoke, so its method is the only member the type needs, and it has no body.
        var parameters = new List<ParamDef> { new(new TypeSig(type), "this") };
        foreach (var parameter in node.Signature.Parameters)
        {
            var parameterType = Utils.GetTypeFromNode(parameter.Type, type, parameter.Type, []);
            parameters.Add(new ParamDef(new TypeSig(parameterType), parameter.Name));
        }

        var returnType = Utils.GetTypeFromNode(node.Signature.ReturnType, type, node.Signature.ReturnType, []);

        // Invoke and the constructor carry the flags that C# gives a delegate's members: a virtual Invoke with a vtable
        // slot, and a constructor that takes the target and the function pointer. Both have ordinary IL, not a runtime body.
        var invoke = type.CreateMethod("Invoke", new TypeSig(returnType), [.. parameters],
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual);
        invoke.ImplAttribs = MethodImplAttributes.CodeTypeMask;

        // The asynchronous pair C# gives every delegate: BeginInvoke takes the parameters, then an AsyncCallback and an object,
        // and returns an IAsyncResult; EndInvoke takes that result and returns the declared type. Both are virtual, as Invoke.
        var asyncResult = context.Compilation.Resolver.Import(typeof(IAsyncResult));
        var asyncCallback = context.Compilation.Resolver.Import(typeof(AsyncCallback));
        var beginParameters = new List<ParamDef>(parameters.Skip(1))
        {
            new(new TypeSig(asyncCallback), "callback"),
            new(new TypeSig(context.Compilation.Resolver.SysTypes.Object), "object")
        };
        beginParameters.Insert(0, new ParamDef(new TypeSig(type), "this"));
        // Like Invoke, they have no body of their own: the runtime implements them, and a delegate with a normal body is
        // rejected as an illegal definition for a runtime implemented method.
        var beginInvoke = type.CreateMethod("BeginInvoke", new TypeSig(asyncResult), [.. beginParameters],
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual);
        beginInvoke.ImplAttribs = MethodImplAttributes.CodeTypeMask;

        var endInvoke = type.CreateMethod("EndInvoke", new TypeSig(returnType),
            [new ParamDef(new TypeSig(type), "this"), new ParamDef(new TypeSig(asyncResult), "result")],
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.Virtual);
        endInvoke.ImplAttribs = MethodImplAttributes.CodeTypeMask;

        var ctor = type.CreateMethod(".ctor", new TypeSig(PrimType.Void),
            [new ParamDef(new TypeSig(type), "this"),
             new ParamDef(new TypeSig(context.Compilation.Resolver.SysTypes.Object), "object"),
             new ParamDef(new TypeSig(context.Compilation.Resolver.Import(typeof(IntPtr))), "method")],
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName
            | MethodAttributes.RTSpecialName);
        ctor.ImplAttribs = MethodImplAttributes.CodeTypeMask;
    }
}
