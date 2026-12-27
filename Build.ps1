param([switch]$Test)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework 4.x compiler is required.' }
Push-Location -LiteralPath $PSScriptRoot
try {
    $null = New-Item -ItemType Directory -Force -Path 'build'
    $options = @('/nologo','/optimize+','/codepage:65001','/platform:anycpu','/r:System.Xaml.dll',
        '/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:Microsoft.CSharp.dll',
        "/r:$framework\WPF\WindowsBase.dll","/r:$framework\WPF\PresentationCore.dll","/r:$framework\WPF\PresentationFramework.dll")
    & $compiler @options '/out:build\MakeIcon.exe' 'Icon.cs'
    if ($LASTEXITCODE) { throw 'Icon build failed' }
    & '.\build\MakeIcon.exe' 'build\QingTodo.ico'
    if ($LASTEXITCODE) { throw 'Icon generation failed' }
    $target = if ($Test) { 'build\QingTodo.Test.exe' } else { 'build\QingTodo.exe' }
    $sources = @('Desktop.cs','TodoState.cs','Widget.cs','Rows.cs','Details.cs','Priorities.cs')
    & $compiler @options '/target:winexe' "/out:$target" '/win32icon:build\QingTodo.ico' '/resource:Board.xaml,Board.xaml' @sources
    if ($LASTEXITCODE) { throw 'Application build failed' }
    Get-Item -LiteralPath $target | Select-Object FullName, Length
    if ($Test) {
        & $compiler @options '/out:build\Checks.exe' '/main:QingTodo.Checks' '/resource:Board.xaml,Board.xaml' @sources 'Checks.cs'
        if ($LASTEXITCODE) { throw 'Test build failed' }
        & '.\build\Checks.exe'
        if ($LASTEXITCODE) { throw 'Tests failed' }
    }
}
finally { Pop-Location }
