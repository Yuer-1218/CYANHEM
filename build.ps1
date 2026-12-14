#Requires -Version 7.4
param([string]$Name = 'CYANHEM', [switch]$Test, [switch]$Personal)
$ErrorActionPreference = 'Stop'
if ($Name -notmatch '^[A-Za-z0-9_-]+$') { throw 'Use a simple file name.' }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$references = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($assembly in 'mscorlib','System','System.Core','System.Security','System.Web.Extensions','System.Xaml','System.Windows.Forms','System.Drawing','System.Xml','WPF\PresentationCore','WPF\WindowsBase','WPF\PresentationFramework') {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile((Join-Path $framework "$assembly.dll"))
    }
)
$units = if ($Test) { @('I18n.cs','Workflow.cs','Review.cs','Adaptive.cs','ProjectData.cs','DeepSeekApi.cs','CommandLine.cs','Workspace.cs','tests\Workflow.Tests.cs') } else { @('I18n.cs','Workflow.cs','Review.cs','Adaptive.cs','ProjectData.cs','DeepSeekApi.cs','CommandLine.cs','Workspace.cs') }
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    foreach ($unit in $units) {
        $path = Join-Path $PSScriptRoot $unit
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $null, $unit)
    }
    $auto = if ($Personal) { 'true' } else { 'false' }
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("internal static class Defaults { public static readonly bool Auto = $auto; }")
    $layout = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Workspace.xaml')).Replace('"','""')
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('internal static class Layout { public const string Xaml = @"' + $layout + '"; }')
)
$kind = if ($Test) { [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication } else { [Microsoft.CodeAnalysis.OutputKind]::WindowsApplication }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new($kind)
$identity = if ($Test) { 'CYANHEM.Workflow.Tests' } else { 'CYANHEM' }
if ($Test) { $options = $options.WithMainTypeName('CYANHEM.Tests.Runner') }
$build = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($identity, $trees, $references, $options.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release))
$binary = [IO.MemoryStream]::new()
$icon = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($icon)
$writer.Write([byte[]]@(0,0,1,0,1,0,0,0,0,0,1,0,32,0))
$bitmap = [Drawing.Bitmap]::new(256,256)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$pen = [Drawing.Pen]::new([Drawing.Color]::FromArgb(100,224,220),17)
$png = [IO.MemoryStream]::new()
try {
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.FillEllipse([Drawing.Brushes]::MidnightBlue,1,1,254,254)
    $graphics.FillEllipse([Drawing.Brushes]::Black,2,2,252,252)
    $pen.StartCap = $pen.EndCap = 'Round'
    $graphics.DrawArc($pen,32,32,192,192,35,290)
    $graphics.DrawArc($pen,75,75,106,106,44,272)
    $pen.Color = [Drawing.Color]::FromArgb(92,191,243)
    $graphics.DrawLine($pen,150,128,227,128)
    $bitmap.Save($png,[Drawing.Imaging.ImageFormat]::Png)
    $writer.Write([int]$png.Length)
    $writer.Write([int]22)
    $writer.Write($png.ToArray())
    $icon.Position = 0
} finally {
    $png.Dispose()
    $graphics.Dispose()
    $pen.Dispose()
    $bitmap.Dispose()
}
$resources = $build.CreateDefaultWin32Resources($true,$false,$null,$icon)
try {
    $result = $build.Emit($binary, $null, $null, $resources, $null, $null, [Threading.CancellationToken]::None)
    $result.Diagnostics | Where-Object { $_.Severity -in 'Warning','Error' } | ForEach-Object { Write-Host $_.ToString() }
    if (!$result.Success) { throw 'Compilation failed.' }
    $target = if ($Test) { Join-Path $PSScriptRoot 'tests\Workflow.Tests.exe' } else { Join-Path $PSScriptRoot "$Name.exe" }
    [IO.File]::WriteAllBytes($target,$binary.ToArray())
    Write-Host "Built $target ($($binary.Length) bytes)"
} finally {
    $writer.Dispose()
    $resources.Dispose()
    $binary.Dispose()
}
