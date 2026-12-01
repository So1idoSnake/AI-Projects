# Originated at BurgessServer. Offline regression checks; never calls media APIs.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Import-Module (Join-Path $PSScriptRoot '..\SonarrImportWatchdog.psm1') -Force
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('SonarrWatchdogTests-' + [Guid]::NewGuid().ToString('N'))
$downloadRoot = Join-Path $testRoot 'downloads'
$libraryRoot = Join-Path $testRoot 'library'
$seriesPath = Join-Path $libraryRoot 'Show'
$sourcePath = Join-Path $downloadRoot 'Show S02'
$videoPath = Join-Path $seriesPath 'S02E01.mkv'
[void][IO.Directory]::CreateDirectory($downloadRoot)
[void][IO.Directory]::CreateDirectory($seriesPath)
[IO.File]::WriteAllBytes($videoPath, [byte[]](1,2,3,4))
$now = [DateTimeOffset]'2026-12-01T06:00:00Z'
$script:passed = 0
function Assert-Case([string]$Name, [bool]$Condition) {
    if (!$Condition) { throw "FAILED: $Name" }
    $script:passed++
    Write-Output "PASS: $Name"
}
function New-Snapshot {
    # Roundtrip makes each test independent, just like deserialized API resources.
    $snapshot = @{
        QueueRows = @(@{id=100; downloadId='pack-id'; status='completed'; trackedDownloadStatus='warning'; trackedDownloadState='importPending'; outputPath=$sourcePath; statusMessages=@(@{messages=@('No files found are eligible for import in ' + $sourcePath)})})
        NzbHistory = @(@{NZBID=6; Status='SUCCESS/UNPACK'; Category='tv'; UnpackStatus='SUCCESS'; ParStatus='NONE'; MoveStatus='SUCCESS'; ScriptStatus='NONE'; DeleteStatus='NONE'; MarkStatus='NONE'; DestDir=$sourcePath; FinalDir=''; Parameters=@(@{Name='drone'; Value='pack-id'})})
        NzbQueue = @()
        Series = @{id=1; path=$seriesPath}
        Episodes = @(@{id=1; seasonNumber=2; hasFile=$true; episodeFileId=11}, @{id=2; seasonNumber=2; hasFile=$false; episodeFileId=0})
        EpisodeFiles = @(@{id=11; relativePath='S02E01.mkv'; size=4})
        History = @(
            @{downloadId='pack-id'; eventType='grabbed'; episodeId=1; seriesId=1; date='2026-12-01T01:00:00Z'; data=@{releaseType='SeasonPack'}},
            @{downloadId='pack-id'; eventType='grabbed'; episodeId=2; seriesId=1; date='2026-12-01T01:00:00Z'; data=@{releaseType='SeasonPack'}},
            @{downloadId='pack-id'; eventType='downloadFolderImported'; episodeId=1; seriesId=1; date='2026-12-01T02:00:00Z'; data=@{fileId='11'; importedPath=$videoPath}}
        )
    }
    return ($snapshot | ConvertTo-Json -Depth 12 | ConvertFrom-Json)
}
function Get-Decision($Snapshot) { Get-SonarrImportCandidate $Snapshot $downloadRoot $libraryRoot }
try {
    $good = Get-Decision (New-Snapshot)
    Assert-Case 'Verified partial pack with absent source is eligible' $good.Eligible
    Assert-Case 'Missing episode remains explicitly identified' ($good.MissingEpisodeIds.Count -eq 1 -and $good.MissingEpisodeIds[0] -eq 2)
    $first = Get-SonarrObservation $good $null $now
    Assert-Case 'First observation never acts' (!$first.Ready)
    Assert-Case 'Repeated manual run cannot bypass one-hour hold' (!(Get-SonarrObservation $good $first $now.AddMinutes(59)).Ready)
    Assert-Case 'Identical observation after one hour can act' (Get-SonarrObservation $good $first $now.AddMinutes(60)).Ready
    $changed = $good.PSObject.Copy(); $changed.Fingerprint = 'changed'
    Assert-Case 'Changed candidate resets hold' (!(Get-SonarrObservation $changed $first $now.AddHours(2)).Ready)
    Assert-Case 'Clock rollback resets hold' (!(Get-SonarrObservation $good $first $now.AddMinutes(-1)).Ready)
    $recent = $good.PSObject.Copy(); $recent.LastImportUtc = $now.AddMinutes(59).ToString('o')
    Assert-Case 'Recent import cannot be cleared' (!(Get-SonarrObservation $recent $first $now.AddMinutes(60)).Ready)

    $s=New-Snapshot; $s.QueueRows[0].status='downloading'
    Assert-Case 'Active download rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.QueueRows[0].statusMessages[0].messages=@('Import failed: permission denied')
    Assert-Case 'Other warning rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.NzbHistory[0].UnpackStatus='FAILURE'
    Assert-Case 'Unpack failure rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.NzbHistory[0].Status='WARNING/SCRIPT'
    Assert-Case 'Client warning rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.NzbQueue=@(@{NZBID=6; Parameters=@()})
    Assert-Case 'Active NZBGet job rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.NzbHistory[0].Parameters[0].Value='other-id'
    Assert-Case 'Download ID mismatch rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.Episodes[0].episodeFileId=12
    Assert-Case 'Replaced library file rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.EpisodeFiles[0].size=100
    Assert-Case 'Library size mismatch rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.History=@($s.History | Where-Object eventType -ne 'downloadFolderImported')
    Assert-Case 'No successful import rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.Episodes[1].seasonNumber=3
    Assert-Case 'Multi-season ambiguity rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.Episodes[1].hasFile=$true
    Assert-Case 'Missing expectation already supplied elsewhere rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.History[0].data.releaseType='SingleEpisode'
    Assert-Case 'Non-season-pack history rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.QueueRows[0].outputPath=$libraryRoot
    Assert-Case 'Source path outside download root rejected' (!(Get-Decision $s).Eligible)
    $s=New-Snapshot; $s.EpisodeFiles[0].relativePath='..\..\outside.mkv'
    Assert-Case 'Library traversal rejected' (!(Get-Decision $s).Eligible)
    [void][IO.Directory]::CreateDirectory($sourcePath)
    [IO.File]::WriteAllText((Join-Path $sourcePath 'leftover.rar'), 'archive')
    Assert-Case 'Any leftover file prevents cleanup' (!(Get-Decision (New-Snapshot)).Eligible)
    Remove-Item -LiteralPath (Join-Path $sourcePath 'leftover.rar')
    Assert-Case 'An empty source folder is eligible' (Get-Decision (New-Snapshot)).Eligible
    $renamedVideo = $videoPath + '.held'
    Move-Item -LiteralPath $videoPath -Destination $renamedVideo
    Assert-Case 'Missing imported media prevents cleanup' (!(Get-Decision (New-Snapshot)).Eligible)
    Move-Item -LiteralPath $renamedVideo -Destination $videoPath
    $missingRootDecision=Get-SonarrImportCandidate (New-Snapshot) (Join-Path $testRoot 'offline') $libraryRoot
    Assert-Case 'Unavailable download root prevents cleanup' (!$missingRootDecision.Eligible)
    $junction=Join-Path $downloadRoot 'linked-source'
    New-Item -ItemType Junction -Path $junction -Target $seriesPath | Out-Null
    try {
        $s=New-Snapshot; $s.QueueRows[0].outputPath=$junction; $s.NzbHistory[0].DestDir=$junction
        Assert-Case 'Junction source rejected' (!(Get-Decision $s).Eligible)
    } finally { [IO.Directory]::Delete($junction) }
    Assert-Case 'Junction check preserves target media' (Test-Path -LiteralPath $videoPath)

    # Exercise the real driver, including array-shaped API responses and exact mutation
    # flags, with an in-process HTTP-command replacement. Unknown requests fail closed.
    $fixture = New-Snapshot
    $fixture.QueueRows[0] | Add-Member NoteProperty protocol 'usenet'
    $fixture.QueueRows[0] | Add-Member NoteProperty seriesId 1
    $global:SonarrWatchdogFixture = @{Snapshot=$fixture; Removed=$false; Deletes=0; Requests=0}
    function global:Invoke-RestMethod {
        param($Uri, $Method='Get', $Headers, $TimeoutSec, $ContentType, $Body)
        $f=$global:SonarrWatchdogFixture; $f.Requests++
        if ($Uri -like 'http://127.0.0.1:45998/jsonrpc') {
            $request=$Body | ConvertFrom-Json
            if ($request.method -eq 'history') { return [pscustomobject]@{result=$f.Snapshot.NzbHistory; error=$null} }
            if ($request.method -eq 'listgroups') { return [pscustomobject]@{result=@(); error=$null} }
            throw 'Unexpected NZBGet mutation in test.'
        }
        if ($Uri -notlike 'http://127.0.0.1:45999/api/v3/*') { throw 'Unexpected network destination in test.' }
        $path=([Uri]$Uri).PathAndQuery
        if ($Method -eq 'Delete') {
            if ($path -ne '/api/v3/queue/100?removeFromClient=false&blocklist=false&skipRedownload=true&changeCategory=false') {
                throw 'Unsafe queue mutation flags in test.'
            }
            $f.Removed=$true; $f.Deletes++
            return $null
        }
        if ($Method -ne 'Get') { throw 'Unexpected mutation in test.' }
        switch -Wildcard ($path) {
            '/api/v3/system/status' { return [pscustomobject]@{version='4.0.20.3014'} }
            '/api/v3/queue?*' {
                $records=@(); if (!$f.Removed) { $records=@($f.Snapshot.QueueRows) }
                return [pscustomobject]@{records=$records; totalRecords=$records.Count}
            }
            '/api/v3/history?*' { return [pscustomobject]@{records=$f.Snapshot.History; totalRecords=$f.Snapshot.History.Count} }
            '/api/v3/series/1' { return $f.Snapshot.Series }
            '/api/v3/episode[?]*' { return ,$f.Snapshot.Episodes }
            '/api/v3/episodefile[?]*' { return ,$f.Snapshot.EpisodeFiles }
            default { throw 'Unexpected Sonarr endpoint in test.' }
        }
    }
    $fixtureData=Join-Path $testRoot 'data'
    $fixtureState=Join-Path $testRoot 'state'
    foreach ($dir in @((Join-Path $fixtureData 'Sonarr'), (Join-Path $fixtureData 'NZBGet'), $fixtureState)) {
        [void][IO.Directory]::CreateDirectory($dir)
    }
    '<Config><Port>45999</Port><UrlBase></UrlBase><EnableSsl>False</EnableSsl><ApiKey>test-only</ApiKey></Config>' |
        Set-Content -LiteralPath (Join-Path $fixtureData 'Sonarr\config.xml')
    "ControlPort=45998`nControlUsername=test-only`nControlPassword=test-only" |
        Set-Content -LiteralPath (Join-Path $fixtureData 'NZBGet\nzbget.conf')
    $candidate=Get-Decision $fixture
    Assert-Case 'Integration fixture remains eligible' $candidate.Eligible
    $earlier=[DateTimeOffset]::UtcNow.AddHours(-2)
    $observation=Get-SonarrObservation $candidate $null $earlier
    @{'pack-id'=$observation} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $fixtureState 'observations.json')
    $driver=Join-Path $PSScriptRoot '..\Watch-SonarrImports.ps1'
    & $driver -DataRoot $fixtureData -DownloadRoot $downloadRoot -LibraryRoot $libraryRoot -StateDirectory $fixtureState
    Assert-Case 'Ready report-only run makes no mutation' ($global:SonarrWatchdogFixture.Deletes -eq 0)
    & $driver -Apply -DataRoot $fixtureData -DownloadRoot $downloadRoot -LibraryRoot $libraryRoot -StateDirectory $fixtureState
    Assert-Case 'Apply ignores one verified download with no delete-data/blocklist action' ($global:SonarrWatchdogFixture.Deletes -eq 1 -and $global:SonarrWatchdogFixture.Removed)
    Assert-Case 'Imported media preserved by full driver' ((Get-Item -LiteralPath $videoPath).Length -eq 4)
    & $driver -Apply -DataRoot $fixtureData -DownloadRoot $downloadRoot -LibraryRoot $libraryRoot -StateDirectory $fixtureState
    Assert-Case 'Repeat run is idempotent' ($global:SonarrWatchdogFixture.Deletes -eq 1)
    $heldLock=[IO.File]::Open((Join-Path $fixtureState 'watchdog.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
    $requestCount=$global:SonarrWatchdogFixture.Requests
    try { & $driver -Apply -DataRoot $fixtureData -DownloadRoot $downloadRoot -LibraryRoot $libraryRoot -StateDirectory $fixtureState }
    finally { $heldLock.Dispose() }
    Assert-Case 'Concurrent run skips without API access' ($global:SonarrWatchdogFixture.Requests -eq $requestCount)
    Write-Output "$script:passed regression checks passed. No media APIs called."
} finally {
    Remove-Item -LiteralPath Function:\global:Invoke-RestMethod -ErrorAction SilentlyContinue
    Remove-Variable -Name SonarrWatchdogFixture -Scope Global -ErrorAction SilentlyContinue
    $resolved = [IO.Path]::GetFullPath($testRoot)
    $tempPrefix = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\SonarrWatchdogTests-'
    if (!$resolved.StartsWith($tempPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Refusing unexpected test cleanup target.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
