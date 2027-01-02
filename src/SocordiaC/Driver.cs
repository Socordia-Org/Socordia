using Cilica;
using Cilica.AsmIO;
using Cilica.IR;
using Flo;
using LanguageSdk.Templates.Core;
using Socordia.CodeAnalysis.AST;
using Socordia.CodeAnalysis.AST.Declarations;
using Socordia.CodeAnalysis.Macros;
using Socordia.CodeAnalysis.Parsing;
using Socordia.LSP.Core;
using SocordiaC.Compilation;
using SocordiaC.Stages;
using System.Reflection;
using System.Runtime.Versioning;

namespace SocordiaC;

public class Driver
{
    public DriverSettings Settings { get; private init; } = new();
    public required Cilica.Compilation Compilation { get; set; }

    public required KnownAttributes KnownAttributes { get; set; }
    public required KnownTypes KnownTypes { get; set; }
    public TargetFrameworkVersion TargetFramework { get; private init; } = TargetFrameworkVersion.Default;

    private Dictionary<string, TypeDef> _functionTypes { get; } = new();

    public Optimizer Optimizer { get; set; }
    public List<Message> Messages { get; set; } = [];
    public List<CompilationUnit> Trees { get; set; } = [];
    public Socordia.CodeAnalysis.Mixins.MixinExpander? MixinExpander { get; internal set; }

    // The names of the functions that take a tree of a value, `Expression<Func<T>>`; a constructor is named `new`. The
    // variables their arguments read are shared with the tree.
    public HashSet<string> TreeCallees { get; } = new(StringComparer.Ordinal);
    public List<(FieldDef Field, Value Value)> GlobalInitializers { get; } = [];

    // Immutable globals with an initializer, keyed by namespace and name. An attribute argument folds a name from here.
    public Dictionary<(string Namespace, string Name), AstNode> ConstantInitializers { get; } = new();

    // Globals whose initializer is not a literal. They are compiled into the type initializer once all methods exist.
    public List<(FieldDef Field, Socordia.CodeAnalysis.AST.Statements.VariableStatement Node)> GlobalInitializerNodes { get; } = [];

    // The units this compilation synthesized from prefixed names (`kW` as `KiloWatt`), and the ones whose group accepts
    // a prefix. A compilation owns its own units, so two programs never see each other's.
    public PrefixedUnits PrefixedUnits { get; } = new();

    // The unit groups the module declares, as (group name, base unit). The base unit carries the group name into the
    // assembly, so the group name is usable as a type wherever the module is imported.
    public List<(string Name, string BaseUnit)> UnitGroups { get; } = [];

    // The module initializer calls the methods carrying `@ModuleInitializer` in declaration order,
    // after registering the unit symbols.
    public List<MethodDef> ModuleInitializers { get; } = [];

    // Unit types can be synthesized as late as the multiplication of two values in a function body.
    internal List<FieldDef> UnitParseSymbols { get; } = [];

    // The classes and structs carrying each marker attribute, by the attribute's name, in declaration order. Kept apart
    // from Mappings.Types, which is cleared once the interfaces are wired.
    public Dictionary<string, List<TypeDef>> MarkedTypes { get; } = new();

    // The text of the first argument of each marker, by its type and marker name, when that argument is a string.
    public Dictionary<(TypeDef Type, string Marker), string> MarkedArguments { get; } = new();

    // The namespaces that declare an attribute under each marker name. A name in more than one namespace is ambiguous.
    public Dictionary<string, HashSet<string>> MarkerNamespaces { get; } = new(StringComparer.Ordinal);

    // The macro table of this compilation. Typed macros are expanded later, in the body compilation, through it.
    public MacroExpander? Macros { get; set; }

    // Source written into this module's MacroLibAttribute: the macros the library declares, so a program that
    // references the library can use them. A mixin travels as the type its declaration compiles to instead.
    private readonly List<string> _librarySources = [];

    // Adds the source of the declarations a referencing program needs. Each part is collected by its own stage.
    public void AddLibrarySource(string source)
    {
        _librarySources.Add(source);
    }

    // Reads the macro source stored by MacroLibAttribute in each referenced assembly. The metadata is read directly
    // from the file, so the assembly is neither loaded into the compiler nor locked after the read.
    public IEnumerable<string> ReferencedMacroSources()
    {
        foreach (var reference in Settings.References ?? [])
        {
            var source = MacroLibReader.Read(reference);
            if (source is not null)
            {
                yield return source;
            }
        }
    }

