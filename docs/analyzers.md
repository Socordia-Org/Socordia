# Analyzer-Pakete

Eigene Diagnoseregeln für Socordia entstehen als NuGet-Paket mit einer Assembly, die den Vertrag aus
`Socordia.Analyzers.Api` implementiert. Der Compiler und der Language Server laden diese Assemblys und führen die
Regeln aus; das Schweregrad-Modell steuert dieselbe Regel in beiden Werkzeugen über `.editorconfig`.

## Vertrag

Das Paket `Socordia.Analyzers.Api` (`Namespace Socordia.LSP.Analysis`) enthält die Schnittstellen:

- **`IDiagnosticAnalyzer`** – `SupportedDiagnostics` und `Analyze(AnalysisContext)`. Ein Fund wird mit
  `context.Report(descriptor, message, span, data, node)` gemeldet. `descriptor` ist ein
  `DiagnosticDescriptor(Id, Title, MessageSeverity, Category?, DefaultLevel?)`.
- **`ICodeFixProvider`** – `FixableDiagnosticIds` und `Fix(finding, documentText)`. Der Fix liefert `CodeFix`-Einträge
  mit `TextChange`s für das aktuelle Dokument und optional `OtherDocuments` für Änderungen in anderen Dateien.
- **`IRefactoringProvider`** – `Title` und `Refactor(unit, documentText)` für Aktionen ohne zugehörige Diagnose.

Der Build führt nur `IDiagnosticAnalyzer` aus (über `SocordiaC.Analysis.AnalyzerRunner`); Code-Fixes und Refactorings
werden im Editor angeboten.

## Paket-Konvention `analyzers/socordia/`

Analyzer-Assemblies gehören in den Ordner `analyzers/socordia/` des NuGet-Pakets. Das Projekt setzt dafür nur die
Property `IsAnalyzer`; das SDK fügt das Pack-Item selbst hinzu (`Socordia.CoreCompile.targets`):

```xml
<PropertyGroup>
  <IsAnalyzer>true</IsAnalyzer>
</PropertyGroup>
```

Ohne die Property (oder mit `IsAnalyzer=false`) muss ein manuelles Item genutzt werden:

```xml
<ItemGroup>
  <None Include="$(TargetPath)" Pack="true" PackagePath="analyzers/socordia/" />
</ItemGroup>
```

Der Grund ist die Filterung in `SocordiaBuildTask`:

1. Das .NET SDK löst die Analyzer-Assets der `PackageReference`s auf und legt sie in `@(ResolvedAnalyzers)` ab
   (`Microsoft.PackageDependencyResolution.targets`).
