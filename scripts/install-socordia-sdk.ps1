<#
.SYNOPSIS
    Installs the latest Socordia SDK from NuGet as a built-in .NET SDK.

.DESCRIPTION
    Downloads the newest Socordia.Sdk package from nuget.org and installs it into the Sdks folder of the
    .NET SDK that the dotnet CLI selects. Afterwards a project can be written as

        <Project Sdk="Socordia.Sdk">

    without a version, just like <Project Sdk="Microsoft.NET.Sdk"> for C#.

.PARAMETER Version
    The package version to install. Defaults to the latest stable version on nuget.org.

.PARAMETER PackagePath
    Install a local .nupkg instead of downloading a version from nuget.org.

.PARAMETER IncludePrerelease
    Consider prerelease versions when -Version is not given.

.PARAMETER DotnetRoot
    The dotnet installation directory. Defaults to the directory of the dotnet command.

.PARAMETER DotnetSdkVersion
    The installed .NET SDK whose Sdks folder receives the package. Defaults to the highest installed .NET SDK.

.PARAMETER AllSdks
    Install into every installed .NET SDK instead of only the highest one.

.PARAMETER NoElevate
    Do not relaunch the script as administrator when the destination is not writable.

.EXAMPLE
    .\scripts\install-socordia-sdk.ps1

.EXAMPLE
    .\scripts\install-socordia-sdk.ps1 -Version 0.2.2

.EXAMPLE
    .\scripts\install-socordia-sdk.ps1 -PackagePath .\nuget-packages\Socordia.Sdk.0.2.2.nupkg
#>
#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Version,
    [string]$PackagePath,
    [switch]$IncludePrerelease,
    [string]$DotnetRoot,
    [string]$DotnetSdkVersion,
    [switch]$AllSdks,
    [switch]$NoElevate
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$packageId = 'Socordia.Sdk'
$feed = 'https://api.nuget.org/v3'

function ConvertTo-SemVer {
    param([string]$Text)

    $withoutBuild = ($Text -split '\+', 2)[0]
    $dashIndex = $withoutBuild.IndexOf('-')
    if ($dashIndex -ge 0) {
        $main = $withoutBuild.Substring(0, $dashIndex)
        $prerelease = $withoutBuild.Substring($dashIndex + 1)
    } else {
        $main = $withoutBuild
        $prerelease = ''
    }

    $parts = $main.Split('.')
    $numbers = @(0, 0, 0)
    for ($i = 0; $i -lt [Math]::Min($parts.Count, 3); $i++) {
        $n = 0
        if (-not [int]::TryParse($parts[$i], [ref]$n)) { $n = 0 }
        $numbers[$i] = $n
    }

    [pscustomobject]@{
        Major      = $numbers[0]
        Minor      = $numbers[1]
        Patch      = $numbers[2]
        Prerelease = $prerelease
        Text       = $Text
    }
}

function Compare-SemVer {
    param($Left, $Right)

    if ($Left.Major -ne $Right.Major) { return $Left.Major.CompareTo($Right.Major) }
    if ($Left.Minor -ne $Right.Minor) { return $Left.Minor.CompareTo($Right.Minor) }
    if ($Left.Patch -ne $Right.Patch) { return $Left.Patch.CompareTo($Right.Patch) }

    if (-not $Left.Prerelease -and -not $Right.Prerelease) { return 0 }
    if (-not $Left.Prerelease) { return 1 }
    if (-not $Right.Prerelease) { return -1 }

    $leftIds = $Left.Prerelease -split '\.'
    $rightIds = $Right.Prerelease -split '\.'
    $count = [Math]::Max($leftIds.Count, $rightIds.Count)

    for ($i = 0; $i -lt $count; $i++) {
        if ($i -ge $leftIds.Count) { return -1 }
        if ($i -ge $rightIds.Count) { return 1 }

        $x = $leftIds[$i]
        $y = $rightIds[$i]
        $xNumber = 0
        $yNumber = 0
        $xIsNumber = [int]::TryParse($x, [ref]$xNumber)
        $yIsNumber = [int]::TryParse($y, [ref]$yNumber)

        if ($xIsNumber -and $yIsNumber) {
            if ($xNumber -ne $yNumber) { return $xNumber.CompareTo($yNumber) }
        } elseif ($xIsNumber) {
            return -1
        } elseif ($yIsNumber) {
            return 1
        } else {
            $order = [string]::CompareOrdinal($x, $y)
            if ($order -ne 0) { return $order }
        }
    }

    return 0
}

function Select-HighestVersion {
    param([string[]]$Versions)

    $best = $null
    foreach ($candidate in $Versions) {
        if ($null -eq $best) {
            $best = $candidate
            continue
        }
        if ((Compare-SemVer (ConvertTo-SemVer $candidate) (ConvertTo-SemVer $best)) -gt 0) {
            $best = $candidate
        }
    }
    return $best
}

