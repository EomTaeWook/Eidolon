using Eidolon.Core.Application;
using System.Diagnostics;
using System.Text;
using Dignus.Log;
using Eidolon.Core.Domain;

namespace Eidolon.Core.Infrastructure
{
    public class ProcessRunner
    {
        public ProcessRunner()
        {
        }
        public async Task RunAsync(string executable, IEnumerable<string> arguments, string workingDirectory, string logPath, CancellationToken cancellationToken, IReadOnlyDictionary<string, string> environment = null, Action<string> lineReceived = null, bool stopWithParent = false, string standardInput = null, Action<string> standardOutputReceived = null, Action<string> standardOutputChunkReceived = null)
        {
            ProcessStartInfo start = CreateStartInfo(executable, arguments, workingDirectory, environment);
            if (standardInput != null)
            {
                start.RedirectStandardInput = true;
                start.StandardInputEncoding = new UTF8Encoding(false);
            }
            using Process process = new() { StartInfo = start };
            using ProcessLogFile log = new(logPath);
            using SemaphoreSlim logGate = new(1, 1);
            using WindowsProcessLifetime parentLifetime = new(stopWithParent);
            cancellationToken.ThrowIfCancellationRequested();
            if (process.Start() == false)
            {
                throw new StudioException(StudioMessageCode.ProcessStartFailed);
            }
            Task stdout = Task.CompletedTask;
            Task stderr = Task.CompletedTask;
            try
            {
                parentLifetime.Attach(process);
                LogHelper.Info($"Process started: {Path.GetFileName(executable)}. Log: {logPath}");
                stdout = ReadAsync(process.StandardOutput, true);
                stderr = ReadAsync(process.StandardError, false);
                if (standardInput != null)
                {
                    await process.StandardInput.WriteAsync(standardInput.AsMemory(), cancellationToken).ConfigureAwait(false);
                    process.StandardInput.Close();
                }
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
                parentLifetime.Dispose();
                await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (process.ExitCode != 0)
                {
                    throw new StudioException(StudioMessageCode.ProcessFailed, process.ExitCode, logPath);
                }
            }
            finally
            {
                parentLifetime.Dispose();
                if (process.HasExited == false)
                {
                    try
                    {
                        process.Kill(true);
                    }
                    catch (InvalidOperationException) when (process.HasExited == true)
                    {
                    }
                    await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                }
                await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            }

            async Task ReadAsync(StreamReader reader, bool isStandardOutput)
            {
                char[] buffer = new char[1024];
                StringBuilder pending = new();
                try
                {
                    int count;
                    while ((count = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        if (isStandardOutput == true)
                        {
                            if (standardOutputChunkReceived != null)
                            {
                                standardOutputChunkReceived.Invoke(new string(buffer, 0, count));
                            }
                        }
                        for (int index = 0; index < count; index++)
                        {
                            char character = buffer[index];
                            bool isLineEnd = character == '\r';
                            if (character == '\n')
                            {
                                isLineEnd = true;
                            }
                            if (isLineEnd == true)
                            {
                                if (pending.Length > 0)
                                {
                                    await ReportLineAsync(pending.ToString(), isStandardOutput).ConfigureAwait(false);
                                    pending.Clear();
                                }
                            }
                            else
                            {
                                pending.Append(character);
                                if (pending.Length >= 8192)
                                {
                                    await ReportLineAsync(pending.ToString(), isStandardOutput).ConfigureAwait(false);
                                    pending.Clear();
                                }
                            }
                        }
                    }
                    if (pending.Length > 0)
                    {
                        await ReportLineAsync(pending.ToString(), isStandardOutput).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested == true)
                {
                }
            }

            async Task ReportLineAsync(string line, bool isStandardOutput)
            {
                await logGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    log.WriteLine(line);
                }
                finally
                {
                    logGate.Release();
                }
                if (lineReceived != null)
                {
                    lineReceived.Invoke(line);
                }
                if (isStandardOutput == true)
                {
                    if (standardOutputReceived != null)
                    {
                        standardOutputReceived.Invoke(line);
                    }
                }
            }
        }

        public ProcessStartInfo CreateStartInfo(string executable, IEnumerable<string> arguments,
            string workingDirectory, IReadOnlyDictionary<string, string> environment = null)
        {
            ProcessStartInfo start = new()
            {
                FileName = executable,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }
            start.Environment["PYTHONUTF8"] = "1";
            start.Environment["PYTHONUNBUFFERED"] = "1";
            if (environment != null)
            {
                foreach (KeyValuePair<string, string> entry in environment)
                {
                    start.Environment[entry.Key] = entry.Value;
                }
            }
            return start;
        }
    }
}
