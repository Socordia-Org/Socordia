## Installation

Install the Socordia SDK into your .NET SDK first, as described in [README.md](../README.md#1-install-the-socordia-sdk).
Then install the templates from NuGet:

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

Create an MSTest test project and run it:

```shell
dotnet new mstest -lang Socordia
dotnet test
```

To write a project with your own analyzers, see [docs/analyzers.md](../docs/analyzers.md) and the analyzer template:

```shell
dotnet new socordia-analyzer -n MyAnalyzer
```