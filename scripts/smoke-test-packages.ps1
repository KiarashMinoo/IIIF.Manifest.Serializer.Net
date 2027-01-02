#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Package smoke test (issue #13, SDK Phase 7): packs the core, extension, viewer, editor, MCP server, and image server NuGet packages,
    installs them into a throwaway clean console app (never a ProjectReference), and confirms a
    manifest can actually be built/serialized/deserialized using each extension - proving the
    packages work as *published artifacts*, not just as in-repo project references. The WPF packages go
    into an app of their own, which is built everywhere but only runs on Windows. So do the MAUI packages, in an app
    without a platform. Both apps only reference the editor package, which has to bring the viewer along. The MCP server is
    started as a .NET tool, like an assistant does. The image server goes into a web application that serves one image.

.PARAMETER Configuration
    Build/pack configuration. Defaults to Release (matches .github/workflows/publish-nuget.yml).

.PARAMETER SkipPack
    Skip the `dotnet pack` step and reuse whatever is already in -PackagesDir - useful when
    re-running just the smoke-app step after a pack already succeeded, or (as in CI) when a
    prior step already packed via the shared pack-solution.ps1 script.

.PARAMETER PackagesDir
    Directory (relative to the repo root) to pack into / read .nupkg files from. Defaults to
    artifacts/packages for standalone local use. When run as publish-nuget.yml's
    post-pack-command with -SkipPack, this must be set to artifacts/pkg instead, since that's
    where the shared pack-solution.ps1 script (used by reusable-ci.yml's Pack step) actually
    writes packed output -- the two scripts don't share a default directory name.

.PARAMETER RequireAllPlatforms
    Fail if the Viewer.Maui package lacks the library for a platform. A release needs all of them, but packing them
    takes Windows, workloads, and -p:BuildMobile=true, so a local run only warns.

.EXAMPLE
    ./scripts/smoke-test-packages.ps1

.EXAMPLE
    ./scripts/smoke-test-packages.ps1 -Configuration Debug -SkipPack

.EXAMPLE
    ./scripts/smoke-test-packages.ps1 -SkipPack -PackagesDir artifacts/pkg
#>
param(
    [string]$Configuration = "Release",
    [switch]$SkipPack,
    [string]$VersionSuffix = "",
    [string]$PackagesDir = "artifacts/packages",
    [switch]$RequireAllPlatforms
)

$ErrorActionPreference = "Stop"

$repoRoot = Resolve-Path "$PSScriptRoot/.."
$packagesDir = Join-Path $repoRoot $PackagesDir
$smokeDir = Join-Path $repoRoot "artifacts/smoke-test"

if (-not $SkipPack) {
    Write-Host "`n== Packing packages ($Configuration) ==" -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path $packagesDir | Out-Null

    $projects = @(
        "src/IIIF.Manifest.Serializer.Net/IIIF.Manifest.Serializer.Net.csproj",
        "extensions/IIIF.Manifest.Serializer.Net.NavPlace/IIIF.Manifest.Serializer.Net.NavPlace.csproj",
        "extensions/IIIF.Manifest.Serializer.Net.Georeference/IIIF.Manifest.Serializer.Net.Georeference.csproj",
        "extensions/IIIF.Manifest.Serializer.Net.TextGranularity/IIIF.Manifest.Serializer.Net.TextGranularity.csproj",
        "extensions/IIIF.Manifest.Serializer.Net.PhysicalDimensions/IIIF.Manifest.Serializer.Net.PhysicalDimensions.csproj",
        "extensions/IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer/IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer.csproj",
        "extensions/IIIF.Manifest.Serializer.Net.Annotations.Viewer/IIIF.Manifest.Serializer.Net.Annotations.Viewer.csproj",
        "extensions/IIIF.Manifest.Serializer.Net.ContentState.Viewer/IIIF.Manifest.Serializer.Net.ContentState.Viewer.csproj",
        "viewer/IIIF.Manifest.Serializer.Net.Viewer.Core/IIIF.Manifest.Serializer.Net.Viewer.Core.csproj",
        "viewer/IIIF.Manifest.Serializer.Net.Viewer.Skia/IIIF.Manifest.Serializer.Net.Viewer.Skia.csproj",
        "viewer/IIIF.Manifest.Serializer.Net.Viewer.Wpf/IIIF.Manifest.Serializer.Net.Viewer.Wpf.csproj",
        "viewer/IIIF.Manifest.Serializer.Net.Viewer.Maui/IIIF.Manifest.Serializer.Net.Viewer.Maui.csproj",
        "editor/IIIF.Manifest.Serializer.Net.Editor.Core/IIIF.Manifest.Serializer.Net.Editor.Core.csproj",
        "editor/IIIF.Manifest.Serializer.Net.Editor.Wpf/IIIF.Manifest.Serializer.Net.Editor.Wpf.csproj",
        "editor/IIIF.Manifest.Serializer.Net.Editor.Maui/IIIF.Manifest.Serializer.Net.Editor.Maui.csproj",
        "mcp/IIIF.Manifest.Serializer.Net.Mcp/IIIF.Manifest.Serializer.Net.Mcp.csproj",
        "server/IIIF.Manifest.Serializer.Net.ImageServer/IIIF.Manifest.Serializer.Net.ImageServer.csproj"
    )

    # With GeneratePackageOnBuild, pack expects that the project was already built, and fails in a clean checkout.
    $packArgs = @("--configuration", $Configuration, "--output", $packagesDir, "-p:GeneratePackageOnBuild=false")
    if ($VersionSuffix) { $packArgs += @("-p:VersionSuffix=$VersionSuffix") }

    foreach ($project in $projects) {
        $fullPath = Join-Path $repoRoot $project
        dotnet pack $fullPath @packArgs
        if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed for $project" }
    }
}

# Derive the actual packed version from the .nupkg filenames rather than parsing
# Directory.Build.props directly, so this works unmodified whether or not -VersionSuffix
# (matching publish-nuget.yml's prerelease channel) was used to pack them. Matched via regex
# (not Get-ChildItem -Filter's wildcard), since a naive "<id>.*.nupkg" glob for the core package
# id would also match every extension package's .nupkg (they all start with the same prefix).
function Get-PackedVersion([string]$packageId) {
    $pattern = "^$([regex]::Escape($packageId))\.(\d[\w.\-]*)$"
    $nupkg = Get-ChildItem -Path $packagesDir -Filter "*.nupkg" |
        Where-Object { $_.Name -notmatch '\.symbols\.nupkg$' -and $_.BaseName -match $pattern }
    if (-not $nupkg) { throw "No .nupkg found for '$packageId' in $packagesDir - run without -SkipPack first." }
    if ($nupkg -is [array]) { throw "Multiple .nupkg files matched '$packageId': $($nupkg.Name -join ', ')" }
    $null = $nupkg.BaseName -match $pattern
    return $Matches[1]
}

$coreVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net"
$navPlaceVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.NavPlace"
$georeferenceVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Georeference"
$textGranularityVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.TextGranularity"
$physicalDimensionsVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.PhysicalDimensions"
$scaleBarVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer"
$annotationOverlayVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Annotations.Viewer"
$regionLinkVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.ContentState.Viewer"
$viewerCoreVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Viewer.Core"
$viewerSkiaVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Viewer.Skia"
$viewerWpfVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Viewer.Wpf"
$viewerMauiVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Viewer.Maui"
$editorCoreVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Editor.Core"
$editorWpfVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Editor.Wpf"
$editorMauiVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Editor.Maui"
$mcpVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.Mcp"
$imageServerVersion = Get-PackedVersion "IIIF.Manifest.Serializer.Net.ImageServer"

Write-Host "Core package version: $coreVersion" -ForegroundColor Cyan
Write-Host "NavPlace package version: $navPlaceVersion" -ForegroundColor Cyan
Write-Host "Georeference package version: $georeferenceVersion" -ForegroundColor Cyan
Write-Host "TextGranularity package version: $textGranularityVersion" -ForegroundColor Cyan
Write-Host "PhysicalDimensions package version: $physicalDimensionsVersion" -ForegroundColor Cyan
Write-Host "PhysicalDimensions.Viewer package version: $scaleBarVersion" -ForegroundColor Cyan
Write-Host "Annotations.Viewer package version: $annotationOverlayVersion" -ForegroundColor Cyan
Write-Host "ContentState.Viewer package version: $regionLinkVersion" -ForegroundColor Cyan
Write-Host "Viewer.Core package version: $viewerCoreVersion" -ForegroundColor Cyan
Write-Host "Viewer.Skia package version: $viewerSkiaVersion" -ForegroundColor Cyan
Write-Host "Viewer.Wpf package version: $viewerWpfVersion" -ForegroundColor Cyan
Write-Host "Viewer.Maui package version: $viewerMauiVersion" -ForegroundColor Cyan
Write-Host "Editor.Core package version: $editorCoreVersion" -ForegroundColor Cyan
Write-Host "Editor.Wpf package version: $editorWpfVersion" -ForegroundColor Cyan
Write-Host "Editor.Maui package version: $editorMauiVersion" -ForegroundColor Cyan
Write-Host "Mcp package version: $mcpVersion" -ForegroundColor Cyan
Write-Host "ImageServer package version: $imageServerVersion" -ForegroundColor Cyan

# Without the library for a platform, an app would get the one for plain .NET there, and fail when the user signs in.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $packagesDir "IIIF.Manifest.Serializer.Net.Viewer.Maui.$viewerMauiVersion.nupkg"))
try { $frameworks = $archive.Entries.FullName | Where-Object { $_ -match '^lib/([^/]+)/.*\.dll$' } | ForEach-Object { $_.Split('/')[1] } }
finally { $archive.Dispose() }
Write-Host "Viewer.Maui frameworks: $($frameworks -join ', ')" -ForegroundColor Cyan
foreach ($framework in 'net10.0', 'net10.0-windows', 'net10.0-android', 'net10.0-ios', 'net10.0-maccatalyst') {
    if ($frameworks | Where-Object { $_ -match "^$([regex]::Escape($framework))[\d.]*$" }) { continue }
    if ($RequireAllPlatforms -or $framework -eq 'net10.0' -or ($framework -eq 'net10.0-windows' -and $IsWindows)) { throw "The Viewer.Maui package has no library for $framework" }
    Write-Warning "The Viewer.Maui package has no library for $framework. A release must not be packed like this."
}

Write-Host "`n== Creating clean smoke-test console app ==" -ForegroundColor Cyan
Remove-Item -Recurse -Force $smokeDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $smokeDir | Out-Null

# All restores read their sources from here. The mapping takes our own packages from the local folder only, even if the
# same version is on nuget.org, and replaces any mapping in a developer's own NuGet.Config. The packages go to a folder
# of their own: the computer's cache could already have that version, and would keep the local one for other projects.
# The cache is only a source for everything else, so that MAUI isn't downloaded each time.
$cacheDir = (dotnet nuget locals global-packages --list) -replace '^global-packages:\s*'
New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
Set-Content -Path (Join-Path $smokeDir "nuget.config") -Encoding utf8 -Value @"
<configuration>
  <config>
    <add key="globalPackagesFolder" value="packages" />
  </config>
  <packageSources>
    <clear />
    <add key="local" value="$((Resolve-Path $packagesDir).Path)" />
    <add key="cache" value="$cacheDir" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="local">
      <package pattern="IIIF.Manifest.Serializer.Net*" />
    </packageSource>
    <packageSource key="cache">
      <package pattern="*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
"@

Push-Location $smokeDir
try {
    dotnet new console -n IiifPackageSmoke --force | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "dotnet new console failed" }

    Push-Location "IiifPackageSmoke"
    try {
        Write-Host "`n== Installing packages from local artifacts/packages (never a ProjectReference) ==" -ForegroundColor Cyan
        $packages = [ordered]@{
            "IIIF.Manifest.Serializer.Net"                 = $coreVersion
            "IIIF.Manifest.Serializer.Net.NavPlace"        = $navPlaceVersion
            "IIIF.Manifest.Serializer.Net.Georeference"    = $georeferenceVersion
            "IIIF.Manifest.Serializer.Net.TextGranularity" = $textGranularityVersion
            "IIIF.Manifest.Serializer.Net.PhysicalDimensions" = $physicalDimensionsVersion
            "IIIF.Manifest.Serializer.Net.PhysicalDimensions.Viewer" = $scaleBarVersion
            "IIIF.Manifest.Serializer.Net.Annotations.Viewer" = $annotationOverlayVersion
            "IIIF.Manifest.Serializer.Net.ContentState.Viewer" = $regionLinkVersion
            "IIIF.Manifest.Serializer.Net.Viewer.Core"     = $viewerCoreVersion
            "IIIF.Manifest.Serializer.Net.Viewer.Skia"     = $viewerSkiaVersion
            "IIIF.Manifest.Serializer.Net.Editor.Core"     = $editorCoreVersion
        }
        foreach ($package in $packages.GetEnumerator()) {
            dotnet add package $package.Key --version $package.Value --no-restore
            if ($LASTEXITCODE -ne 0) { throw "Failed to add $($package.Key)" }
        }
        dotnet restore
        if ($LASTEXITCODE -ne 0) { throw "Failed to install the packages" }

        $programSource = @'
using IIIF.Manifests.Serializer;
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Extensions;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Nodes.Contents.Annotation;
using IIIF.Manifests.Serializer.Nodes.Contents.Image.Resource;
using IIIF.Manifests.Serializer.Nodes.Contents.Textual.Resource;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer;
using IIIF.Manifests.Serializer.Viewer.Skia;

// Core: build, serialize, and round-trip a Manifest with a painting Annotation.
var canvas = new Canvas("https://example.org/iiif/canvas/1", new Label("Page 1"), 1000, 800);
canvas.AddAnnotation(new Annotation(
    "https://example.org/iiif/annotation/1",
    new ImageResource("https://example.org/iiif/page1.jpg", "image/jpeg").SetHeight(1000).SetWidth(800),
    canvas.Id));

canvas.AddAnnotationPageReference(new AnnotationPage("https://example.org/iiif/page/comments").AddItem(new Annotation(
    "https://example.org/iiif/annotation/2", new TextualBody("A comment"), canvas.Id + "#xywh=100,100,200,200").SetMotivation("commenting")));

var manifest = new Manifest("https://example.org/iiif/manifest", new Label("Smoke Test")).AddItem(canvas);

// navPlace extension: attach geolocation and confirm it survives IiifSerializer's V3 path.
manifest.SetNavPlace(new NavPlace("https://example.org/iiif/navplace")
    .AddFeature(new Feature("https://example.org/iiif/feature/1")
        .SetGeometry(new Geometry(GeometryType.Point).AddCoordinate(new CoordinateItem(-73.9857, 40.7484)))));

// Physical Dimensions extension: 800 x 1000 units of 0.25 mm.
canvas.SetPhysicalDimensions(0.25, PhysicalUnit.Millimeter);

var json = IiifSerializer.Serialize(manifest);
var roundTripped = IiifSerializer.DeserializeManifest(json);

if (roundTripped.Id != manifest.Id) throw new InvalidOperationException("Smoke test FAILED: manifest id did not round-trip.");
if (roundTripped.Items.Count != 1) throw new InvalidOperationException("Smoke test FAILED: canvas item did not round-trip.");
if (roundTripped.NavPlace is null) throw new InvalidOperationException("Smoke test FAILED: navPlace extension did not round-trip.");
if (roundTripped.Items.OfType<Canvas>().Single().PhysicalSize is not { Width: 200, Height: 250 }) throw new InvalidOperationException("Smoke test FAILED: the physical size did not round-trip.");
if (!json.Contains("\"type\": \"Manifest\"")) throw new InvalidOperationException("Smoke test FAILED: unexpected V3 output shape.");

// Viewer.Core: turn an info.json document into a tile URL.
var tileSource = ImageTileSource.FromInfoJson("""
    { "@context": "http://iiif.io/api/image/3/context.json", "id": "https://example.org/iiif/page1", "type": "ImageService3",
      "profile": "level2", "width": 800, "height": 1000, "tiles": [{ "width": 512, "scaleFactors": [1, 2] }] }
    """);
var tile = tileSource.GetTile(tileSource.SelectLevel(1), 1, 1);
if (tile.Url != "https://example.org/iiif/page1/512,512,288,488/288,488/0/default.jpg") throw new InvalidOperationException($"Smoke test FAILED: unexpected tile URL {tile.Url}.");

// Viewer.Core: page through the manifest.
var navigator = new CanvasNavigator(roundTripped);
if (navigator.CurrentView is not { Width: 800, Height: 1000 }) throw new InvalidOperationException("Smoke test FAILED: unexpected canvas view.");

// Viewer.Skia: fit an image to a view. Drawing would need a native SkiaSharp package for this platform.
var panZoom = new PanZoomController();
panZoom.SetContentSize(800, 1000);
panZoom.SetViewSize(400, 500);
if (panZoom.Viewport.Scale != 0.5) throw new InvalidOperationException($"Smoke test FAILED: unexpected scale {panZoom.Viewport.Scale}.");

// PhysicalDimensions.Viewer: 160 pixels are 80 mm at this zoom, so the bar is 5 cm long.
var scale = new ScaleBar().Measure(new OverlayContext(navigator.CurrentView, panZoom.Viewport, 1));
if (scale is not { Value: 5, Unit: "cm", Pixels: 100 }) throw new InvalidOperationException($"Smoke test FAILED: unexpected scale bar {scale}.");

// Annotations.Viewer: the comment is found where it is.
var comment = new AnnotationOverlay().HitTest(navigator.CurrentView, new ContentPoint(200, 200)).SingleOrDefault()?.GetText();
if (comment != "A comment") throw new InvalidOperationException($"Smoke test FAILED: unexpected annotation '{comment}'.");

// ContentState.Viewer: a link to a part of the page leads back to it.
var part = new CanvasTarget(canvas.Id, new ContentRegion(100, 100, 200, 200));
var link = ContentLink.Create(roundTripped, part).ToUrl("https://example.org/viewer");
if (!ContentLink.TryParse(link, out var parsed) || parsed.FindTarget(roundTripped) != part) throw new InvalidOperationException($"Smoke test FAILED: unexpected link {link}.");

// Editor.Core: change the manifest, save it, and take the change back.
string? saved = null;
using var document = new EditorDocument(roundTripped)
{
    Writer = (text, _) =>
    {
        saved = text;
        return Task.CompletedTask;
    }
};
document.History.Execute(EditCommands.SetRights(roundTripped, Rights.CcBy));
await document.SaveAsync();
if (saved?.Contains(Rights.CcBy.Value) != true || document.HasChanges) throw new InvalidOperationException("Smoke test FAILED: the edited manifest was not saved.");
document.History.Undo();
if (roundTripped.Rights is not null) throw new InvalidOperationException("Smoke test FAILED: the edit was not undone.");

Console.WriteLine("PACKAGE SMOKE TEST PASSED");
Console.WriteLine(json);
'@
        Set-Content -Path "Program.cs" -Value $programSource -Encoding utf8

        Write-Host "`n== Running smoke-test app ==" -ForegroundColor Cyan
        $outputLines = dotnet run --configuration Release 2>&1
        $exitCode = $LASTEXITCODE
        $output = ($outputLines | Out-String)
        Write-Host $output

        if ($exitCode -ne 0) { throw "Smoke-test app exited with code $exitCode" }
        if ($output -notmatch "PACKAGE SMOKE TEST PASSED") { throw "Smoke-test app did not print the expected success marker" }
    }
    finally {
        Pop-Location
    }

    # Viewer.Wpf and Editor.Wpf need a Windows target framework, so they can't be part of the console app.
    New-Item -ItemType Directory -Path "IiifWpfSmoke" | Out-Null
    Push-Location "IiifWpfSmoke"
    try {
        Write-Host "`n== Building smoke-test WPF app ==" -ForegroundColor Cyan
        Set-Content -Path "IiifWpfSmoke.csproj" -Encoding utf8 -Value @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows10.0.19041.0</TargetFramework>
    <UseWPF>true</UseWPF>
    <EnableWindowsTargeting>true</EnableWindowsTargeting>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="IIIF.Manifest.Serializer.Net.Editor.Wpf" Version="$editorWpfVersion" />
  </ItemGroup>
</Project>
"@
        Set-Content -Path "Program.cs" -Encoding utf8 -Value @'
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Editor.Wpf;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Properties;
using IIIF.Manifests.Serializer.Viewer.Wpf;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var manifest = new Manifest("https://example.org/iiif/manifest", new Label("Smoke Test"))
            .AddItem(new Canvas("https://example.org/iiif/canvas/1", new Label("Page 1"), 1000, 800));
        using var connection = ViewerConnection.CreateWithSignIn();
        var viewer = new IiifManifestViewer { Connection = connection, Manifest = manifest };
        if (viewer.CanvasCount != 1 || viewer.CurrentIndex != 0) throw new InvalidOperationException("Smoke test FAILED: unexpected page.");

        var editor = new ManifestEditor { Document = new EditorDocument(manifest) };
        _ = new EditorToolbar { SaveCommand = editor.Document.SaveCommand, Content = editor };
        if (editor.Viewer.CanvasCount != 1) throw new InvalidOperationException("Smoke test FAILED: the editor doesn't show the manifest.");

        Console.WriteLine("WPF PACKAGE SMOKE TEST PASSED");
    }
}
'@
        dotnet restore
        if ($LASTEXITCODE -ne 0) { throw "Failed to install the Editor.Wpf package" }
        dotnet build --configuration Release --no-restore
        if ($LASTEXITCODE -ne 0) { throw "Smoke-test WPF app doesn't build" }

        if ($IsWindows) {
            $output = (dotnet run --configuration Release --no-build 2>&1 | Out-String)
            Write-Host $output
            if ($output -notmatch "WPF PACKAGE SMOKE TEST PASSED") { throw "Smoke-test WPF app did not print the expected success marker" }
        }
    }
    finally {
        Pop-Location
    }

    # An app for a real platform would need a workload, so this one only creates the controls.
    New-Item -ItemType Directory -Path "IiifMauiSmoke" | Out-Null
    Push-Location "IiifMauiSmoke"
    try {
        Write-Host "`n== Running smoke-test MAUI app ==" -ForegroundColor Cyan
        Set-Content -Path "IiifMauiSmoke.csproj" -Encoding utf8 -Value @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="IIIF.Manifest.Serializer.Net.Editor.Maui" Version="$editorMauiVersion" />
  </ItemGroup>
</Project>
"@
        Set-Content -Path "Program.cs" -Encoding utf8 -Value @'
using IIIF.Manifests.Serializer.Editor;
using IIIF.Manifests.Serializer.Editor.Maui;
using IIIF.Manifests.Serializer.Nodes;
using IIIF.Manifests.Serializer.Viewer.Maui;
using Label = IIIF.Manifests.Serializer.Properties.Label; // MAUI has one, too

var manifest = new Manifest("https://example.org/iiif/manifest", new Label("Smoke Test"))
    .AddItem(new Canvas("https://example.org/iiif/canvas/1", new Label("Page 1"), 1000, 800));
var viewer = new IiifManifestViewer { Manifest = manifest };
if (viewer.CanvasCount != 1 || viewer.CurrentIndex != 0) throw new InvalidOperationException("Smoke test FAILED: unexpected page.");

var editor = new ManifestEditor { Document = new EditorDocument(manifest) };
_ = new EditorToolbar { SaveCommand = editor.Document.SaveCommand, Body = editor };
if (editor.Viewer.CanvasCount != 1) throw new InvalidOperationException("Smoke test FAILED: the editor doesn't show the manifest.");

Console.WriteLine("MAUI PACKAGE SMOKE TEST PASSED");
'@
        $output = (dotnet run --configuration Release 2>&1 | Out-String)
        Write-Host $output
        if ($output -notmatch "MAUI PACKAGE SMOKE TEST PASSED") { throw "Smoke-test MAUI app did not print the expected success marker" }
    }
    finally {
        Pop-Location
    }

    # Without a working package, an assistant only says that the server failed to start.
    Write-Host "`n== Starting the MCP server ==" -ForegroundColor Cyan
    $start = [System.Diagnostics.ProcessStartInfo]::new("dotnet")
    foreach ($argument in "tool", "exec", "IIIF.Manifest.Serializer.Net.Mcp@$mcpVersion", "--yes") { $start.ArgumentList.Add($argument) }
    $start.WorkingDirectory = $smokeDir
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $server = [System.Diagnostics.Process]::Start($start)
    try {
        $messages = @(
            '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"smoke-test","version":"1"}}}',
            '{"jsonrpc":"2.0","method":"notifications/initialized"}',
            '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"validate_manifest","arguments":{"source":"{\"id\":\"https://example.org/m\",\"type\":\"Manifest\"}"}}}'
        )
        $messages | ForEach-Object { $server.StandardInput.WriteLine($_) }
        $answers = foreach ($i in 1..2) {
            $line = $server.StandardOutput.ReadLineAsync()
            if (-not $line.Wait([TimeSpan]::FromMinutes(2))) { throw "The MCP server didn't answer" }
            $line.Result
        }
        if (($answers -join "`n") -notmatch "manifest-label-required") { throw "Unexpected answer of the MCP server: $answers" }
        $server.StandardInput.Close()
        if (-not $server.WaitForExit(30000)) { throw "The MCP server didn't stop" }
    }
    finally {
        if (-not $server.HasExited) { $server.Kill($true) }
    }

    # Also shows that the native library for this system comes along.
    Write-Host "`n== Installing the image server into a web application ==" -ForegroundColor Cyan
    New-Item -ItemType Directory -Force -Path "IiifImageServerSmoke/images" | Out-Null
    Copy-Item (Join-Path $repoRoot "logo-sm.png") "IiifImageServerSmoke/images/logo.png"
    Push-Location "IiifImageServerSmoke"
    try {
        Set-Content -Path "IiifImageServerSmoke.csproj" -Encoding utf8 -Value @"
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="IIIF.Manifest.Serializer.Net.ImageServer" Version="$imageServerVersion" />
  </ItemGroup>
</Project>
"@
        Set-Content -Path "Program.cs" -Encoding utf8 -Value @'
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddIiifImageServer(options => options.Folder = "images");
var app = builder.Build();
app.MapIiifImages("/iiif");
await app.StartAsync();

using var client = new HttpClient();
var tile = await client.GetByteArrayAsync($"{app.Urls.First()}/iiif/3/logo.png/0,0,16,16/8,8/0/default.jpg");
if (tile is not [0xFF, 0xD8, ..]) throw new InvalidOperationException("Smoke test FAILED: that isn't a JPEG image.");
await app.StopAsync();
Console.WriteLine("IMAGE SERVER PACKAGE SMOKE TEST PASSED");
'@
        $output = (dotnet run --configuration Release 2>&1 | Out-String)
        Write-Host $output
        if ($output -notmatch "IMAGE SERVER PACKAGE SMOKE TEST PASSED") { throw "Smoke-test web application did not print the expected success marker" }
    }
    finally {
        Pop-Location
    }
}
finally {
    Pop-Location
    Remove-Item -Recurse -Force $smokeDir -ErrorAction SilentlyContinue
}

Write-Host "`nPackage smoke test PASSED for core ($coreVersion), NavPlace ($navPlaceVersion), Georeference ($georeferenceVersion), TextGranularity ($textGranularityVersion), PhysicalDimensions ($physicalDimensionsVersion), PhysicalDimensions.Viewer ($scaleBarVersion), Annotations.Viewer ($annotationOverlayVersion), ContentState.Viewer ($regionLinkVersion), Viewer.Core ($viewerCoreVersion), Viewer.Skia ($viewerSkiaVersion), Viewer.Wpf ($viewerWpfVersion), Viewer.Maui ($viewerMauiVersion), Editor.Core ($editorCoreVersion), Editor.Wpf ($editorWpfVersion), Editor.Maui ($editorMauiVersion), Mcp ($mcpVersion), ImageServer ($imageServerVersion)." -ForegroundColor Green
