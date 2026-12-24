using System.Text.Json;
using Inbox2Project.Models;
using Inbox2Project.Services;
using Xunit;

namespace Inbox2Project.Tests;

public sealed class HermesEmailClientTests
{
    private static readonly OutlookItemSelection Sample = new(OutlookItemType.MailItem,
        "Test meeting", "Example", DateTimeOffset.UnixEpoch, "private conversation",
        "The meeting code is ZEBRA-482.", [new("excluded.pdf", [1, 2, 3])]);

    [Fact]
    public void SendsOnlySelectedTextAndOptedInContext()
    {
        string payload = HermesEmailClient.Request(Sample, "Summarize", null, null);
        Assert.DoesNotContain("excluded.pdf", payload);
        Assert.DoesNotContain("private conversation", payload);
        var root = JsonSerializer.Deserialize<JsonElement>(payload);
        Assert.Equal("EmailChat", root.GetProperty("task").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("context").ValueKind);
        Assert.Equal(Sample.BodyText, root.GetProperty("text").GetProperty("body").GetString());
        Assert.Contains("approved guide", HermesEmailClient.Request(Sample, "Summarize", "approved guide", null));
        Assert.Throws<InvalidOperationException>(() => HermesEmailClient.Request(Sample, "Ask", new string('x', 6001), null));
    }

    [Fact]
    public async Task CancellationDoesNotStartHost()
    {
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            HermesEmailClient.AskAsync("unused", new CancellationToken(true)));
    }
}
