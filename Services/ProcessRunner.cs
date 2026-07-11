using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace colats.Services;

public interface IBackendAvailabilityService
{
    bool IsNvFlashAvailable();
    bool IsAmdVbFlashAvailable();
}

public class ProcessRunner : IProcessRunner, IBackendAvailabilityService
{
    private readonly IOperationLogService _logService;

    /// <summary>
    /// Default timeout for external process execution.
    /// Prevents the app from hanging forever if a tool deadlocks.
    /// </summary>
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    public ProcessRunner(IOperationLogService logService)
    {
        _logService = logService;
    }

    public bool IsNvFlashAvailable()
    {
        try
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash.exe")) || 
                   File.Exists(Path.Combine(baseDir, @"Tools\nvflash\nvflash64.exe"));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public bool IsAmdVbFlashAvailable()
    {
        try
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            return File.Exists(Path.Combine(baseDir, @"Tools\amdvbflash\amdvbflash.exe"));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public async Task<(int exitCode, string stdout, string stderr)> RunAsync(string fileName, string arguments, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default)
    {
        // Pre-flight: check that the executable exists.
        if (!File.Exists(fileName))
        {
            var msg = $"Executable not found: {fileName}";
            _logService.LogError(msg);
            return (-1, "", msg);
        }

        _logService.LogInfo($"Executing: {fileName} {arguments}");

        // NVFlash (and similar tools) load kernel drivers via the Windows Service Control Manager.
        // They require a real console environment to do so successfully.
        // Running them directly with RedirectStandardOutput=true gives them a pipe-backed "console"
        // which causes driver initialisation to fail with ERROR_ACCESS_DENIED (0x00000005).
        //
        // Solution: wrap in cmd.exe, which allocates a real console session (kept invisible via
        // WindowStyle.Hidden). NVFlash inherits that real console and can load its driver.
        // cmd.exe's own stdout/stderr are redirected so we still capture all output text.
        var workDir = Path.GetDirectoryName(fileName) ?? string.Empty;
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = workDir
        };

        Process? process = null;
        try
        {
            process = new Process { StartInfo = startInfo };
            var stdoutBuilder = new StringBuilder();
            var stderrBuilder = new StringBuilder();

            process.OutputDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    stdoutBuilder.AppendLine(e.Data);
                    onOutputLine?.Invoke(e.Data);
                }
            };

            process.ErrorDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    stderrBuilder.AppendLine(e.Data);
                    onOutputLine?.Invoke(e.Data);
                }
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            // Auto-answer "Y" to all confirmation prompts
            var autoConfirmTask = Task.Run(async () =>
            {
                try
                {
                    while (!process.HasExited && !cancellationToken.IsCancellationRequested)
                    {
                        await Task.Delay(200, cancellationToken);
                        if (!process.HasExited)
                        {
                            try
                            {
                                await process.StandardInput.WriteLineAsync("Y");
                                await process.StandardInput.FlushAsync(cancellationToken);
                            }
                            catch { break; }
                        }
                    }
                }
                catch { /* Process exited or cancelled */ }
            });

            // Combine user cancellation with a timeout so we never hang forever.
            using var timeoutCts = new CancellationTokenSource(DefaultTimeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            try
            {
                await process.WaitForExitAsync(linkedCts.Token);
            }
            catch (OperationCanceledException)
            {
                TryKillProcess(process, fileName);

                if (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    _logService.LogError($"Process {fileName} timed out after {DefaultTimeout.TotalSeconds}s and was killed.");
                    return (-1, stdoutBuilder.ToString(), $"Process timed out after {DefaultTimeout.TotalSeconds}s.");
                }

                _logService.LogWarning($"Process {fileName} was cancelled by the user.");
                return (-1, stdoutBuilder.ToString(), "Operation cancelled.");
            }

            // Close stdin so the process knows no more input is coming
            try { process.StandardInput.Close(); } catch { /* already closed */ }

            // Wait for auto-confirm task to finish
            try { await autoConfirmTask.WaitAsync(TimeSpan.FromSeconds(2)); } catch { /* timeout */ }

            var stdout = stdoutBuilder.ToString();
            var stderr = stderrBuilder.ToString();

            if (process.ExitCode == 0)
                _logService.LogInfo($"Completed {fileName} with exit code 0.");
            else
                _logService.LogWarning($"Process {fileName} exited with code {process.ExitCode}. Stderr: {stderr}");

            return (process.ExitCode, stdout, stderr);
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            // Specific: file exists but can't be executed (permissions, not a valid PE, etc.)
            _logService.LogError($"Cannot execute {fileName}: {ex.Message} (NativeErrorCode: {ex.NativeErrorCode})");
            return (-1, "", $"Cannot execute: {ex.Message}");
        }
        catch (Exception ex)
        {
            _logService.LogError($"Failed to run process {fileName}: {ex.GetType().Name}: {ex.Message}");
            return (-1, "", ex.Message);
        }
        finally
        {
            process?.Dispose();
        }
    }

    private void TryKillProcess(Process process, string fileName)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                _logService.LogWarning($"Killed process {fileName} (PID {process.Id}).");
            }
        }
        catch (Exception ex)
        {
            _logService.LogError($"Failed to kill process {fileName}: {ex.Message}");
        }
    }
}
