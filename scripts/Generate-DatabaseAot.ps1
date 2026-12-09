[CmdletBinding()]
param(
    [switch]$Check,
    [switch]$Native,
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$schemaProject = Join-Path $repository 'src/Snap.Hutao.Remastered/Snap.Hutao.Database.Schema/Snap.Hutao.Database.Schema.csproj'
$project = Join-Path $repository 'src/Snap.Hutao.Remastered/Snap.Hutao.Database.Model/Snap.Hutao.Database.Model.csproj'
$hostDll = Join-Path $repository "src/Snap.Hutao.Remastered/Snap.Hutao.Database.Model/bin/$Configuration/net11.0/Snap.Hutao.Database.Model.dll"

function Invoke-DotNet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE): $args" }
}

# A normal build uses the ProjectReference graph to generate the SQL, model
# and queries. Check mode must not repair the files it is supposed to check.
if ($Check) {
    Invoke-DotNet build $schemaProject -c $Configuration '-p:SkipDatabaseGeneration=true'
    Invoke-DotNet run --project $schemaProject -c $Configuration --no-build -- $repository --check
    Invoke-DotNet build $project -c $Configuration '-p:SkipDatabaseGeneration=true' '-p:GenerateEfModel=true'
    Invoke-DotNet $hostDll --check-model $repository
    Invoke-DotNet build $project -c $Configuration '-p:SkipDatabaseGeneration=true' '-p:GenerateEfQueries=true'
    Invoke-DotNet $hostDll --check-queries $repository
    Invoke-DotNet build $project -c $Configuration '-p:SkipDatabaseGeneration=true'
}
else {
    Invoke-DotNet build $project -c $Configuration
}

# Rebuild the schema verifier against the current catalog and embedded SQL.
Invoke-DotNet run --project $schemaProject -c $Configuration '-p:SkipDatabaseGeneration=true' -- $repository --verify
Invoke-DotNet $hostDll
if ($Native) {
    Invoke-DotNet publish $project -c $Configuration -r $Runtime '-p:SkipDatabaseGeneration=true' '-p:PublishAot=true' '-p:JsonSerializerIsReflectionEnabledByDefault=false'
    $executable = if ($Runtime.StartsWith('win-')) { 'Snap.Hutao.Database.Model.exe' } else { 'Snap.Hutao.Database.Model' }
    & (Join-Path $repository "src/Snap.Hutao.Remastered/Snap.Hutao.Database.Model/bin/$Configuration/net11.0/$Runtime/publish/$executable")
    if ($LASTEXITCODE -ne 0) { throw "Native database verification failed: $LASTEXITCODE" }
}
