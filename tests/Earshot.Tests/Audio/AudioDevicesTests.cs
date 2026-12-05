using Earshot.Core.Audio;

namespace Earshot.Tests.Audio;

/// <summary>The real audio devices of this computer: nothing to check where there are none.</summary>
public class AudioDevicesTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_device_found_stays_usable_after_the_lookup(bool input)
    {
        using var device = AudioDevices.Find(null, input);
        if (device is null)
        {
            return;
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();

        Assert.False(string.IsNullOrEmpty(device.FriendlyName));
        using var client = device.CreateAudioClient();
        Assert.True(client.MixFormat.SampleRate > 0);
        using var again = AudioDevices.Find(device.ID, input);
        Assert.Equal(device.ID, again?.ID);
    }
}