function Test-WritablePath {
    param([string]$Path)

    $probe = $Path
    while ($probe -and -not (Test-Path -LiteralPath $probe)) {
        $parent = Split-Path -Path $probe -Parent
        if (-not $parent -or $parent -eq $probe) { return $false }
        $probe = $parent
    }

    $file = Join-Path $probe ('.socordia-sdk-write-test-' + [guid]::NewGuid().ToString('N'))
    try {
        [System.IO.File]::WriteAllText($file, '')
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
        return $true
    } catch {
        return $false
    }
}

function Test-Administrator {
    if ($env:OS -ne 'Windows_NT') { return $false }
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Invoke-Elevated {
    $hostExe = (Get-Process -Id $PID).Path
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'))
    if ($Version) { $arguments += @('-Version', ('"' + $Version + '"')) }
    if ($PackagePath) { $arguments += @('-PackagePath', ('"' + $PackagePath + '"')) }
    if ($IncludePrerelease) { $arguments += '-IncludePrerelease' }
    if ($DotnetRoot) { $arguments += @('-DotnetRoot', ('"' + $DotnetRoot + '"')) }
    if ($DotnetSdkVersion) { $arguments += @('-DotnetSdkVersion', ('"' + $DotnetSdkVersion + '"')) }
    if ($AllSdks) { $arguments += '-AllSdks' }
    $arguments += '-NoElevate'

    Write-Host 'Administrator rights are required for the dotnet installation, restarting elevated...'
    $process = Start-Process -FilePath $hostExe -ArgumentList ($arguments -join ' ') -Verb RunAs -Wait -PassThru -WorkingDirectory (Get-Location).Path
    exit $process.ExitCode
}

function Get-PackageVersions {
    param([string]$Id)

    $url = "$feed/flatcontainer/$($Id.ToLowerInvariant())/index.json"
    $response = Invoke-WebRequest -Uri $url -UseBasicParsing
    return @(($response.Content | ConvertFrom-Json).versions)
}

function Stop-BuildServers {
    param([string]$DotnetRoot)

    $exeName = 'dotnet'
    if ($env:OS -eq 'Windows_NT') { $exeName = 'dotnet.exe' }
    $dotnetExe = Join-Path $DotnetRoot $exeName
    if (-not (Test-Path -LiteralPath $dotnetExe)) {
        $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
        if (-not $dotnetCommand) { return }
        $dotnetExe = $dotnetCommand.Source
    }

    Write-Host 'Stopping dotnet build servers...'
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $dotnetExe build-server shutdown 2>&1 | Out-Null
    } catch {
    } finally {
        $ErrorActionPreference = $previous
    }
}

# Resolve the dotnet installation.
if (-not $DotnetRoot) {
    $dotnetCommand = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $dotnetCommand) {
        throw 'dotnet was not found in PATH. Install the .NET SDK or pass -DotnetRoot.'
    }
    $DotnetRoot = Split-Path -Parent $dotnetCommand.Source
}

$sdkDirectory = Join-Path $DotnetRoot 'sdk'
if (-not (Test-Path -LiteralPath $sdkDirectory)) {
    throw "No .NET SDKs found under '$DotnetRoot'."
}

$installedSdks = @(Get-ChildItem -LiteralPath $sdkDirectory -Directory |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Sdks') } |
    ForEach-Object { $_.Name })

if ($installedSdks.Count -eq 0) {
    throw "No .NET SDKs found under '$DotnetRoot'."
}

if ($DotnetSdkVersion) {
    if ($installedSdks -notcontains $DotnetSdkVersion) {
        throw "The .NET SDK '$DotnetSdkVersion' is not installed under '$DotnetRoot'. Installed: $($installedSdks -join ', ')"
    }
    $targetSdkVersions = @($DotnetSdkVersion)
} elseif ($AllSdks) {
    $targetSdkVersions = $installedSdks
} else {
    $targetSdkVersions = @(Select-HighestVersion $installedSdks)
}

$targetPaths = @($targetSdkVersions | ForEach-Object {
    Join-Path (Join-Path (Join-Path $sdkDirectory $_) 'Sdks') $packageId
})

if ($PackagePath) {
    $resolvedPackagePath = Resolve-Path -LiteralPath $PackagePath -ErrorAction SilentlyContinue
    if ($resolvedPackagePath) { $PackagePath = $resolvedPackagePath.Path }
}

# The destination is usually inside the dotnet installation, which needs administrator rights on Windows.
$writable = $true
foreach ($target in $targetPaths) {
    if (-not (Test-WritablePath (Split-Path -Path $target -Parent))) {
        $writable = $false
        break
    }
}

