[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PublishedPath,
    [Parameter(Mandatory)] [string] $HostingBundlePath
)

$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Open Windows PowerShell as Administrator and run this script again.'
}

$published = (Resolve-Path -LiteralPath $PublishedPath).Path
$bundle = (Resolve-Path -LiteralPath $HostingBundlePath).Path
$config = Join-Path $published 'web.config'
if (!(Test-Path -LiteralPath $config -PathType Leaf) -or
    !(Test-Path -LiteralPath (Join-Path $published 'SubscriptionService.dll') -PathType Leaf)) {
    throw 'PublishedPath must contain the published SubscriptionService application.'
}

$bundleHash = '8b485eb2eee014129b8f622774329b7cccde1ebfce862a7f8a5fd48b3ba37c787e8a19c656915d914dd0522e828ad55d1c175a7756a545a6c4af832107baecee'
if ((Get-FileHash -LiteralPath $bundle -Algorithm SHA512).Hash -ne $bundleHash) {
    throw 'HostingBundlePath must contain the verified Microsoft .NET Hosting Bundle 10.0.16 installer.'
}

$freshIis = (Get-WindowsOptionalFeature -Online -FeatureName 'IIS-WebServerRole').State -ne 'Enabled'
$features = 'IIS-WebServer', 'IIS-ManagementConsole', 'IIS-ManagementScriptingTools'
$missing = @($features | Where-Object { (Get-WindowsOptionalFeature -Online -FeatureName $_).State -ne 'Enabled' })
if ($missing.Count -gt 0) {
    $enabled = Enable-WindowsOptionalFeature -Online -FeatureName $missing -All -NoRestart
    if ($enabled.RestartNeeded) {
        throw 'Restart Windows to finish enabling IIS, then run this command again.'
    }
}

Import-Module WebAdministration
if ($freshIis) {
    $defaultSite = Get-Website | Where-Object Name -eq 'Default Web Site'
    if ($defaultSite) {
        Set-ItemProperty -LiteralPath 'IIS:\Sites\Default Web Site' -Name serverAutoStart -Value $false
        if ($defaultSite.State -eq 'Started') { Stop-Website -Name $defaultSite.Name }
    }
}

if (!(Get-WebGlobalModule -Name 'AspNetCoreModuleV2')) {
    $setup = Start-Process -FilePath $bundle -ArgumentList '/install', '/quiet', '/norestart' -WindowStyle Hidden -Wait -PassThru
    if ($setup.ExitCode -eq 3010) {
        throw 'Restart Windows to complete the .NET Hosting Bundle installation, then run this command again.'
    }
    if ($setup.ExitCode -ne 0) { throw "Hosting Bundle setup failed with exit code $($setup.ExitCode)." }
    if ($freshIis -and (Get-Service WAS).Status -eq 'Running') {
        Stop-Service W3SVC
        Stop-Service WAS
    }
}
if (!(Get-WebGlobalModule -Name 'AspNetCoreModuleV2')) { throw 'The ASP.NET Core module is missing from IIS.' }

$siteName = 'SubscriptionServiceLab4'
$port = 5084
$root = Join-Path $env:ProgramData $siteName
$appPath = Join-Path $root 'app'
$dataPath = Join-Path $root 'data'
$site = Get-Website | Where-Object Name -eq $siteName
if ($site -and ($site.physicalPath -ne $appPath -or
    @($site.bindings.Collection).Count -ne 1 -or
    $site.bindings.Collection[0].bindingInformation -ne "127.0.0.1:${port}:" -or
    $site.bindings.Collection[0].protocol -ne 'http')) {
    throw "A different IIS site already uses the name $siteName."
}
if (!$site -and (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue)) {
    throw "TCP port $port is already in use."
}

New-Item -Path $appPath, $dataPath -ItemType Directory -Force | Out-Null
Get-ChildItem -LiteralPath $published -Force | Copy-Item -Destination $appPath -Recurse -Force
[xml] $webConfig = Get-Content -Raw -LiteralPath $config
$ancm = $webConfig.SelectSingleNode('/configuration/location/system.webServer/aspNetCore')
$variables = $webConfig.CreateElement('environmentVariables')
$settings = @{
    'ASPNETCORE_ENVIRONMENT' = 'Production'
    'Jwt__Key' = ([guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N'))
    'ConnectionStrings__DefaultConnection' = 'Data Source=' + (Join-Path $dataPath 'acceptance.db')
}
foreach ($setting in $settings.GetEnumerator()) {
    $entry = $webConfig.CreateElement('environmentVariable')
    $entry.SetAttribute('name', $setting.Key)
    $entry.SetAttribute('value', $setting.Value)
    [void] $variables.AppendChild($entry)
}
[void] $ancm.AppendChild($variables)
$webConfig.Save((Join-Path $appPath 'web.config'))

$poolPath = "IIS:\AppPools\$siteName"
if (!(Test-Path -LiteralPath $poolPath)) { New-WebAppPool -Name $siteName | Out-Null }
Set-ItemProperty -LiteralPath $poolPath -Name managedRuntimeVersion -Value ''
& icacls.exe $appPath /grant "IIS AppPool\${siteName}:(OI)(CI)RX" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Failed to grant the application pool access to the published files.' }
& icacls.exe $dataPath /grant "IIS AppPool\${siteName}:(OI)(CI)M" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Failed to grant the application pool access to the test database.' }

Start-Service W3SVC
if (!$site) {
    New-Website -Name $siteName -IPAddress '127.0.0.1' -Port $port -PhysicalPath $appPath -ApplicationPool $siteName | Out-Null
}
if ((Get-Website -Name $siteName).State -ne 'Started') { Start-Website -Name $siteName }

$url = "http://127.0.0.1:$port"
$status = & curl.exe --noproxy '*' --silent --show-error --max-time 20 --retry 2 --retry-connrefused --output NUL --write-out '%{http_code}' "$url/api/subscriptions"
if ($status -ne '401') { throw "The IIS probe returned HTTP $status. Expected 401 from the protected route." }
Write-Host "IIS ready: $url (HTTP 401 from /api/subscriptions)"
