# Socordia

**A modern, .NET-based programming language that combines expressive syntax with language-oriented programming.**

<p align="center">
  <em>Screenshot placeholder: Socordia in VS Code</em>
</p>

<p align="center">
  <a href="https://www.codefactor.io/repository/github/socordia-org/socordia"><img src="https://www.codefactor.io/repository/github/socordia-org/socordia/badge" alt="CodeFactor" /></a>
  <a href="https://www.nuget.org/packages/Socordia.Templates"><img alt="NuGet templates" src="https://img.shields.io/nuget/v/Socordia.Templates"></a>
  <a href="https://www.nuget.org/packages/SocordiaC"><img alt="NuGet package" src="https://img.shields.io/nuget/v/SocordiaC"></a>
  <a href="https://github.com/Socordia-Org/Socordia/actions/workflows/tests.yml"><img alt="Build status" src="https://img.shields.io/github/actions/workflow/status/Socordia-Org/Socordia/tests.yml"></a>
  <a href="https://github.com/Socordia-Org/Socordia/blob/main/LICENSE"><img alt="License: GPL v3" src="https://img.shields.io/badge/License-GPLv3-blue.svg"></a>
</p>

Socordia is inspired by Rust and C#, but focuses on lightweight abstractions instead of rigid object-oriented programming. It aims to make concise code, compile-time guarantees, macros, unions, units of measure, and interoperability with the .NET ecosystem feel natural.

## Why Socordia?

- **Choose the paradigm you need** - write procedural, functional, or object-oriented code.
- **Express domain concepts directly** - use unions, mixins, macros, units of measure, and type-focused language features.
- **Build on .NET** - compile to assemblies and consume existing .NET libraries and tools.
- **Improve the tooling experience** - compiler diagnostics and analyzer infrastructure are first-class parts of the ecosystem.
- **Stay productive** - create ready-to-build projects from templates and run them with the familiar `dotnet` CLI.

## A first look

```scs
func main()
{
    print("Hello, Socordia!");
}
```

<p align="center">
  <em>Screenshot placeholder: Hello World build and terminal output</em>
</p>

### Language-oriented by design

```scs
class Some {
    let value: i32;
}

class None;

union Option(Some, None);
```

<p align="center">
  <em>Screenshot placeholder: Union example</em>
</p>

## Features

| Area | Highlights |
| --- | --- |
| Type system | Discriminated unions, generics, interfaces, mixins, classes, and implicit conversions |
| Domain modeling | Units of measure and conversion rules |
| Code reuse | Macros and language-oriented abstractions |
| .NET interop | Import .NET types and compile Socordia code into .NET assemblies |
| Tooling | VS Code/LSP support, analyzers, fixtures, and `dotnet` project integration |

The [roadmap](./docs/ROADMAP.md) documents planned work, while [implemented language features](./docs/implemented.md) records what is already available.

## Get started

### 1. Install the Socordia SDK

Projects reference the SDK without a version:

```xml
<Project Sdk="Socordia.Sdk">
```

So the SDK has to be installed once into the `Sdks` folder of your .NET SDK, next to `Microsoft.NET.Sdk`. This
repository ships a script that downloads the latest `Socordia.Sdk` package from nuget.org and installs it (PowerShell
5.1 or PowerShell 7; on Windows it asks for administrator rights, because the dotnet installation is usually
protected):

```powershell
.\scripts\install-socordia-sdk.ps1
```

The SDK targets `net11.0`, so the highest installed .NET SDK is used. The VS Code extension has the command
**Socordia: Install Socordia SDK**, which does the same as the script. Without the script, download the
[Socordia.Sdk package](https://www.nuget.org/packages/Socordia.Sdk), extract the `.nupkg` as a zip and copy its content
into `<dotnet>\sdk\<version>\Sdks\Socordia.Sdk` (the folder that contains `Sdk\Sdk.props`).

### 2. Install the templates

```shell
dotnet new install Socordia.Templates
```

### 3. Create a project

```shell
dotnet new console -lang Socordia -n HelloSocordia
cd HelloSocordia
```

### 4. Run it

```shell
dotnet run
```

Create additional project types from the templates:

```shell
# Class library
dotnet new library -lang Socordia

# MSTest test project
dotnet new mstest -lang Socordia

# Analyzer project
dotnet new socordia-analyzer -n MyAnalyzer
```

For project-specific setup and analyzer information, see [src/README.md](./src/README.md) and [docs/analyzers.md](./docs/analyzers.md).

## Build from source

Requirements:

- A compatible .NET SDK
- Git

```shell
git clone https://github.com/Socordia-Org/Socordia.git
cd Socordia
dotnet build src/Socordia.sln
dotnet test src/CompilerCompatibility.Tests
```

## Documentation

- [Documentation index](./docs/README.md)
- [Roadmap](./docs/ROADMAP.md)
- [Implemented features](./docs/implemented.md)
- [Analyzer authoring](./docs/analyzers.md)
- [Architecture decisions](./docs/adr/)

## Contributing

Contributions are welcome. Before submitting a change:

1. Read the repository guidance for the area you are changing.
2. Add or update a compiler fixture for language features.
3. Build the solution and run the relevant tests.
4. Use focused commits and keep unrelated changes out of the pull request.

Please open an issue for larger language or architectural proposals so that the design can be discussed first.

## Community

- [GitHub Discussions](https://github.com/Socordia-Org/Socordia/discussions)
- [Issues](https://github.com/Socordia-Org/Socordia/issues)

## License

Socordia is licensed under the [GNU General Public License v3.0](./LICENSE).
