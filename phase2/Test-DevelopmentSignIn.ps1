# Development acceptance only. Successful sign-ins append normal authentication audit events.
$ErrorActionPreference='Stop'
$expected=(Resolve-Path "$PSScriptRoot/Api/bin/release-dev/Operations.dll").Path
$owners=@(Get-NetTCPConnection -LocalPort 7443 -State Listen | Select-Object -ExpandProperty OwningProcess -Unique)
if($owners.Count -ne 1){throw 'Development host identity unavailable'}
$process=Get-CimInstance Win32_Process -Filter "ProcessId=$($owners[0])"
if($process.Name -ne 'dotnet.exe' -or !$process.CommandLine.Contains($expected) -or !$process.CommandLine.TrimEnd().EndsWith('--urls https://localhost:7443')){throw 'Run the release launcher first'}
$url='https://localhost:7443/api'
$headers=@{'X-CloudOps-Request'='1'}
$i=0
foreach($city in 'jhb','pta','cpt'){
 $i++
 $name="$city.admin"
 $cred=Import-Clixml -LiteralPath "$PSScriptRoot/.local/credentials-0/$name.xml"
 $bytes=[Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress @{username=$name;password=$cred.GetNetworkCredential().Password}))
 $session=New-Object Microsoft.PowerShell.Commands.WebRequestSession
 $login=Invoke-WebRequest "$url/session" -Method Post -Body $bytes -ContentType 'application/json; charset=utf-8' -Headers $headers -WebSession $session -MaximumRedirection 0 -UseBasicParsing
 $space=Invoke-RestMethod "$url/workspaces" -WebSession $session
 $tenant="10000000-0000-4000-8000-00000000000$i"
 if($login.StatusCode -ne 204 -or @($space.id) -notcontains $tenant){throw 'Unexpected development session or membership'}
 $dashboard=Invoke-RestMethod "$url/operations/$tenant/dashboard" -WebSession $session
 $net=Invoke-RestMethod "$url/operations/$tenant/network" -WebSession $session
 $soc=Invoke-RestMethod "$url/operations/$tenant/soc" -WebSession $session
 if($null -eq $net.config -or $null -eq $dashboard.total -or $soc.metrics.auditEvents -lt 1 -or $soc.rules.Count -ne 7){throw 'Incomplete development workspace'}
 $logout=Invoke-WebRequest "$url/session/logout" -Method Post -Body '{}' -ContentType 'application/json' -Headers $headers -WebSession $session -UseBasicParsing
 if($logout.StatusCode -ne 204){throw 'Development logout failed'}
 Write-Output "PASS $name - existing credential, tenant dashboard ($($dashboard.total) assets), topology, SOC audit feed and logout."
}
