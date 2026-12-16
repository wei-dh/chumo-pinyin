# Probe the existing per-session pipe without sending an input request.
if (!('ChumoPipePeer' -as [type])) {
    Add-Type -TypeDefinition @'
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
public static class ChumoPipePeer {
    [DllImport("kernel32.dll")]
    static extern bool GetNamedPipeServerProcessId(SafePipeHandle handle, out uint id);
    public static uint Find(int session, int timeout) {
        using (var pipe = new NamedPipeClientStream(".", "ChumoPinyin.040." + session,
            PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Anonymous)) {
            try {
                pipe.Connect(timeout);
                uint id;
                if (GetNamedPipeServerProcessId(pipe.SafePipeHandle, out id)) return id;
            } catch (System.TimeoutException) { }
              catch (IOException) { }
            return 0;
        }
    }
}
'@
}

function Get-ChumoRunningHost([int]$TimeoutMs = 2000) {
    # The one-instance pipe may still be disconnecting the startup probe or
    # serving a key. Retry a missing peer, never accept a different path.
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $processId = [ChumoPipePeer]::Find($session, 500)
        if ($processId) {
            $path = (Get-Process -Id $processId -ErrorAction SilentlyContinue).Path
            if ($path) { return $path }
        }
        Start-Sleep -Milliseconds 80
    } while ($timer.ElapsedMilliseconds -lt $TimeoutMs)
}

function Start-ChumoHost([string]$Program) {
    $directory = Split-Path -Parent $Program
    $service = Start-Process -FilePath $Program -WorkingDirectory $directory -ArgumentList '--service' -WindowStyle Hidden -PassThru
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!$service.HasExited -and $timer.Elapsed.TotalSeconds -lt 45) {
        if ([ChumoPipePeer]::Find($service.SessionId, 300) -eq $service.Id) { return }
    }
    throw "初墨服务未就绪 $Program"
}

function Stop-ChumoHost([string]$Program) {
    $stop = Start-Process -FilePath $Program -ArgumentList '--stop' -WindowStyle Hidden -Wait -PassThru
    if ($stop.ExitCode) { throw '初墨仍在使用中。请先选词或按 Esc 结束拼音，再运行安装程序。' }
}

function Get-ChumoPreviousHost([string]$Base) {
    # Only a previous machine registration common to both clients is eligible.
    $key = 'SOFTWARE\Classes\CLSID\{042f8bc1-b3b2-4994-8f22-9ffba636c287}\InprocServer32'
    $bitsList = if ([Environment]::Is64BitOperatingSystem) { 32,64 } else { 32 }
    $folder = $null
    foreach ($bits in $bitsList) {
        $machine = [Microsoft.Win32.RegistryKey]::OpenBaseKey('LocalMachine', "Registry$bits")
        $server = $machine.OpenSubKey($key)
        try {
            if (!$server) { return }
            $old = $server.GetValue('PreviousProcessor')
            if (!$old -or (Split-Path -Leaf $old) -ne "Chumo$bits.dll") { return }
            $dir = Split-Path -Parent $old
            if (($folder -and $dir -ne $folder) -or (Split-Path -Parent $dir) -ne $Base -or
                (Split-Path -Leaf $dir) -notmatch '^[0-9]+\.[0-9]+\.[0-9]+$') { return }
            $folder = $dir
        } finally {
            if ($server) { $server.Dispose() }
            $machine.Dispose()
        }
    }
    $program = Join-Path $folder 'Chumo.exe'
    foreach ($path in $Base,$folder,$program) {
        if (!(Test-Path -LiteralPath $path) -or
            ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { return }
    }
    return $program
}
