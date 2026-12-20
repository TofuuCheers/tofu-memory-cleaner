$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$refs = @('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object { '/reference:' + (Join-Path $framework "WPF/$_.dll") }
& "$framework/csc.exe" /nologo /target:winexe /platform:x64 "/out:$PSScriptRoot\TofuMemoryCleaner.exe" @refs /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Xaml.dll "$PSScriptRoot\Cleaner.cs"
exit $LASTEXITCODE