if (-not $writable) {
    if ($env:OS -eq 'Windows_NT' -and -not $NoElevate -and -not (Test-Administrator)) {
        Invoke-Elevated
    }
    $elevationHint = if ($env:OS -eq 'Windows_NT') { 'Run the script as administrator.' } else { 'Run the script with sudo.' }
    throw "No write access to '$($targetPaths[0])'. $elevationHint"
}

$temporaryDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ('socordia-sdk-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporaryDirectory | Out-Null

try {
    $archivePath = Join-Path $temporaryDirectory 'package.zip'

    if ($PackagePath) {
        if (-not (Test-Path -LiteralPath $PackagePath)) {
            throw "The package file '$PackagePath' does not exist."
        }
        Write-Host "Using local package $PackagePath"
        Copy-Item -LiteralPath $PackagePath -Destination $archivePath
    } else {
        if (-not $Version) {
            $availableVersions = Get-PackageVersions $packageId
            if (-not $IncludePrerelease) {
                $availableVersions = @($availableVersions | Where-Object { $_ -notmatch '-' })
            }
            if ($availableVersions.Count -eq 0) {
                throw "No versions of '$packageId' were found on nuget.org."
            }
            $Version = Select-HighestVersion $availableVersions
        }

        Write-Host "Latest $packageId version: $Version"
        $packageUrl = "$feed/flatcontainer/$($packageId.ToLowerInvariant())/$Version/$($packageId.ToLowerInvariant()).$Version.nupkg"
        Write-Host "Downloading $packageUrl"
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $packageUrl -OutFile $archivePath -UseBasicParsing
    }

    $extractedDirectory = Join-Path $temporaryDirectory 'package'
    Expand-Archive -Path $archivePath -DestinationPath $extractedDirectory -Force

    if (-not (Test-Path -LiteralPath (Join-Path $extractedDirectory 'Sdk\Sdk.props'))) {
        throw "The package '$packageId' does not contain Sdk\Sdk.props."
    }

    if (-not $Version) {
        $nuspec = Get-ChildItem -LiteralPath $extractedDirectory -Filter '*.nuspec' -File | Select-Object -First 1
        if ($nuspec) {
            try { $Version = ([xml](Get-Content -LiteralPath $nuspec.FullName -Raw)).package.metadata.version } catch { }
        }
    }

    $metadataNames = @('_rels', 'package', '[Content_Types].xml', '.signature.p7s')
    $content = @(Get-ChildItem -LiteralPath $extractedDirectory -Force | Where-Object {
        ($metadataNames -notcontains $_.Name) -and ($_.Extension -notin @('.nuspec', '.p7s'))
    })

    # A running MSBuild server keeps the task assemblies of an installed SDK open, which blocks replacing it.
    if (@($targetPaths | Where-Object { Test-Path -LiteralPath $_ }).Count -gt 0) {
        Stop-BuildServers -DotnetRoot $DotnetRoot
    }

    foreach ($target in $targetPaths) {
        Write-Host "Installing into $target"

        # Stage first, so a locked existing installation stays intact when the swap fails.
        $staging = "$target.staging"
        if (Test-Path -LiteralPath $staging) {
            Remove-Item -LiteralPath $staging -Recurse -Force
        }
        New-Item -ItemType Directory -Path $staging -Force | Out-Null
        $content | Copy-Item -Destination $staging -Recurse -Force

        $backup = "$target.old"
        if (Test-Path -LiteralPath $backup) {
            Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
        }

        $hadExisting = Test-Path -LiteralPath $target
        try {
            if ($hadExisting) {
                Move-Item -LiteralPath $target -Destination $backup -Force
            }
        } catch {
            Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
            throw "Could not replace '$target' because files in it are in use. Close Visual Studio and running builds, then run the script again."
        }

        try {
            Move-Item -LiteralPath $staging -Destination $target -Force
        } catch {
            if ($hadExisting -and -not (Test-Path -LiteralPath $target)) {
                Move-Item -LiteralPath $backup -Destination $target -Force -ErrorAction SilentlyContinue
            }
            Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
            throw "Could not install into '$target': $($_.Exception.Message)"
        }

        if ($hadExisting) {
            Remove-Item -LiteralPath $backup -Recurse -Force -ErrorAction SilentlyContinue
            if (Test-Path -LiteralPath $backup) {
                Write-Warning "The previous installation '$backup' could not be removed. Delete it manually."
            }
        }
    }
} finally {
    Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host ''
if ($Version) {
    Write-Host "$packageId $Version installed:"
} else {
    Write-Host "$packageId installed:"
}
foreach ($target in $targetPaths) {
    Write-Host "    $target"
}
Write-Host ''
Write-Host 'Projects can now use <Project Sdk="Socordia.Sdk"> without a version.'
