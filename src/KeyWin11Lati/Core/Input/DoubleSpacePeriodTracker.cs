namespace KeyWin11Lati.Core.Input;

/// <summary>
/// Tracks Gboard/iOS-style double-space-to-period conversion:
/// tapping Space twice quickly (within MaxIntervalMs) right after typing text
/// replaces the first trailing space with ". ".
/// </summary>
public sealed class DoubleSpacePeriodTracker
{
    public const int DefaultMaxIntervalMs = 450;

    private bool _hasTextSinceLastSentenceBoundary;
    private bool _pendingSingleSpace;
    private DateTime _firstSpaceUtc = DateTime.MinValue;

    public void RecordTextInput(char? lastChar = null)
    {
        _pendingSingleSpace = false;
        if (lastChar is '.' or ',' or '!' or '?' or ':' or ';' or ' ')
        {
            _hasTextSinceLastSentenceBoundary = false;
        }
        else
        {
            _hasTextSinceLastSentenceBoundary = true;
        }
    }

    public void RecordCommittedWord(string word)
    {
        _pendingSingleSpace = false;
        if (string.IsNullOrWhiteSpace(word))
        {
            _hasTextSinceLastSentenceBoundary = false;
            return;
        }

        char last = word.TrimEnd()[^1];
        _hasTextSinceLastSentenceBoundary = last is not ('.' or ',' or '!' or '?' or ':' or ';');
    }

    public void Reset()
    {
        _hasTextSinceLastSentenceBoundary = false;
        _pendingSingleSpace = false;
        _firstSpaceUtc = DateTime.MinValue;
    }

    /// <summary>
    /// Evaluates a Space tap. Returns true if this 2nd rapid Space should convert
    /// the preceding space into ". " instead of emitting another space.
    /// </summary>
    public bool OnSpacePressed(bool featureEnabled, DateTime utcNow, int maxIntervalMs = DefaultMaxIntervalMs)
    {
        if (!featureEnabled)
        {
            Reset();
            return false;
        }

        if (_pendingSingleSpace && (utcNow - _firstSpaceUtc).TotalMilliseconds <= maxIntervalMs)
        {
            // Convert once, then reset so a 3rd space never produces ".. ".
            Reset();
            return true;
        }

        if (_hasTextSinceLastSentenceBoundary)
        {
            _pendingSingleSpace = true;
            _hasTextSinceLastSentenceBoundary = false;
            _firstSpaceUtc = utcNow;
        }
        else
        {
            _pendingSingleSpace = false;
        }

        return false;
    }
}