    // The runtime's copy of a framework assembly, found next to the runtime the compiler runs on, or null when absent.
    private static string? FrameworkAssembly(string fileName)
    {
        var runtimeDirectory = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
        var path = Path.Combine(runtimeDirectory, fileName);

        return File.Exists(path) ? path : null;
    }

    public static Driver Create(DriverSettings settings)
    {
        var moduleResolver = new ModuleResolver();
        moduleResolver.AddTrustedSearchPaths();

        // Referenced libraries are loaded first, so their units and types resolve during compilation. System.Linq is
        // loaded by default, as System is, so `import System.Linq;` works without a `--reference` for it.
        var references = (settings.References ?? []).ToList();
        // The SDK supplies the runtime explicitly. A standalone invocation needs it for Measurement too.
        var runtime = typeof(Socordia.Core.Units.Measurement).Assembly.Location;
        if (runtime.Length > 0 && !references.Any(path =>
                string.Equals(Path.GetFileName(path), Path.GetFileName(runtime), StringComparison.OrdinalIgnoreCase)))
            references.Add(runtime);

        if (FrameworkAssembly("System.Linq.dll") is { } linq && !references.Contains(linq))
        {
            references.Add(linq);
        }

        // A language feature names the framework assemblies it needs, so they are loaded without a `--reference`.
        foreach (var assembly in LanguageFeatures.All.SelectMany(feature => feature.RequiredAssemblies))
        {
            if (FrameworkAssembly(assembly) is { } path && !references.Contains(path))
            {
                references.Add(path);
            }
        }

        // BigInteger lives in System.Runtime.Numerics, so Socordia.Base can add its operators without a `--reference`.
        if (FrameworkAssembly("System.Runtime.Numerics.dll") is { } numerics && !references.Contains(numerics))
        {
            references.Add(numerics);
        }

        // Default single-dimensional arrays are ImmutableArray<T>, which lives in System.Collections.Immutable.
        if (FrameworkAssembly("System.Collections.Immutable.dll") is { } immutable && !references.Contains(immutable))
        {
            references.Add(immutable);
        }

        var loaded = new List<ModuleDef>();
        foreach (var reference in references)
        {
            loaded.Add(moduleResolver.Load(reference));
        }

        // Runtime extension methods such as TaskAsyncEnumerableExtensions.WithCancellation live in CoreLib.
        if (FrameworkAssembly("System.Private.CoreLib.dll") is { } coreLib && !references.Contains(coreLib))
        {
            loaded.Add(moduleResolver.Load(coreLib));
        }

        ExtensionMethods.Reset(loaded);

        Utils.ReferenceNamespaces.Clear();
        Utils.ReferenceNamespaces.AddRange(settings.EffectiveReferenceNamespaces());

        Utils.ReferenceAssemblies.Clear();
        Utils.ReferenceAssemblies.AddRange(settings.References ?? []);
        Utils.ReferenceAssemblies.AddRange(references.Except(settings.References ?? []));
        Socordia.CodeAnalysis.ReferenceLoader.Register(Utils.ReferenceAssemblies);

        // A wildcard import expands over the namespaces of these assemblies, and a unit group of a reference is read
        // from its types, so both caches belong to this compilation.
        Utils.ForgetReferenceNamespaces();
        Utils.ForgetUnitGroups();
        Utils.ClearGenericConstraintChecks();
        Utils.DeferredAttributes.Clear();
        TagTable.Reset();
        Mappings.Reset();

        var version = ToFullVersion(settings.Version);
        var targetFramework = TargetFrameworkVersion.ParseOrDefault(settings.TargetFramework);
        Utils.RootNamespace = settings.RootNamespace ?? string.Empty;
        var module = moduleResolver.Create(settings.RootNamespace, version);
        // The emitted assembly otherwise has an empty name, which the runtime rejects.
        module.AsmName = new System.Reflection.AssemblyName(
            string.IsNullOrWhiteSpace(settings.RootNamespace) ? "Socordia.Output" : settings.RootNamespace)
        {
            Version = version
        };
        SetAttributes(module, moduleResolver, settings.TargetFramework);

        // Resources given on the command line are embedded under their file name, as `/resource:file` does.
        foreach (var resource in settings.EmbeddedResources ?? [])
        {
            module.CreateEmbeddedResource(Path.GetFileName(resource), File.ReadAllBytes(resource));
        }

        var compilation = new Cilica.Compilation(module, new ConsoleLogger(), new CompilationSettings());
        var optimizer = new Optimizer();
        optimizer.DefineDefaults();
        optimizer.CreatePassManager(compilation, settings);

        var driver = new Driver
        {
            Compilation = compilation,
            Settings = settings,
            Optimizer = optimizer,
            KnownAttributes = new KnownAttributes(moduleResolver),
            KnownTypes = new KnownTypes(moduleResolver),
            ModuleResolver = moduleResolver,
            TargetFramework = targetFramework
        };
        driver.TreeCallees.UnionWith((settings.References ?? []).SelectMany(TreeCalleeReader.Read));
        return driver;
    }

