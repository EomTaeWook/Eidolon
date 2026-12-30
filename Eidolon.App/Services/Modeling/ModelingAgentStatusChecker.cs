using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Eidolon.App.Models.Modeling;
using Eidolon.Core.Infrastructure;
using Eidolon.Modeling;

namespace Eidolon.App.Services
{
    public class ModelingAgentStatusChecker
    {
        private const int MaximumOutputLength = 8192;
        private readonly ProcessRunner _processRunner;

        public ModelingAgentStatusChecker(ProcessRunner processRunner)
        {
            _processRunner = processRunner;
        }

        public async Task<ModelingAgentStatus> CheckAsync(ModelingAgent agent, string executablePath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(executablePath) == false)
            {
                return ModelingAgentStatus.Missing;
            }
            string[] arguments = new string[] { "login", "status" };
            if (agent == ModelingAgent.Claude)
            {
                arguments = new string[] { "auth", "status" };
            }
            try
            {
                ProcessStartInfo startInfo = _processRunner.CreateStartInfo(executablePath, arguments, Path.GetTempPath());
                var result = await RunStatusProcessAsync(startInfo, cancellationToken);
                return GetAgentStatus(agent, result.ExitCode, result.StandardOutput, result.StandardError);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested == true)
            {
                throw;
            }
            catch (TimeoutException)
            {
                return ModelingAgentStatus.TimedOut;
            }
            catch (Exception)
            {
                return ModelingAgentStatus.Failed;
            }
        }

        private ModelingAgentStatus GetAgentStatus(ModelingAgent agent, int exitCode, string standardOutput, string standardError)
        {
            if (exitCode == 0)
            {
                return ModelingAgentStatus.Ready;
            }
            if (IsUnsupportedCommand(standardOutput) == true)
            {
                return ModelingAgentStatus.UnsupportedCommand;
            }
            if (IsUnsupportedCommand(standardError) == true)
            {
                return ModelingAgentStatus.UnsupportedCommand;
            }
            if (exitCode == 1)
            {
                if (agent == ModelingAgent.Codex)
                {
                    if (standardError.Trim().Equals("Not logged in", StringComparison.Ordinal) == true)
                    {
                        return ModelingAgentStatus.LoginRequired;
                    }
                }
                if (agent == ModelingAgent.Claude)
                {
                    if (IsClaudeLoggedOut(standardOutput) == true)
                    {
                        return ModelingAgentStatus.LoginRequired;
                    }
                }
            }
            return ModelingAgentStatus.Failed;
        }

        private async Task<(int ExitCode, string StandardOutput, string StandardError)> RunStatusProcessAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using CancellationTokenSource timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCancellation.CancelAfter(TimeSpan.FromSeconds(8));
            using Process process = new Process();
            using WindowsProcessLifetime processLifetime = new WindowsProcessLifetime(true);
            Task<string> standardOutputTask = Task.FromResult(string.Empty);
            Task<string> standardErrorTask = Task.FromResult(string.Empty);
            try
            {
                process.StartInfo = startInfo;
                process.StartInfo.RedirectStandardInput = true;
                if (process.Start() == false)
                {
                    throw new InvalidOperationException("Status process could not start.");
                }
                processLifetime.Attach(process);
                process.StandardInput.Close();
                standardOutputTask = ReadStatusOutputAsync(process.StandardOutput, timeoutCancellation.Token);
                standardErrorTask = ReadStatusOutputAsync(process.StandardError, timeoutCancellation.Token);
                await process.WaitForExitAsync(timeoutCancellation.Token);
                string[] output = await Task.WhenAll(standardOutputTask, standardErrorTask);
                cancellationToken.ThrowIfCancellationRequested();
                return (process.ExitCode, output[0], output[1]);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested == true)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException("Status query timed out.");
            }
            finally
            {
                timeoutCancellation.Cancel();
                processLifetime.Dispose();
                StopStatusProcess(process);
                try
                {
                    await Task.WhenAll(standardOutputTask, standardErrorTask);
                }
                catch (Exception)
                {
                }
            }
        }

        private async Task<string> ReadStatusOutputAsync(StreamReader reader, CancellationToken cancellationToken)
        {
            char[] buffer = new char[1024];
            StringBuilder output = new StringBuilder();
            while (true)
            {
                int length = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
                if (length == 0)
                {
                    return output.ToString();
                }
                if (output.Length + length > MaximumOutputLength)
                {
                    throw new InvalidDataException("Status output exceeded the limit.");
                }
                output.Append(buffer, 0, length);
            }
        }

        private bool IsUnsupportedCommand(string output)
        {
            foreach (string marker in new string[] { "unrecognized subcommand", "unknown command", "unknown option", "unexpected argument" })
            {
                if (output.Contains(marker, StringComparison.OrdinalIgnoreCase) == true)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsClaudeLoggedOut(string output)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(output);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return false;
                }
                if (document.RootElement.TryGetProperty("authMethod", out JsonElement authenticationMethod) == false)
                {
                    return false;
                }
                if (authenticationMethod.ValueKind != JsonValueKind.String)
                {
                    return false;
                }
                return authenticationMethod.GetString() == "none";
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private void StopStatusProcess(Process process)
        {
            try
            {
                if (process.HasExited == false)
                {
                    process.Kill(true);
                }
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }
    }
}
