$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $compiler)){throw 'Installed .NET Framework C# compiler required.'}
$dir=Join-Path $root 'build'
$null=New-Item -ItemType Directory -Force -Path $dir
$src=@(Get-ChildItem -LiteralPath "$root\src" -File -Filter '*.cs' | Sort-Object Name | ForEach-Object {$_.FullName})
$opts=@('/nologo','/utf8output','/langversion:5','/codepage:65001','/platform:x64','/optimize+','/warn:4')
& $compiler @opts /target:library "/out:$dir\LivingNPC.dll" @src
if($LASTEXITCODE -ne 0){throw 'Library compilation failed.'}
& $compiler @opts /target:exe "/r:$dir\LivingNPC.dll" "/out:$dir\LivingNPC.Tests.exe" "$root\tests\Checks.cs"
if($LASTEXITCODE -ne 0){throw 'Test compilation failed.'}
