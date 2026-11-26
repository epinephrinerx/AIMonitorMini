using System.Text.Json;
using AIMonitorMini.Infrastructure.Providers.OpenAi;

namespace AIMonitorMini.Infrastructure.Tests.Ported;

public sealed class CodexJsonRpcPortTests
{
    [Fact]
    public async Task Matches_the_response_id_and_emits_json_rpc_request()
    {
        using var input = new StringWriter();
        var rpc = new CodexJsonRpcClient(input, new StringReader("{\"id\":1,\"result\":{\"ok\":true}}\n"));
        var result = await rpc.CallAsync("account/rateLimits/read", new { category = "codex" }, TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.True(result.GetProperty("ok").GetBoolean());
        using var sent = JsonDocument.Parse(input.ToString());
        Assert.Equal("account/rateLimits/read", sent.RootElement.GetProperty("method").GetString());
        Assert.Equal(1, sent.RootElement.GetProperty("id").GetInt32());
        await rpc.ReaderCompletion;
    }
}
