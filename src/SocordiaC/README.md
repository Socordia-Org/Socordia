# SocordiaC

The Socordia compiler, packaged as a .NET tool with the command `scc`. It compiles `.scs` source files into .NET assemblies.

## Install

```sh
dotnet tool install --global SocordiaC
```

## Inspect a compilation

```sh
scc build --print-ast --print-ir example.scs
scc check --is-debug example.scs
```

`--print-ast` shows the parsed trees before rewriting, in source order. `--print-ir` is an alias for
`--emit-ir` and shows the compiled methods. Either switch suppresses file output for a build. With both,
the trees come first. When using `--error-format json`, dumps go to stderr so stdout stays a single JSON document.

`--is-debug` also reports elapsed time for completed compiler phases and the total on stderr.
`--debug-symbols` alone does not enable metrics.

## More

Socordia is documented at [github.com/Socordia-Org/Socordia](https://github.com/Socordia-Org/Socordia).
