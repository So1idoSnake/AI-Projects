# Originated at BurgessServer. First-party conservative Sonarr import checks.
Set-StrictMode -Version Latest

function Get-WatchdogLocalPath {
    param([Parameter(Mandatory)][string]$Path)
    if ($Path -notmatch '^[A-Za-z]:[\\/]') { throw 'A local absolute drive path is required.' }
    return [IO.Path]::GetFullPath($Path).TrimEnd('\', '/')
}

function Test-WatchdogChildPath {
    param([string]$Path, [string]$Root)
    return (Get-WatchdogLocalPath $Path).StartsWith(
        (Get-WatchdogLocalPath $Root) + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Assert-WatchdogPath {
    param([string]$Path, [string]$Root)
    if (!(Test-WatchdogChildPath $Path $Root)) { throw 'Path is outside its approved root.' }
    # Checking every existing ancestor also rejects junctions above the approved root.
    $current = Get-WatchdogLocalPath $Path
    while ($current) {
        if (Test-Path -LiteralPath $current -ErrorAction Stop) {
            $item = Get-Item -LiteralPath $current -Force -ErrorAction Stop
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse-point path is not eligible.' }
        }
        $parent = [IO.Path]::GetDirectoryName($current)
        if ($parent -eq $current) { break }
        $current = $parent
    }
}

function Get-SonarrImportCandidate {
    [CmdletBinding()]
    param([Parameter(Mandatory)]$Snapshot, [string]$DownloadRoot, [string]$LibraryRoot)
    try {
        $rows = @($Snapshot.QueueRows)
        if (!$rows.Count) { throw 'Download is no longer queued.' }
        $downloadId = [string]$rows[0].downloadId
        if (!$downloadId -or @($rows | Where-Object {
            $_.downloadId -ne $downloadId -or $_.status -ne 'completed' -or
            $_.trackedDownloadStatus -ne 'warning' -or $_.trackedDownloadState -ne 'importPending'
        }).Count) { throw 'Not a completed download with the specific pending-import warning.' }
        foreach ($row in $rows) {
            $messages = @($row.statusMessages | ForEach-Object { $_.messages })
            if (!$messages.Count -or @($messages | Where-Object {
                $_ -notlike 'No files found are eligible for import in *'
            }).Count) { throw 'Different or additional import warning requires review.' }
        }
        $nzb = @($Snapshot.NzbHistory | Where-Object {
            @($_.Parameters | Where-Object { $_.Name -eq 'drone' -and $_.Value -eq $downloadId }).Count -eq 1
        })
        if ($nzb.Count -ne 1) { throw 'No unique NZBGet history record linked by download ID.' }
        $nzb = $nzb[0]
        if ($nzb.Status -notlike 'SUCCESS/*' -or $nzb.Category -ne 'tv' -or
            $nzb.UnpackStatus -notin @('SUCCESS', 'NONE') -or
            $nzb.ParStatus -notin @('SUCCESS', 'NONE') -or
            $nzb.MoveStatus -notin @('SUCCESS', 'NONE') -or
            $nzb.ScriptStatus -notin @('SUCCESS', 'NONE') -or
            $nzb.DeleteStatus -ne 'NONE' -or $nzb.MarkStatus -ne 'NONE') {
            throw 'NZBGet did not report an unqualified successful TV completion.'
        }
        if (@($Snapshot.NzbQueue | Where-Object {
            $_.NZBID -eq $nzb.NZBID -or @($_.Parameters | Where-Object {
                $_.Name -eq 'drone' -and $_.Value -eq $downloadId
            }).Count
        }).Count) { throw 'NZBGet still has this download or post-processing job active.' }

        foreach ($root in @($DownloadRoot, $LibraryRoot)) {
            $rootItem = Get-Item -LiteralPath $root -Force -ErrorAction Stop
            if (!$rootItem.PSIsContainer) { throw 'Approved root is not a directory.' }
            # A missing/offline/inaccessible drive must never look like an empty download.
            [void][IO.Directory]::GetFileSystemEntries($rootItem.FullName)
        }
        if ((Test-WatchdogChildPath $DownloadRoot $LibraryRoot) -or
            (Test-WatchdogChildPath $LibraryRoot $DownloadRoot) -or
            (Get-WatchdogLocalPath $DownloadRoot) -eq (Get-WatchdogLocalPath $LibraryRoot)) {
            throw 'Download and library roots must be separate.'
        }
        $outputPath = Get-WatchdogLocalPath $rows[0].outputPath
        $nzbPath = if ($nzb.FinalDir) { $nzb.FinalDir } else { $nzb.DestDir }
        if ($outputPath -ne (Get-WatchdogLocalPath $nzbPath) -or
            @($rows | Where-Object { (Get-WatchdogLocalPath $_.outputPath) -ne $outputPath }).Count) {
            throw 'Sonarr and NZBGet disagree about the output folder.'
        }
        Assert-WatchdogPath $outputPath $DownloadRoot
        if (Test-Path -LiteralPath $outputPath -ErrorAction Stop) {
            $remaining = @(Get-ChildItem -LiteralPath $outputPath -Recurse -Force -ErrorAction Stop)
            if (@($remaining | Where-Object {
                !$_.PSIsContainer -or ($_.Attributes -band [IO.FileAttributes]::ReparsePoint)
            }).Count) { throw 'Download folder still contains files or reparse points; manual review needed.' }
        }

        $history = @($Snapshot.History | Where-Object { $_.downloadId -eq $downloadId })
        $grabs = @($history | Where-Object { $_.eventType -eq 'grabbed' })
        if (!$grabs.Count -or @($grabs | Where-Object { $_.data.releaseType -ne 'SeasonPack' }).Count) {
            throw 'No season-pack grab history for this download.'
        }
        $seriesIds = @($grabs.seriesId | Sort-Object -Unique)
        if ($seriesIds.Count -ne 1 -or $seriesIds[0] -ne $Snapshot.Series.id) { throw 'Ambiguous series history.' }
        $expectedIds = @($grabs.episodeId | Sort-Object -Unique)
        $episodes = @($Snapshot.Episodes | Where-Object { $_.id -in $expectedIds })
        $seasons = @($episodes.seasonNumber | Sort-Object -Unique)
        if ($episodes.Count -ne $expectedIds.Count -or $seasons.Count -ne 1 -or $seasons[0] -lt 1) {
            throw 'Expected episode identities changed or span multiple seasons.'
        }
        $imported = @()
        $missing = @()
        foreach ($episode in $episodes) {
            $latest = $history | Where-Object { $_.episodeId -eq $episode.id } |
                Sort-Object { [DateTimeOffset]$_.date } -Descending | Select-Object -First 1
            if ($latest.eventType -eq 'downloadFolderImported') {
                if (!$episode.hasFile -or $episode.episodeFileId -ne [int]$latest.data.fileId) {
                    throw 'An imported episode is missing or has since been replaced.'
                }
                $files = @($Snapshot.EpisodeFiles | Where-Object { $_.id -eq $episode.episodeFileId })
                if ($files.Count -ne 1) { throw 'Imported file identity is ambiguous.' }
                $file = $files[0]
                $path = Get-WatchdogLocalPath (Join-Path $Snapshot.Series.path $file.relativePath)
                Assert-WatchdogPath $path $LibraryRoot
                if ($path -ne (Get-WatchdogLocalPath $latest.data.importedPath)) {
                    throw 'Current library path no longer matches this download import.'
                }
                $diskFile = Get-Item -LiteralPath $path -Force -ErrorAction Stop
                if ($diskFile.PSIsContainer -or $diskFile.Length -le 0 -or $diskFile.Length -ne [long]$file.size) {
                    throw 'Imported library file is absent, empty, or has a different size.'
                }
                $imported += [pscustomobject]@{
                    EpisodeId = $episode.id; FileId = $file.id; Path = $path
                    Size = $diskFile.Length; WriteTime = $diskFile.LastWriteTimeUtc.ToString('o')
                    ImportedAt = ([DateTimeOffset]$latest.date).ToUniversalTime().ToString('o')
                }
            } elseif ($latest.eventType -eq 'grabbed' -and !$episode.hasFile) {
                $missing += $episode.id
            } else { throw 'Episode history has another outcome; manual review needed.' }
        }
        if (!$imported.Count -or !$missing.Count) { throw 'Not a partially imported season pack.' }
        $signature = @($downloadId, [string]$nzb.NZBID, $outputPath,
            ($imported | Sort-Object EpisodeId | ConvertTo-Json -Compress), ($missing | Sort-Object | ConvertTo-Json -Compress)) -join '|'
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $fingerprint = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($signature))).Replace('-', '') }
        finally { $sha.Dispose() }
        return [pscustomobject]@{
            Eligible = $true; Reason = 'Successful partial season pack, verified imports, empty source.'
            DownloadId = $downloadId; Fingerprint = $fingerprint; ImportedFiles = $imported
            MissingEpisodeIds = $missing; LastImportUtc = @($imported.ImportedAt | Sort-Object)[-1]
        }
    } catch {
        # No server responses, URLs, or credentials enter output on a failed check.
        return [pscustomobject]@{ Eligible = $false; Reason = $_.Exception.Message }
    }
}

function Get-SonarrObservation {
    param($Candidate, $Previous, [DateTimeOffset]$Now, [int]$MinimumAgeMinutes = 60)
    $first = $Now
    $count = 1
    if ($Previous -and $Previous.Fingerprint -eq $Candidate.Fingerprint) {
        $oldFirst = [DateTimeOffset]$Previous.FirstSeenUtc
        $oldLast = [DateTimeOffset]$Previous.LastSeenUtc
        if ($oldFirst -le $oldLast -and $oldLast -le $Now -and $oldFirst -le $Now) {
            $first = $oldFirst
            $count = [int]$Previous.Observations + 1
        }
    }
    return [pscustomobject]@{
        Fingerprint = $Candidate.Fingerprint; FirstSeenUtc = $first.ToUniversalTime().ToString('o')
        LastSeenUtc = $Now.ToUniversalTime().ToString('o'); Observations = $count
        Ready = ($count -ge 2 -and ($Now - $first).TotalMinutes -ge $MinimumAgeMinutes -and
            ($Now - [DateTimeOffset]$Candidate.LastImportUtc).TotalMinutes -ge $MinimumAgeMinutes)
    }
}

Export-ModuleMember -Function Get-SonarrImportCandidate, Get-SonarrObservation
