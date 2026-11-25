namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Collapses a burst of requests into one running apply plus a single follow-up.
/// Generations come from the caller. A newer generation that arrives while a drain is
/// running does not start a second drain.
/// </summary>
internal sealed class CoalescedApply
{
    private readonly object _gate = new();
    private bool _running;
    private int _latest;
    private bool _hasLatest;
    private int _applied;
    private bool _hasApplied;

    /// <summary>
    /// Records <paramref name="generation"/> as the newest request.
    /// True when the caller must start the only drain. False when that drain is already running.
    /// </summary>
    internal bool TryBegin(int generation)
    {
        lock (_gate)
        {
            _latest = generation;
            _hasLatest = true;
            if (_running)
            {
                return false;
            }

            _running = true;
            return true;
        }
    }

    /// <summary>
    /// The drain finished the apply it started for <paramref name="appliedGeneration"/>.
    /// True when a newer request is waiting and this same drain should apply again.
    /// False when this drain has caught up and must stop.
    /// </summary>
    internal bool ContinueAfter(int appliedGeneration)
    {
        lock (_gate)
        {
            _applied = appliedGeneration;
            _hasApplied = true;
            if (_hasLatest && _latest != appliedGeneration)
            {
                return true;
            }

            _running = false;
            return false;
        }
    }

    /// <summary>
    /// The drain stopped without <see cref="ContinueAfter"/>.
    /// True when a request is still newer than the last finished apply. The running flag stays
    /// set so the caller can start one follow-up and a concurrent <see cref="TryBegin"/> will not
    /// start a second drain.
    /// </summary>
    internal bool AbandonAndRestartIfPending()
    {
        lock (_gate)
        {
            if (!_running)
            {
                return false;
            }

            if (_hasLatest && (!_hasApplied || _latest != _applied))
            {
                return true;
            }

            _running = false;
            return false;
        }
    }

    internal void ForceIdle()
    {
        lock (_gate)
        {
            _running = false;
        }
    }
}
