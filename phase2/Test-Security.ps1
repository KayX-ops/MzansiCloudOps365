# Run inside the isolated Test-Operations QA process and sessions.
$soc="$base/soc"
$remote="operations/$foreign/soc"
$asset=@(Call $admin "$base/assets" 200)[0]
$remoteAsset=@(Call $other "operations/$foreign/assets" 200)[0]
Call $empty $soc 401
Call $other $soc 404
Call $other "$soc/scenarios" 404 @{name='Network reconnaissance'}
Call $viewer "$soc/scenarios" 403 @{name='Network reconnaissance'}
Call $admin "$soc/scenarios" 400 @{name='Network reconnaissance';assetId=$remoteAsset.id}
$start=Call $viewer $soc 200
Check ($start.metrics.auditEvents -gt 0 -and @($start.events|Where-Object origin -eq 'Application audit').Count -gt 0) 'Application audits missing'
# Verify autonomous correlation without an intervening SOC request.
Call $viewer "$base/assets" 403 @{name='Denied QA operation';kind='Router';location='QA'}
$qaFiles=@(Get-ChildItem -LiteralPath "$PSScriptRoot\.local\data" -Filter 'MzansiPhase2QA*.mdf')
if($qaFiles.Count -ne 1 -or $qaFiles[0].BaseName -notmatch '^MzansiPhase2QA(_[0-9A-F]{12})?$'){throw 'Expected a single QA database'}
$dbCheck=[Data.SqlClient.SqlConnection]::new("Server=(localdb)\MSSQLLocalDB;Database=$($qaFiles[0].BaseName);Integrated Security=true")
try {
 $dbCheck.Open()
 $q=$dbCheck.CreateCommand()
 $q.CommandText="SELECT MAX(Id) FROM OperationEvent WHERE TenantId=@tenant AND Actor='jhb.viewer' AND Action='Access denied'"
 [void]$q.Parameters.AddWithValue('@tenant',[guid]$own)
 $eventId=[string]$q.ExecuteScalar()
 $q.CommandText="SELECT COUNT(*) FROM SecurityEvent WHERE TenantId=@tenant AND Origin='Application audit' AND Source='Operations' AND EventId=@event AND Category='AccessDenied'"
 [void]$q.Parameters.AddWithValue('@event',$eventId)
 $deadline=[DateTime]::UtcNow.AddSeconds(55)
 while($q.ExecuteScalar() -eq 0 -and [DateTime]::UtcNow -lt $deadline){Start-Sleep -Milliseconds 500}
 Check ($q.ExecuteScalar() -eq 1) 'Background SOC audit ingestion did not record the authorization denial'
} finally {$dbCheck.Dispose()}
foreach($s in $start.scenarios){
 $result=Call $admin "$soc/scenarios" 200 @{name=$s;assetId=$asset.id}
 Check ($result.accepted -gt 0) 'Scenario failed'
}
$clock=[DateTimeOffset]'2001-01-01T00:00:00Z'
$stamp=$clock.AddMinutes(30*(Get-Random -Minimum 1 -Maximum 350000))
$key=[guid]::NewGuid().ToString('N')
function Row($suffix,$category,$offset=0){@{eventId="$key-$suffix";timestamp=$stamp.AddSeconds($offset).ToString('o');category=$category;source='Sample';severity='Medium';user='lab-user';assetId=$asset.id}}
function Import-Rows($rows,$expected=200){Call $admin "$soc/import" $expected @{format='JSON';content=(ConvertTo-Json -InputObject @($rows) -Depth 5 -Compress)}}
$baseRule=($start.rules|Where-Object category -eq 'AuthFailure')
try{
 $null=Call $admin "$soc/rules" 200 @{category='AuthFailure';threshold=2;minutes=10;severity='Critical'}
 $before=Call $admin $soc 200
 $first=Row 'one' 'AuthFailure'
 $second=Row 'two' 'AuthFailure' 2
 $one=Import-Rows $first
 $below=Call $admin $soc 200
 Check ($below.metrics.activeAlerts -eq $before.metrics.activeAlerts) 'Rule fired below threshold'
 $csv="eventId,timestamp,source,category,severity,user,assetId`n$($second.eventId),$($second.timestamp),Sample,AuthFailure,Medium,lab-user,$($asset.id)"
 $null=Call $admin "$soc/import" 200 @{format='CSV';content=$csv}
 $raised=Call $admin $soc 200
 Check ($raised.metrics.totalEvents -eq $before.metrics.totalEvents+2 -and $raised.metrics.failedSignIns -eq $before.metrics.failedSignIns+2 -and $raised.metrics.activeAlerts -eq $before.metrics.activeAlerts+1) 'Incorrect SOC totals'
 $alert=@($raised.alerts|Where-Object { $_.title -eq 'Repeated failed sign-ins' -and [DateTimeOffset]$_.firstEvent -eq $stamp })[0]
 Check ($alert.severity -eq 'Critical' -and $alert.evidence.Count -eq 2 -and $alert.technique -eq 'T1110') 'Correlation evidence incorrect'
 $replay=Import-Rows $second
 Check ($replay.accepted -eq 0) 'Replayed event accepted'
 $null=Import-Rows (Row 'third' 'AuthFailure' 3)
 $after=Call $viewer $soc 200
 Check ($after.metrics.activeAlerts -eq $raised.metrics.activeAlerts -and ($after.alerts|Where-Object id -eq $alert.id).evidence.Count -eq 3) 'Alert suppression failed'
 $event=Call $admin "$soc/events/$($alert.evidence[0])" 200
 Check ($event.origin -eq 'Imported sample' -and $event.tenantId -eq $own) 'Evidence provenance wrong'
 Call $other "$remote/events/$($event.id)" 404
 $bad=Row 'bad' 'MalwareSignal';$bad.Add('password','excluded field')
 $null=Import-Rows @((Row 'atomic' 'MalwareSignal'),$bad) 400
 $checkAtomic=Call $viewer $soc 200
 Check ($checkAtomic.metrics.totalEvents -eq $after.metrics.totalEvents) 'Import was not atomic'
 $null=Import-Rows (Row 'next-window' 'AuthFailure' 600)
 $nextWindow=Call $viewer $soc 200
 Check ($nextWindow.metrics.activeAlerts -eq $after.metrics.activeAlerts) 'Events outside the window were correlated'
 $null=Import-Rows (Row 'lock' 'Lockout')
 $explicit=Row 'config' 'InfrastructureChange'
 $null=Import-Rows $explicit
 $detected=Call $viewer $soc 200
 foreach($kind in 'AuthSuccess','NetworkObservation','MalwareSignal','AccessDenied','InfrastructureChange','Lockout'){
  $title=($detected.rules|Where-Object category -eq $kind).title
  Check (@($detected.alerts|Where-Object title -eq $title).Count -ge 1) "Missing rule detection: $kind"
 }
 $create=@{alertId=$alert.id;classification='Identity';assignee='jhb.admin'}
 Call $other "$remote/incidents" 404 $create
 Call $viewer "$soc/incidents" 403 $create
 $case=Call $admin "$soc/incidents" 200 $create
 $again=Call $admin "$soc/incidents" 200 $create
 Check ($again.id -eq $case.id) 'Duplicate incident created'
 $change=@{revision=$case.revision;status='Investigating';severity='High';classification='Identity';assignee='jhb.admin';note='Investigated recorded sample evidence.';evidence=$event.id}
 $foreignEvent=@((Call $other $remote 200).events)[0]
 $change.evidence=$foreignEvent.id
 Call $admin "$soc/incidents/$($case.id)" 400 $change
 $change.evidence=$event.id
 Call $other "$remote/incidents/$($case.id)" 404 $change
 $case=Call $admin "$soc/incidents/$($case.id)" 200 $change
 Call $admin "$soc/incidents/$($case.id)" 409 $change
 foreach($status in 'Contained','Resolved'){$change.revision=$case.revision;$change.status=$status;$case=Call $admin "$soc/incidents/$($case.id)" 200 $change}
 $end=Call $viewer $soc 200
 Check ($case.timeline.Count -ge 7 -and $case.resolved -and $end.metrics.assets -contains $asset.id -and $end.metrics.status.Resolved -ge 1) 'Case lifecycle or affected assets missing'
 Check ($end.metrics.activeAlerts -eq $end.alerts.Count-@($end.incidents|Where-Object status -eq 'Resolved').Count) 'Active alert count mismatch'
 foreach($level in 'Critical','High','Medium','Low'){
  Check ($end.metrics.severity.$level -eq @($end.incidents|Where-Object severity -eq $level).Count) 'Incident severity count mismatch'
 }
 $byId=@{};foreach($a in $end.alerts){$byId[$a.id]=$a}
 $expectedDetect=($end.alerts|ForEach-Object {([DateTimeOffset]$_.detected-[DateTimeOffset]$_.firstEvent).TotalSeconds}|Measure-Object -Average).Average
 $expectedAck=($end.incidents|Where-Object acknowledged|ForEach-Object {([DateTimeOffset]$_.acknowledged-[DateTimeOffset]$byId[$_.alertId].detected).TotalSeconds}|Measure-Object -Average).Average
 $expectedResolve=($end.incidents|Where-Object resolved|ForEach-Object {([DateTimeOffset]$_.resolved-[DateTimeOffset]$byId[$_.alertId].detected).TotalSeconds}|Measure-Object -Average).Average
 Check ([Math]::Abs($expectedDetect-$end.metrics.mttdSeconds) -lt .01 -and [Math]::Abs($expectedAck-$end.metrics.mttaSeconds) -lt .01 -and [Math]::Abs($expectedResolve-$end.metrics.mttrSeconds) -lt .01) 'Timing metrics mismatch'
 Check ($end.metrics.trend[-1].resolved -ge 1) 'Resolution trend missing'
 Write-Output 'PASS: SOC audit provenance, all rules, thresholds, sample replay, atomic ingestion, incident lifecycle, evidence isolation, role enforcement, trends and timing metrics.'
}finally{
 $null=Call $admin "$soc/rules" 200 $baseRule
}
