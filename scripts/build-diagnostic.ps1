# Windows PowerShell 5.1+ / PowerShell 7 on Windows.
# Requires pre-installed VS 2022 MSBuild, .NET desktop SDK and net48 targeting pack.
# No installers, package feeds, network requests or Sage access.
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    throw 'Este script requer Windows.'
}
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\Valuzy.Sage.Diagnostic\Valuzy.Sage.Diagnostic.csproj'
$programFilesX86 = [Environment]::GetFolderPath('ProgramFilesX86')
$vswhere = Join-Path $programFilesX86 'Microsoft Visual Studio\Installer\vswhere.exe'
$reference = Join-Path $programFilesX86 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8\mscorlib.dll'
if (-not (Test-Path -LiteralPath $reference -PathType Leaf)) {
    throw 'Falta o targeting pack .NET Framework 4.8. Nao foi instalado nada.'
}
$msbuild = $null
if (Test-Path -LiteralPath $vswhere -PathType Leaf) {
    $paths = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\MSBuild.exe'
    if ($LASTEXITCODE -eq 0) { $msbuild = $paths | Select-Object -First 1 }
}
if (-not $msbuild -or -not (Test-Path -LiteralPath $msbuild -PathType Leaf)) {
    throw 'MSBuild do Visual Studio nao encontrado. Nao foi instalado nada.'
}
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) { throw 'Projeto nao encontrado.' }

# Unique directory: no previous binaries can satisfy the tests.
$work = Join-Path ([IO.Path]::GetTempPath()) ('valuzy-sage-build-' + [Guid]::NewGuid().ToString('N'))
$bin = Join-Path $work 'bin'
$obj = Join-Path $work 'obj'
$emptyFeed = Join-Path $work 'empty-feed'
$package = Join-Path $work 'candidate'
foreach ($dir in @($bin, $obj, $emptyFeed, $package)) {
    New-Item -ItemType Directory -Path $dir | Out-Null
}
# Explicit local-only NuGet source; the project has no package dependencies.
$config = Join-Path $work 'NuGet.Config'
@"
<?xml version="1.0" encoding="utf-8"?>
<configuration><packageSources><clear/><add key="offline" value="$([Security.SecurityElement]::Escape($emptyFeed))"/></packageSources></configuration>
"@ | Set-Content -LiteralPath $config -Encoding UTF8
$buildArgs = @(
    $project, '/restore', '/t:Rebuild', '/nologo',
    '/p:Configuration=Release', '/p:Platform=x86',
    "/p:OutputPath=$bin", '/p:AppendTargetFrameworkToOutputPath=false',
    '/p:AppendRuntimeIdentifierToOutputPath=false',
    "/p:BaseIntermediateOutputPath=$obj\",
    "/p:RestoreConfigFile=$config",
    '/p:AutomaticallyUseReferenceAssemblyPackages=false',
    '/p:NuGetAudit=false'
)
& $msbuild @buildArgs
if ($LASTEXITCODE -ne 0) { throw "Compilacao falhou ($LASTEXITCODE). Nenhum ZIP produzido." }

$exe = Join-Path $bin 'Valuzy-Sage-Diagnostic.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Executavel nao encontrado.' }
$test = Start-Process -FilePath $exe -ArgumentList '--self-test' -Wait -PassThru
if ($test.ExitCode -ne 0) { throw "Self-test falhou ($($test.ExitCode)). Nenhum ZIP produzido." }

Copy-Item -LiteralPath $exe -Destination $package
$exeConfig = "$exe.config"
if (Test-Path -LiteralPath $exeConfig -PathType Leaf) { Copy-Item -LiteralPath $exeConfig -Destination $package }
Copy-Item -LiteralPath (Join-Path $root 'docs\diagnostic-v0.1.md') -Destination $package
@'
CANDIDATO DE TESTE — NAO DISTRIBUIR A CLIENTES ANTES DA VALIDACAO MANUAL.
Build e self-test concluídos nesta máquina. API Sage e licença não testadas.
O executável não está assinado digitalmente. Não contornar avisos de segurança.
'@ | Set-Content -LiteralPath (Join-Path $package 'LEIA-ME.txt') -Encoding UTF8
Get-ChildItem -LiteralPath $package -File | Sort-Object Name | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
} | Set-Content -LiteralPath (Join-Path $package 'SHA256SUMS.txt') -Encoding ASCII

$zip = Join-Path $work 'Valuzy-Sage-Diagnostic-v0.1-CANDIDATO.zip'
Compress-Archive -Path (Join-Path $package '*') -DestinationPath $zip
Write-Host "Candidato de teste: $zip"
Write-Host ('SHA256 ZIP: ' + (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash)
Write-Host 'Falta validar manualmente a interface, o relatorio e a compatibilidade real.'
