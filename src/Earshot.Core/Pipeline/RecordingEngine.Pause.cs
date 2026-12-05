using Earshot.Core.Diagnostics;

namespace Earshot.Core.Pipeline;

/// <summary>The pause: no meeting is recorded until it ends; it is saved, so it survives a restart.</summary>
public sealed partial class RecordingEngine
{
    /// <summary>Stops recording now (what was recorded is transcribed) and records nothing until <paramref name="duration"/> passes or <see cref="Resume"/>.</summary>
    public void Pause(TimeSpan duration) => PauseUntil(_time.GetLocalNow() + duration, save: true);

    private void PauseUntil(DateTimeOffset until, bool save)
    {
        lock (_gate)
        {
            _pausedUntil = until;
        }

        EndSession(discardIfShort: true);
        SetState(EngineState.Paused);
        if (save)
        {
            SavePause();
        }

        Log.Info($"Recording paused until {until:HH:mm}.");
    }

    public void Resume()
    {
        lock (_gate)
        {
            if (_pausedUntil is null)
            {
                return;
            }

            _pausedUntil = null;
            if (_state == EngineState.Paused)
            {
                _state = EngineState.Listening;
            }
        }

        SavePause();
        Log.Info("Recording resumed.");
    }

    private void EndPauseWhenDue(DateTimeOffset now)
    {
        DateTimeOffset? until;
        lock (_gate)
        {
            until = _pausedUntil;
        }

        if (until is { } end && now >= end)
        {
            Resume();
        }
    }

    /// <summary>
    /// Applies the pause saved in the state folder (by an earlier run, or by "earshot pause" / "earshot resume"):
    /// a pause survives a restart (e.g. an automatic update), so Earshot does not start recording by surprise.
    /// </summary>
    public void ApplySavedPause()
    {
        if (_stateDirectory is null)
        {
            return;
        }

        var until = PauseState.Read(_stateDirectory);
        if (until is { } value && value > _time.GetLocalNow())
        {
            DateTimeOffset? current;
            lock (_gate)
            {
                current = _pausedUntil;
            }

            if (current != value)
            {
                PauseUntil(value, save: false);
            }
        }
        else
        {
            Resume();
            PauseState.Clear(_stateDirectory);
        }
    }

    private void SavePause()
    {
        if (_stateDirectory is null)
        {
            return;
        }

        DateTimeOffset? until;
        lock (_gate)
        {
            until = _pausedUntil;
        }

        if (until is { } value)
        {
            PauseState.Write(_stateDirectory, value);
        }
        else
        {
            PauseState.Clear(_stateDirectory);
        }
    }
}
