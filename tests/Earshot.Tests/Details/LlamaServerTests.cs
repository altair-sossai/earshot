using System.ComponentModel;
using Earshot.Core.Details;
using Earshot.Tests.Support;

namespace Earshot.Tests.Details;

public class LlamaServerTests
{
    [Fact]
    public async Task A_server_that_cannot_start_is_cleaned_up_and_reports_the_start_error()
    {
        using var temp = new TempDirectory();
        var server = Path.Combine(temp.Path, "llama-server.exe");
        var model = Path.Combine(temp.Path, "model.gguf");
        File.WriteAllText(server, "not a program"); // Windows refuses to run it
        File.WriteAllText(model, "");

        // The start error itself, not one from cleaning up a server that never ran.
        await Assert.ThrowsAsync<Win32Exception>(() => LlamaServer.StartAsync(server, model, useGpu: false, 4096, CancellationToken.None));
    }
}
