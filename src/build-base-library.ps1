# Builds Socordia.Base with the compiler of this working tree instead of the one the packaged SDK ships, so the emitted
# IL can be read. Writes Socordia.Base.dll and, when ilspycmd is installed, Socordia.Base.il to the library's output
# folder, together with the runtime the assembly references.
#
#     pwsh -File src/build-base-library.ps1
param([string]$Configuration = "Debug")

$src = $PSScriptRoot
$library = Join-Path $src "Socordia.Base"

$compilerDir = Get-ChildItem (Join-Path $src "SocordiaC\bin\$Configuration") -Directory |
    Where-Object { Test-Path (Join-Path $_.FullName "SocordiaC.dll") } |
    Sort-Object { (Get-Item (Join-Path $_.FullName "SocordiaC.dll")).LastWriteTime } -Descending |
    Select-Object -First 1

if (-not $compilerDir) {
    throw "SocordiaC is not built: dotnet build src/SocordiaC/SocordiaC.csproj"
}

$compiler = Join-Path $compilerDir.FullName "SocordiaC.dll"
$out = Join-Path $library "bin\$Configuration\$($compilerDir.Name)"
New-Item -ItemType Directory -Force -Path $out | Out-Null

$sources = Get-ChildItem $library -Recurse -Filter *.scs |
    Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
    ForEach-Object { $_.FullName }

$assembly = Join-Path $out "Socordia.Base.dll"

$arguments = @($compiler) + $sources + @("--root-namespace", "Socordia.Base", "--output-type", "Library", "--output-path", $assembly)
dotnet @arguments

if ($LASTEXITCODE -ne 0) {
    throw "SocordiaC failed with $LASTEXITCODE"
}

Copy-Item (Join-Path $compilerDir.FullName "Socordia.Runtime.dll") $out -Force

Write-Host "Assembly: $assembly"

$ilspy = Get-Command ilspycmd -ErrorAction SilentlyContinue

if ($ilspy) {
    $il = Join-Path $out "Socordia.Base.il"
    & $ilspy.Source -il $assembly | Out-File -FilePath $il -Encoding utf8
    Write-Host "IL:       $il"
}
else {
    Write-Host "ilspycmd is not installed, no IL dump written (dotnet tool install -g ilspycmd)."
}