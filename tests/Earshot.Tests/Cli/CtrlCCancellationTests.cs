using Earshot.Cli.Infrastructure;

namespace Earshot.Tests.Cli;

/// <summary>Ctrl+C as a cancellation (<see cref="CtrlCCancellation.Press"/> stands for the key).</summary>
public class CtrlCCancellationTests
{
    [Fact]
    public void A_scope_that_is_done_gives_the_key_to_the_next_one()
    {
        // "earshot record" stopped with Enter: the recording's scope was never cancelled.
        var recording = Ui.CancelOnCtrlC(CancellationToken.None);
        recording.Dispose();
        using var transcribing = Ui.CancelOnCtrlC(CancellationToken.None);

        Assert.True(CtrlCCancellation.Press());

        Assert.True(transcribing.IsCancellationRequested);
    }

    [Fact]
    public void The_first_press_cancels_and_a_second_one_ends_the_process()
    {
        using var scope = Ui.CancelOnCtrlC(CancellationToken.None);

        Assert.True(CtrlCCancellation.Press());
        Assert.True(scope.IsCancellationRequested);
        Assert.False(CtrlCCancellation.Press());
    }

    [Fact]
    public void The_outer_token_cancels_it_too()
    {
        using var outer = new CancellationTokenSource();
        using var scope = Ui.CancelOnCtrlC(outer.Token);

        outer.Cancel();

        Assert.True(scope.IsCancellationRequested);
        Assert.False(CtrlCCancellation.Press());
    }
}
