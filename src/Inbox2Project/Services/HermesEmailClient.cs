using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Inbox2Project.Models;

namespace Inbox2Project.Services;

/// Each question uses a private, single-use loopback host. Only the caller's
/// bounded history is carried forward; never forward Outlook IDs or attachments.
public static class HermesEmailClient
{
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string Script = Path.Combine(Local, "HermesProof", "integration", "Proof.ps1");
    private static readonly string Shell = Path.Combine(Local, "Programs", "PowerShell", "7", "pwsh.exe");
    public static bool Installed => File.Exists(Script) && File.Exists(Shell);

    public static string Request(OutlookItemSelection mail, string question, string? context, string? history)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        if (question.Length > 3000 || context?.Length > 6000)
            throw new InvalidOperationException("Shorten the question or choose a shorter context (6,000 characters maximum).");
        var text = new {
            hasEmail = mail.ItemType == OutlookItemType.MailItem,
            mail.Subject, mail.Sender, mail.ReceivedAt,
            body = mail.BodyText.Length <= 9500 ? mail.BodyText : mail.BodyText[..9500] + "\n[Thread truncated]",
            history
        };
        var json = JsonSerializer.Serialize(new { task = "EmailChat", style = "Brief", text, query = question, context });
        if (json.Length > 24000) throw new InvalidOperationException("Selection too long for Hermes. Try without context.");
        return json;
    }

    public static async Task<string> ReviewTrackerAsync(string sender, string dates,
        Func<string, bool> review, CancellationToken token)
    {
        var folder = Path.GetDirectoryName(Script)!;
        var start = new ProcessStartInfo(Path.GetFullPath(Path.Combine(folder, @"..\v1.0.8\.venv\Scripts\python.exe"))) {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false)
        };
        foreach (var arg in new[] { "-I", "-B", Path.Combine(folder, "src", "tracker.py") })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Update Hermes setup.");
        _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
        async Task<JsonElement> Read(CancellationToken ct)
        {
            var line = await process.StandardOutput.ReadLineAsync(ct);
            if (line == null) throw new IOException("No tracker response. Check Excel before retrying.");
            var response = JsonSerializer.Deserialize<JsonElement>(line);
            if (response.TryGetProperty("error", out var error)) throw new InvalidOperationException(error.GetString());
            return response;
        }
        try
        {
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new {
                person = sender, dates = dates.Split(',', StringSplitOptions.TrimEntries)
            }));
            var response = await Read(token);
            if (response.TryGetProperty("preview", out var preview))
            {
                bool approved = review(preview.GetString()!);
                token.ThrowIfCancellationRequested();
                await process.StandardInput.WriteLineAsync(approved ? "APPLY" : "CANCEL");
                response = await Read(CancellationToken.None);
            }
            return response.GetProperty("result").GetString()!;
        }
        finally { process.StandardInput.Close(); }
    }

    public static async Task<string> AskAsync(string request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Installed) throw new InvalidOperationException("Hermes isn't installed. Run Hermes setup or uncheck Hermes.");
        var start = new ProcessStartInfo(Shell) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(Script)!
        };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-File", Script, "Host", "-Model", "gpt-6-sol" })
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Hermes could not start.");
        try
        {
            _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            await process.StandardInput.WriteLineAsync(key).ConfigureAwait(false);
            int port;
            while (true)
            {
                var line = await process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false);
                if (line == null) throw new InvalidOperationException("Hermes offline. Check setup and ChatGPT sign-in.");
                if (line.StartsWith("READY ", StringComparison.Ordinal) &&
                    int.TryParse(line.AsSpan(6), out port) && port is > 0 and <= 65535) break;
            }
            _ = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            using var http = new HttpClient(new SocketsHttpHandler {
                AllowAutoRedirect = false, UseProxy = false, UseCookies = false
            }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1024 * 1024 };
            var id = Guid.NewGuid().ToString("N");
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
            http.DefaultRequestHeaders.Add("X-Hermes-Session-Id", id);
            http.DefaultRequestHeaders.Add("X-Hermes-Session-Key", id);
            using var reply = await http.PostAsJsonAsync($"http://127.0.0.1:{port}/v1/chat/completions",
                new { stream = false, messages = new[] { new { role = "user", content = request } } }, token)
                .ConfigureAwait(false);
            reply.EnsureSuccessStatusCode();
            if (!reply.Headers.TryGetValues("X-Hermes-Session-Id", out var ids) || ids.Single() != id)
                throw new InvalidDataException("Hermes session mismatch.");
            var json = await reply.Content.ReadFromJsonAsync<JsonElement>(token).ConfigureAwait(false);
            var choice = json.GetProperty("choices")[0];
            if (choice.GetProperty("finish_reason").GetString() != "stop")
                throw new InvalidDataException("Incomplete Hermes response.");
            return choice.GetProperty("message").GetProperty("content").GetString()
                ?? throw new InvalidDataException("Empty Hermes response.");
        }
        catch (HttpRequestException)
        {
            throw new InvalidOperationException("Hermes unavailable. Your question is preserved. Retry or uncheck Hermes.");
        }
        finally
        {
            process.StandardInput.Close();
            if (!process.HasExited)
            {
                using var shutdown = new CancellationTokenSource(token.IsCancellationRequested ? 100 : 5000);
                try { await process.WaitForExitAsync(shutdown.Token).ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) { } // Already exited.
                }
            }
        }
    }
}