    private static void SetAttributes(ModuleDef module, ModuleResolver moduleResolver, string? targetFrameworkMoniker)
    {
        // FrameworkDisplayName is a named argument: it is set on the attribute after the constructor has run.
        var attribute = new CustomAttrib(moduleResolver.Import(typeof(TargetFrameworkAttribute))
                .FindMethod(".ctor", new MethodSig(default, [PrimType.String])),
            [FrameworkName(targetFrameworkMoniker)],
            [
                new CustomAttribProp
                {
                    Name = nameof(TargetFrameworkAttribute.FrameworkDisplayName),
                    Type = PrimType.String,
                    Value = FrameworkDisplayName(targetFrameworkMoniker),
                    IsField = false
                }
            ]);

        module.GetCustomAttribs(true).Add(attribute);
    }

    // The name the runtime reads from TargetFrameworkAttribute. A moniker such as net11.0 becomes
    // .NETCoreApp,Version=v11.0; without one, the default of the compiler is kept.
    private const string DefaultFrameworkName = ".NETCoreApp,Version=v9.0";
    private const string DefaultFrameworkDisplayName = ".NET 9.0";

    public static string FrameworkName(string? moniker)
    {
        var version = FrameworkVersion(moniker);
        return version is null ? DefaultFrameworkName : $".NETCoreApp,Version=v{version}";
    }

    // The display name the SDK shows for the target, such as ".NET 11.0".
    public static string FrameworkDisplayName(string? moniker)
    {
        var version = FrameworkVersion(moniker);
        return version is null ? DefaultFrameworkDisplayName : $".NET {version}";
    }

    private static string? FrameworkVersion(string? moniker)
    {
        if (string.IsNullOrWhiteSpace(moniker))
        {
            return null;
        }

        var match = System.Text.RegularExpressions.Regex.Match(moniker.Trim(), @"^net(\d+\.\d+)$");
        return match.Success ? match.Groups[1].Value : null;
    }

    // Stores the macro source in the module, so a program that references this assembly can use its macros.
    public void AddMacroAttribute()
    {
        if (_librarySources.Count == 0)
        {
            return;
        }

        var resolver = ModuleResolver;
        var attribute = new CustomAttrib(resolver.Import(typeof(Socordia.Core.CompilerService.MacroLibAttribute))
            .FindMethod(".ctor", new MethodSig(default, [PrimType.String])),
            [string.Join(Environment.NewLine, _librarySources)]);

        Compilation.Module.GetCustomAttribs(true).Add(attribute);
    }

