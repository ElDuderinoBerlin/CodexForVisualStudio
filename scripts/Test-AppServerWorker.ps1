param(
    [Parameter(Mandatory = $true)]
    [string]$WorkerPath
)

$ErrorActionPreference = 'Stop'
$worker = (Resolve-Path -LiteralPath $WorkerPath).Path
$shell = (Get-Process -Id $PID).Path
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$root = Join-Path $temp ('codex-app-server-check-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
$process = $null
$suggestionProcess = $null
$cancelledSuggestionProcess = $null
$suggestionChild = $null
$fixtureProcesses = @()

function Read-LineWithTimeout([IO.StreamReader]$Stream) {
    $read = $Stream.ReadLineAsync()
    if (!$read.Wait(10000)) { throw 'The worker did not forward a protocol line.' }
    return $read.GetAwaiter().GetResult()
}

try {
    $fixture = Join-Path $root 'simulated app server.ps1'
    @'
param([string]$Caption)
[Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$shell = (Get-Process -Id $PID).Path
$descendant = Start-Process -FilePath $shell -ArgumentList @('-NoProfile','-Command','Start-Sleep -Seconds 30') -WindowStyle Hidden -PassThru
[Console]::Error.WriteLine('app-server stderr')
[Console]::WriteLine((@{method='fixture/ready'; params=@{server=$PID; descendant=$descendant.Id}} | ConvertTo-Json -Compress))
while ($line = [Console]::ReadLine()) {
    $request = $line | ConvertFrom-Json
    [Console]::WriteLine((@{id=$request.id; result=@{
        value=$request.params.value; caption=$Caption; marker=$env:CODEX_TEST_MARKER; cwd=[Environment]::CurrentDirectory
    }} | ConvertTo-Json -Compress))
}
'@ | Set-Content -LiteralPath $fixture -Encoding ascii

    $start = [Diagnostics.ProcessStartInfo]::new($worker, 'app-server')
    $start.WorkingDirectory = $root
    $start.CreateNoWindow = $true
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.EnvironmentVariables['DOTNET_ROOT'] = (Join-Path $root 'no-dotnet-installed')
    $start.EnvironmentVariables['DOTNET_ROOT_X64'] = $start.EnvironmentVariables['DOTNET_ROOT']
    $process = [Diagnostics.Process]::Start($start)
    $process.StandardInput.WriteLine((@{
        fileName = $shell
        arguments = '-NoProfile -File "' + $fixture + '" -Caption "arg with spaces"'
        environment = @{ CODEX_TEST_MARKER = 'child only' }
    } | ConvertTo-Json -Compress))

    $ready = Read-LineWithTimeout $process.StandardOutput | ConvertFrom-Json
    if ($ready.method -ne 'fixture/ready') { throw 'The worker did not relay the server notification.' }
    $fixtureProcesses = @(Get-Process -Id $ready.params.server, $ready.params.descendant)
    if ((Read-LineWithTimeout $process.StandardError) -ne 'app-server stderr') { throw 'The worker did not relay stderr.' }
    $marker = 'Gr' + [char]0xFC + [char]0xDF + 'e'
    $request = @{id=17; method='fixture/echo'; params=@{value=$marker}} | ConvertTo-Json -Compress -EscapeHandling EscapeNonAscii
    $process.StandardInput.WriteLine($request)
    $reply = Read-LineWithTimeout $process.StandardOutput | ConvertFrom-Json
    if ($reply.id -ne 17 -or $reply.result.value -cne $marker -or $reply.result.caption -ne 'arg with spaces' -or
        $reply.result.marker -ne 'child only' -or $reply.result.cwd -ne $root) {
        throw 'The worker changed an argument, environment value, working directory or protocol field.'
    }

    $process.StandardInput.Close()
    if (!$process.WaitForExit(8000) -or $process.ExitCode -ne 0) { throw 'The worker did not exit cleanly after host stdin closed.' }
    foreach ($fixtureProcess in $fixtureProcesses) {
        if (!$fixtureProcess.WaitForExit(3000)) { throw 'Closing host stdin left part of the app-server process tree running.' }
    }
    Write-Output 'APP_SERVER_WORKER_TEST=PASS'

    $suggestionFixture = Join-Path $root 'simulated suggestion.ps1'
    @'
param([string]$PidFile)
[Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$promptText = [Console]::In.ReadToEnd()
if ($PidFile) {
    [IO.File]::WriteAllText($PidFile, [string]$PID)
    Start-Sleep -Seconds 30
}
[Console]::WriteLine((@{type='item.completed'; item=@{type='reasoning'; text='not the suggestion'}} | ConvertTo-Json -Compress))
[Console]::WriteLine((@{type='item.completed'; item=@{type='agent_message'; text=$promptText}} | ConvertTo-Json -Compress))
'@ | Set-Content -LiteralPath $suggestionFixture -Encoding ascii
    $suggestionStart = [Diagnostics.ProcessStartInfo]::new($worker, 'follow-up-suggestion')
    $suggestionStart.WorkingDirectory = $root
    $suggestionStart.CreateNoWindow = $true
    $suggestionStart.UseShellExecute = $false
    $suggestionStart.RedirectStandardInput = $true
    $suggestionStart.RedirectStandardOutput = $true
    $suggestionStart.StandardOutputEncoding = [Text.Encoding]::UTF8
    $suggestionProcess = [Diagnostics.Process]::Start($suggestionStart)
    $suggestionProcess.StandardInput.WriteLine((@{
        fileName = $shell
        arguments = '-NoProfile -File "' + $suggestionFixture + '"'
        prompt = $marker
        environment = @{}
    } | ConvertTo-Json -Compress -EscapeHandling EscapeNonAscii))
    $suggestion = Read-LineWithTimeout $suggestionProcess.StandardOutput | ConvertFrom-Json
    if ($suggestion -cne $marker -or !$suggestionProcess.WaitForExit(8000) -or $suggestionProcess.ExitCode -ne 0) {
        throw 'The worker did not return the final AI suggestion with intact UTF-8 prompt text.'
    }
    Write-Output 'FOLLOW_UP_SUGGESTION_WORKER_TEST=PASS'

    $pidFile = Join-Path $root 'suggestion-child.pid'
    $cancelledSuggestionProcess = [Diagnostics.Process]::Start($suggestionStart)
    $cancelledSuggestionProcess.StandardInput.WriteLine((@{
        fileName = $shell
        arguments = '-NoProfile -File "' + $suggestionFixture + '" -PidFile "' + $pidFile + '"'
        prompt = 'cancel this fixture'
        environment = @{}
    } | ConvertTo-Json -Compress))
    $deadline = [DateTime]::UtcNow.AddSeconds(5)
    while (!(Test-Path -LiteralPath $pidFile) -and [DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 50
    }
    if (!(Test-Path -LiteralPath $pidFile)) { throw 'The cancellable suggestion fixture did not start.' }
    $suggestionChild = Get-Process -Id ([int](Get-Content -LiteralPath $pidFile -Raw))
    $cancelledSuggestionProcess.StandardInput.Close()
    if (!$cancelledSuggestionProcess.WaitForExit(8000) -or !$suggestionChild.WaitForExit(3000)) {
        throw 'Cancelling the suggestion left its CLI process running.'
    }
    Write-Output 'FOLLOW_UP_SUGGESTION_CANCELLATION_TEST=PASS'
}
finally {
    if ($cancelledSuggestionProcess) {
        $cancelledSuggestionProcess.StandardInput.Close()
        if (!$cancelledSuggestionProcess.WaitForExit(8000)) { $cancelledSuggestionProcess.Kill() }
        $cancelledSuggestionProcess.Dispose()
    }
    if ($suggestionChild) {
        if (!$suggestionChild.HasExited) { $suggestionChild.Kill() }
        $suggestionChild.Dispose()
    }
    if ($suggestionProcess) {
        $suggestionProcess.StandardInput.Close()
        if (!$suggestionProcess.WaitForExit(8000)) { $suggestionProcess.Kill() }
        $suggestionProcess.Dispose()
    }
    if ($process) {
        $process.StandardInput.Close()
        if (!$process.WaitForExit(8000)) { $process.Kill() }
        $process.Dispose()
    }
    foreach ($fixtureProcess in $fixtureProcesses) {
        if (!$fixtureProcess.HasExited) { $fixtureProcess.Kill() }
        $fixtureProcess.Dispose()
    }
    $fixtureRoot = [IO.Path]::GetFullPath($root)
    if ((Split-Path -Parent $fixtureRoot).TrimEnd('\', '/') -eq $temp.TrimEnd('\', '/') -and
        (Split-Path -Leaf $fixtureRoot) -like 'codex-app-server-check-*') {
        Remove-Item -LiteralPath $fixtureRoot -Recurse -Force
    }
}