2. `Socordia.CoreCompile.targets` reicht `ResolvedAnalyzers="@(ResolvedAnalyzers)"` an die Build-Task weiter.
3. `SocordiaBuildTask.PackageAnalyzers()` behält nur die Einträge, deren Pfad (mit `/` normalisiert) die Zeichenkette
   `/analyzers/socordia/` enthält. Analyzer anderer Sprachen unter `analyzers/dotnet/...` (C#, VB) werden dadurch
   ignoriert; ihre Regeln beschreiben keinen Socordia-Code.

Ein Analyzer, der im Projekt selbst liegt (nicht in einem Paket), wird direkt referenziert:

```xml
<ItemGroup>
  <SocordiaAnalyzer Include="path\to\MyAnalyzer.dll" />
</ItemGroup>
```

`SocordiaBuildTask` bekommt diese Einträge über `Analyzers`; das Projektmodell des Language Servers
(`ProjectModel`) liest `SocordiaAnalyzer`-Items samt transitiver Projektverweise ebenfalls und lädt die Regeln im
Editor. Die eingebauten Regeln laufen im Build und im Editor immer zuerst; eigene Analyzer folgen danach. Scheitert ein
Analyzer, wird das als Warnung gemeldet und der Analyzer übersprungen. Das Item `<SocordiaAnalyzer>` ist im
Projektsystem-Schema (`Socordia.Build.Tasks/Core/Rules/Socordia.ProjectItemsSchema.xaml`) eingetragen.

## Schweregrade in `.editorconfig`

Für jede Regel gilt die erste zutreffende Eigenschaft:

1. `socordia_diagnostic.<ID>.severity` (z. B. `socordia_diagnostic.SOC900.severity`)
2. `socordia_analyzer_diagnostic.category-<Category>.severity`
3. `socordia_analyzer_diagnostic.severity`

Erlaubte Werte sind `none`, `silent`, `suggestion`, `warning` und `error`; unbekannte Werte werden übersprungen. Ohne
Eintrag gilt `DefaultLevel` des Deskriptors, sonst wird `MessageSeverity.Error` zu `error`, `Warning` zu `warning` und
alles andere zu `suggestion`.

Beispiel:

```ini
[*.scs]
socordia_diagnostic.SOC900.severity = error
```

Im Build werden `error` und `warning` als MSBuild-Fehler bzw. -Warnung ausgegeben; `suggestion` erscheint als Warnung
mit Position. `none` und `silent` werden nicht gemeldet (`AnalyzerRunner.ToMessage`). Im Editor zeigt der Language
Server die Stufe aus derselben Auflösung (`DiagnosticSeverityResolver`).

## Template

Das Repository `socordia-templates` liefert zwei Projektvorlagen für Analyzer-Pakete in Socordia-Quelltext:
- `socordia-analyzer` erzeugt ein Analyzer-/Code-Fix-Paket (`Analyzer1.scsproj`, `Analyzer1Analyzer.scs`,
  `Analyzer1CodeFix.scs`) mit der Beispielregel `SOC900` (fehlender Zeilenumbruch am Dateiende) und passendem Fix.
- `socordia-refactoring` erzeugt einen reinen Refactoring-Anbieter (`Refactoring1.scsproj`,
  `Refactoring1Refactoring.scs`) mit `IRefactoringProvider` und dem Beispiel „Add a final newline“.

```shell
dotnet new install Socordia.Templates
dotnet new socordia-analyzer -n MyAnalyzer
dotnet new socordia-refactoring -n MyRefactoring
cd MyAnalyzer
dotnet restore
dotnet pack --configuration Release
```

Das Paket wird mit `<PackageReference Include="MyAnalyzer" Version="1.0.0" />` referenziert; ein anschließender Build
führt die Regeln über die Konvention `analyzers/socordia/` aus. Der Language Server löst `<PackageReference>` ebenfalls
über den NuGet-Cache auf und lädt die DLLs aus `analyzers/socordia/` für Editor-Diagnosen, Code-Fixes und
Refactorings. Beide Vorlagen setzen `OutputType` auf `Library`,
referenzieren `Socordia.Analyzers.Api` (das `Socordia.CodeAnalysis` transitiv mitbringt), setzen `IsAnalyzer` auf
`true` (das SDK packt die DLL aus `$(TargetPath)` automatisch unter `analyzers/socordia/`) und `IncludeBuildOutput`
auf `false`, damit das Paket keine `lib`-Ausgabe enthält. Der Language Server lädt aus diesen Assemblys
`IDiagnosticAnalyzer`, `ICodeFixProvider` und `IRefactoringProvider`; ein Refactoring-Paket braucht daher keinen
Diagnose-Descriptor. Das Analyzer-Beispiel zeigt auch die Grenzen der Sprache: optionale C#-Konstruktorparameter
werden nicht ergänzt (`ConfiguredSeverity` als `default(Nullable<ConfiguredSeverity>)`), und Enumerationswerte werden
über `System.Enum::Parse<T>("…")` gelesen.

Für neue Socordia-Quelltexte gibt es das Datei-Template `socordia-editorconfig`:

```shell
dotnet new socordia-editorconfig
```

Es legt eine `.editorconfig` mit Formatierungs-, Benennungs- und Diagnoseschweregrad-Vorgaben an; die
Projekt-Templates (console, library, analyzer, refactoring) enthalten dieselbe Datei bereits.
