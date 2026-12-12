param (
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Source,

    [Parameter(Mandatory = $true, Position = 1)]
    [string]$Target
)

[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

# Проверяем, существует ли исходная папка
if (-not (Test-Path -Path $Source -PathType Container)) {
    Write-Error "Исходная папка не найдена: $Source"
    exit 1
}

# Проверяем, установлена ли утилита assembly-publicizer
if (-not (Get-Command "assembly-publicizer" -ErrorAction SilentlyContinue)) {
    Write-Error "Утилита 'assembly-publicizer' не найдена. Установите её командой: dotnet tool install -g BepInEx.AssemblyPublicizer.Cli"
    exit 1
}

# Создаём целевую папку, если её ещё нет
$null = New-Item -ItemType Directory -Force -Path $Target

# Получаем только .dll файлы в корне $Source (без захода в подпапки)
$dllFiles = Get-ChildItem -Path $Source -Filter "*.dll" -File

if ($dllFiles.Count -eq 0) {
    Write-Warning "В папке '$Source' не найдено .dll файлов."
    exit 0
}

foreach ($file in $dllFiles) {
    $outPath = Join-Path -Path $Target -ChildPath $file.Name
    
    # Пропускаем, если целевой файл уже существует и новее исходного
    if ((Test-Path $outPath) -and ((Get-Item $outPath).LastWriteTime -ge $file.LastWriteTime)) {
        continue
    }
	
    Write-Host "Обработка: $($file.Name) -> $outPath" -ForegroundColor Cyan
    assembly-publicizer $file.FullName --strip-only -o $outPath
}

Write-Host "Готово! Обработано файлов: $($dllFiles.Count)" -ForegroundColor Green