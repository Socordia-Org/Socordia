## Installation

Install the templates from NuGet:

```shell
dotnet new install Socordia.Templates
```

## Usage

Create a console application and run it:

```shell
dotnet new console -lang Socordia
dotnet run
```

Create a library and build it:

```shell
dotnet new library -lang Socordia
dotnet build
```

To write a project with your own analyzers, see [docs/analyzers.md](../docs/analyzers.md) and the analyzer template:

```shell
dotnet new socordia-analyzer -n MyAnalyzer
```