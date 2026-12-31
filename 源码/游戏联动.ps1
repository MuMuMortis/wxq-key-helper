param(
    [ValidateSet('Install', 'Remove', 'Status')]
    [string]$Action = 'Status',
    [string]$ToolPath = (Join-Path (Split-Path -Parent $PSScriptRoot) '万象棋按键助手.exe'),
    [string]$LogPath
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
$sid = $identity.User.Value
$name = "WXQHelper-GameStarted-$sid"
$eventId = 6411
$subscriptionNamespace = 'root\subscription'
$filterName = "$name-Filter"
$consumerName = "$name-Log"

function Report([string]$Message) {
    if ($LogPath) { Add-Content -LiteralPath $LogPath -Value $Message -Encoding UTF8 }
    Write-Output $Message
}

function Get-WxqSubscriptions {
    $filter = Get-WmiObject -Namespace $subscriptionNamespace -Class __EventFilter -Filter "Name='$filterName'"
    $consumer = Get-WmiObject -Namespace $subscriptionNamespace -Class NTEventLogEventConsumer -Filter "Name='$consumerName'"
    $binding = Get-WmiObject -Namespace $subscriptionNamespace -Class __FilterToConsumerBinding |
        Where-Object { $_.Filter -like "*Name=`"$filterName`"" -and $_.Consumer -like "*Name=`"$consumerName`"" }
    return @{ Filter = $filter; Consumer = $consumer; Binding = $binding }
}

try {
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -and $Action -ne 'Status') {
        throw '启用或关闭游戏联动需要管理员权限。请在助手界面操作。'
    }

    if ($Action -eq 'Status') {
        $task = Get-ScheduledTask -TaskName $name -TaskPath '\' -ErrorAction SilentlyContinue
        if ($task -and $task.State -ne 'Disabled') { Report '已开启随游戏启动。' }
        else { Report '未开启随游戏启动。' }
        exit 0
    }

    $existing = Get-WxqSubscriptions
    if ($Action -eq 'Remove') {
        $existing.Binding | Where-Object { $_ } | Remove-WmiObject
        $existing.Consumer | Where-Object { $_ } | Remove-WmiObject
        $existing.Filter | Where-Object { $_ } | Remove-WmiObject
        $task = Get-ScheduledTask -TaskName $name -TaskPath '\' -ErrorAction SilentlyContinue
        if ($task) { Unregister-ScheduledTask -InputObject $task -Confirm:$false }
        if ([Diagnostics.EventLog]::SourceExists($name)) { [Diagnostics.EventLog]::DeleteEventSource($name) }
        Report '已关闭随游戏启动。'
        exit 0
    }

    $exe = (Get-Item -LiteralPath $ToolPath).FullName
    if (-not [IO.File]::Exists($exe) -or [IO.Path]::GetExtension($exe) -ne '.exe') {
        throw '找不到万象棋按键助手.exe。'
    }
    if (-not [Diagnostics.EventLog]::SourceExists($name)) {
        [Diagnostics.EventLog]::CreateEventSource($name, 'Application')
    }

    # Start from the signed-in desktop, using the helper's normal UAC path.
    $actionScript = @'
$ErrorActionPreference = 'Stop'
$session = [Diagnostics.Process]::GetCurrentProcess().SessionId
$game = Get-Process -Name WXQ -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session | Select-Object -First 1
if ($game) {
    Start-Process -FilePath '__HELPER_EXE__' -Verb RunAs -ArgumentList '--game-started'
}
'@
    $actionScript = $actionScript.Replace('__HELPER_EXE__', $exe.Replace("'", "''"))
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($actionScript))

    $scheduler = New-Object -ComObject 'Schedule.Service'
    $scheduler.Connect()
    $folder = $scheduler.GetFolder('\')
    $definition = $scheduler.NewTask(0)
    $definition.RegistrationInfo.Description = '王者万象棋进程启动后打开按键助手。'
    $definition.Principal.UserId = $sid
    $definition.Principal.LogonType = 3
    $definition.Principal.RunLevel = 0
    $definition.Settings.MultipleInstances = 2
    $definition.Settings.ExecutionTimeLimit = 'PT2M'
    $definition.Settings.DisallowStartIfOnBatteries = $false
    $definition.Settings.StopIfGoingOnBatteries = $false
    $trigger = $definition.Triggers.Create(0)
    $trigger.Subscription = "<QueryList><Query Id='0' Path='Application'><Select Path='Application'>*[System[Provider[@Name='$name'] and EventID=$eventId]]</Select></Query></QueryList>"
    $exec = $definition.Actions.Create(0)
    $exec.Path = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
    $exec.Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand $encoded"
    [void]$folder.RegisterTaskDefinition($name, $definition, 6, $sid, $null, 3, $null)

    if (-not $existing.Filter) {
        $existing.Filter = Set-WmiInstance -Namespace $subscriptionNamespace -Class __EventFilter -Arguments @{
            Name = $filterName
            EventNamespace = 'root\cimv2'
            QueryLanguage = 'WQL'
            Query = "SELECT * FROM Win32_ProcessStartTrace WHERE ProcessName = 'WXQ.exe' AND SessionID > 0"
        }
    }
    if (-not $existing.Consumer) {
        $existing.Consumer = Set-WmiInstance -Namespace $subscriptionNamespace -Class NTEventLogEventConsumer -Arguments @{
            Name = $consumerName
            SourceName = $name
            Category = [uint16]0
            EventID = [uint32]$eventId
            EventType = [uint32]4
            NumberOfInsertionStrings = [uint32]1
            InsertionStringTemplates = [string[]]@('王者万象棋进程已启动，进程号 %ProcessID%。')
        }
    }
    if (-not $existing.Binding) {
        [void](Set-WmiInstance -Namespace $subscriptionNamespace -Class __FilterToConsumerBinding -Arguments @{
            Filter = $existing.Filter.__RELPATH
            Consumer = $existing.Consumer.__RELPATH
        })
    }

    if (-not (Get-WxqSubscriptions).Binding) { throw '游戏启动事件未完成注册。' }
    Report '已开启随游戏启动。下次打开游戏时，助手会在系统托盘中启动。'
}
catch {
    Report ("游戏联动设置失败：" + $_.Exception.Message + " " + $_.InvocationInfo.PositionMessage)
    exit 1
}