    // Version.Parse("1.0") leaves Build and Revision at -1, which is written as 65535.
    // GitVersion passes a SemVer string such as "1.0.75--no-branch-.1"; only the numeric core is kept.
    private static Version ToFullVersion(string version)
    {
        var core = version.Split(['-', '+'], 2)[0];
        var parsed = Version.Parse(core);
        return new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0), Math.Max(parsed.Revision, 0));
    }

    public string GetNamespaceOf(AstNode node)
    {
        return ModuleNames.Of(node) ?? Settings.RootNamespace;
    }

    public async Task Compile()
    {
        var metrics = Settings.IsDebug ? new CompilationMetrics() : null;
        var pipeline = Pipeline.Build<Driver, Driver>(
            cfg => {
                cfg.Add<ParsingStage>();
                metrics?.After(cfg, "parse");

                cfg.When(_ => Settings.PrintAst, _ => {
                    _.Add<PrintAstStage>();
                    metrics?.After(_, "ast");
                });

                cfg.Add<CollectTagsStage>();
                cfg.Add<CollectMixinTypesStage>();
                cfg.Add<MixinExpansionStage>();
                cfg.Add<StringEnumStage>();
                cfg.Add<PrimaryConstructorStage>();
                cfg.Add<InstanceFieldInitializerStage>();
                cfg.Add<MacroExpansionStage>();
                cfg.Add<LoweringStage>();
                metrics?.After(cfg, "rewrite");
                cfg.Add<ValidationStage>();
                cfg.Add<AnalyzersStage>();

                // The unit groups are known before the types are collected, so a signature may name one; the units a
                // prefixed name stands for are created too. Their rules follow once the declared units exist, and before
                // any body is compiled.
                cfg.Add<CollectUnitGroupsStage>();
                cfg.Add<CollectTypesStage>();
                cfg.Add<ValidateMixinConstraintsStage>();
                cfg.Add<EmitTagEvaluateStage>();
                cfg.Add<EmitPrefixedUnitConversionsStage>();

                // The interfaces are attached before the bodies are compiled, so a body that passes a value to an
                // interface parameter already sees the interface. Attaching them only sets the list and the method
                // attributes, which needs no body.
                cfg.Add<ImplementInterfacesStage>();
                cfg.Add<LanguageFeatureStage>();
                cfg.Add<MutabilityValidationStage>();
                metrics?.After(cfg, "declarations");
                cfg.Add<CompileFunctionsStage>();
                cfg.Add<ValidateEntryPointStage>();
                cfg.Add<ApplyRulesStage>();
                cfg.Add<ValidateGenericConstraintsStage>();
                cfg.Add<ValidatePrivateAccessStage>();
                cfg.Add<PrintErrorsStage>();
                metrics?.After(cfg, "compile");

                cfg.When(_ => Settings.ShouldOptimize && !Settings.CheckOnly, _ => {
                    _.Add<OptimizeStage>();
                    metrics?.After(_, "optimize");
                });

                // Emitting IR prints the methods instead of writing files, so it skips the output stages.
                cfg.When(_ => Settings.ShouldPrintIr, _ => {
                    _.Add<EmitIrStage>();
                    metrics?.After(_, "ir");
                });

                // Checks and dumps do not write an assembly, reference assembly or documentation file.
                cfg.When(_ => !Settings.CheckOnly && !Settings.PrintOnly, _ => {
                    _.Add<SaveModuleStage>();
                    _.Add<ReferenceAssemblyStage>();
                    _.Add<DocumentationStage>();
                    metrics?.After(_, "output");
                });
            }
        );

        // Exceptions from the stages are recorded as errors, so the caller reports a build failure
        // instead of crashing. Output is only written when no errors were recorded.
        try
        {
            metrics?.Start();
            await pipeline.Invoke(this);
        }
        // A parse error must stop the build; the stages after parsing assume a valid tree.
        catch (Exception ex)
        {
            // A stage that throws skips PrintErrorsStage, so the errors nodes already recorded (such as an undefined
            // unit) are reported here, where they explain the failure better than the verifier's message.
            foreach (var node in Trees.SelectMany(tree => tree.Declarations.ThisAndDescendentsWithErrors))
            {
                foreach (var error in node.Errors)
                {
                    Messages.Add(Message.Error(error.Text));
                }
            }

            // The stack trace names the line that threw, which the message alone does not.
            Messages.Add(Message.Error($"Compilation failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}"));
        }

        DiagnosticPolicy.Apply(Settings, Messages);
        metrics?.Report(Console.Error, Trees.Count, Messages.Count);
    }

    public bool HasErrors => Messages.Any(m => m.Severity == MessageSeverity.Error);

    // Shared with reference loading, so a referenced library can be loaded before compilation starts.
    public ModuleResolver ModuleResolver { get; private set; } = null!;

    public TypeDef GetGlobalsType(string ns)
    {
        if (_functionTypes.TryGetValue(ns, out var value))
        {
            return value;
        }

        var type = Compilation.Module.CreateType(ns, "Globals",
            TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);

        _functionTypes[ns] = type;

        return type;
    }
}