using System.Diagnostics;
using System.Text;

namespace FoxOffice.Core;

public sealed record ToolResult(int ExitCode, string StandardOutput, string StandardError)
{
    public void EnsureSuccess()
    {
        if (ExitCode != 0) throw new InvalidOperationException(string.IsNullOrWhiteSpace(StandardError) ? $"Tool exited with {ExitCode}." : StandardError.Trim());
    }
}
public static class ToolRunner
{
    public static async Task<ToolResult> RunAsync(string executable, IEnumerable<string> arguments, string? standardInput = null, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(executable)) throw new FileNotFoundException("Required FoxOffice security component was not found.", executable);
        var start = new ProcessStartInfo { FileName = executable, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = standardInput is not null };
        foreach (string arg in arguments) start.ArgumentList.Add(arg);
        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        if (!process.Start()) throw new InvalidOperationException("Could not start security component.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        Task<string> stdout = ReadBoundedAsync(process.StandardOutput, timeout.Token);
        Task<string> stderr = ReadBoundedAsync(process.StandardError, timeout.Token);
        try
        {
            if (standardInput is not null) { try { await process.StandardInput.WriteAsync(standardInput.AsMemory(), timeout.Token); await process.StandardInput.FlushAsync(timeout.Token); } catch (IOException) { } finally { process.StandardInput.Close(); } }
            await process.WaitForExitAsync(timeout.Token); return new ToolResult(process.ExitCode, await stdout, await stderr);
        }
        catch
        {
            try { if (!process.HasExited) process.Kill(true); } catch (InvalidOperationException) { }
            try { await process.WaitForExitAsync(CancellationToken.None); } catch (InvalidOperationException) { }
            try { await stdout; await stderr; } catch { }
            throw;
        }
    }
    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        var result = new StringBuilder(); char[] buffer = new char[4096]; long total = 0;
        while (true)
        {
            int count = await reader.ReadAsync(buffer.AsMemory(), token);
            if (count == 0) break;
            total += count; if (total > 4 * 1024 * 1024) throw new InvalidDataException("Security component output exceeded 4 MiB.");
            if (result.Length < 65536) result.Append(buffer, 0, Math.Min(count, 65536 - result.Length));
        }
        return result.ToString();
    }
}
