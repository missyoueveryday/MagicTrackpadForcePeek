param(
    [ValidateSet("Install", "Uninstall", "Status")]
    [string]$Action = "Status"
)

$regPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$valName = "TrackpadForcePeek"
$exePath = Join-Path $PSScriptRoot "TrackpadForcePeek.exe"

switch ($Action) {
    "Install" {
        Set-ItemProperty -Path $regPath -Name $valName -Value "`"$exePath`""
        Write-Host "已添加到开机无感自启：$exePath" -ForegroundColor Green
    }
    "Uninstall" {
        Remove-ItemProperty -Path $regPath -Name $valName -ErrorAction SilentlyContinue
        Get-Process TrackpadForcePeek -ErrorAction SilentlyContinue | Stop-Process -Force
        Write-Host "已移除开机自启并停止后台进程。" -ForegroundColor Yellow
    }
    "Status" {
        $v = (Get-ItemProperty -Path $regPath -Name $valName -ErrorAction SilentlyContinue).$valName
        $p = Get-Process TrackpadForcePeek -ErrorAction SilentlyContinue
        Write-Host "开机自启: $(if ($v) { $v } else { '未设置' })"
        Write-Host "运行状态: $(if ($p) { "运行中 (PID=$($p.Id))" } else { '未运行' })"
    }
}
