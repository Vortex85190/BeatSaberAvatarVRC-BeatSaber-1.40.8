param(
    [string]$BeatSaberDir = "D:\steam\steamapps\common\Beat Saber",
    [int]$MaxLines = 50
)

$logsDir = Join-Path $BeatSaberDir "Logs"
if (-not (Test-Path $logsDir)) {
    Write-Host "Dossier Logs introuvable : $logsDir" -ForegroundColor Red
    exit 1
}

$latest = Get-ChildItem $logsDir -Filter "*.log" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $latest) {
    Write-Host "Aucun fichier .log trouve dans $logsDir" -ForegroundColor Yellow
    exit 0
}

Write-Host "=== Latest Beat Saber Log: $($latest.Name) ($($latest.LastWriteTime)) ===" -ForegroundColor Cyan

Write-Host "`n--- VRC2BeatSaber Events ---" -ForegroundColor Green
$vrcLines = (Select-String -Path $latest.FullName -Pattern "VRC2BeatSaber" -ErrorAction SilentlyContinue).Line |
    Where-Object { $_ -notmatch "Adding info for|yt-dlp\(" }
if ($vrcLines) {
    $vrcLines | Select-Object -Last $MaxLines
} else {
    Write-Host "  (Aucune ligne VRC2BeatSaber)" -ForegroundColor DarkYellow
}

Write-Host "`n--- Critical / Exception Lines (filtered) ---" -ForegroundColor Yellow
$errLines = (Select-String -Path $latest.FullName -Pattern "VRC2BeatSaber.*(ERROR|CRITICAL|WARN|Exception)|ZenjectException|NullReferenceException" -ErrorAction SilentlyContinue).Line
if ($errLines) {
    $errLines | Select-Object -Last 25
} else {
    Write-Host "  Aucune erreur critique VRC2BeatSaber." -ForegroundColor Green
}
