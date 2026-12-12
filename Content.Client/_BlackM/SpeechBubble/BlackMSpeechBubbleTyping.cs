// BlackM: reproduce the old speech bubble cadence without depending on the voice system.
using System.Text;

namespace Content.Client.Chat.UI;

internal sealed class BlackMSpeechBubbleTyping
{
    private const float MaxDuration = 7f;
    private readonly float[] _times;

    public float Duration { get; }

    public BlackMSpeechBubbleTyping(string text)
    {
        _times = new float[text.Length];

        var visible = 0;
        var lettersRemaining = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (!Rune.IsWhiteSpace(rune))
                visible++;
            if (Rune.IsLetterOrDigit(rune))
                lettersRemaining++;
        }

        var interval = Math.Clamp(2.5f / Math.Max(1, visible), 0.02f, 0.09f);
        var started = false;
        var index = 0;
        var elapsed = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            // The renderer consumes UTF-16 offsets. Reveal both halves of a surrogate pair together.
            _times[index++] = elapsed;
            if (rune.Utf16SequenceLength == 2)
                _times[index++] = elapsed;

            elapsed += Rune.IsWhiteSpace(rune) ? interval * 0.5f : interval;
            if (Rune.IsLetterOrDigit(rune))
            {
                started = true;
                lettersRemaining--;
                continue;
            }

            // Only the last mark in an interior punctuation run adds a pause.
            if (started && lettersRemaining > 0 && Pause(text[index]) == 0f)
                elapsed += Pause(rune.Value);
        }

        Duration = Math.Min(MaxDuration, elapsed);
        if (elapsed > MaxDuration)
        {
            var ratio = MaxDuration / elapsed;
            for (var i = 0; i < _times.Length; i++)
                _times[i] *= ratio;
        }
    }

    public int RevealedAt(float elapsed)
    {
        var first = 0;
        var end = _times.Length;
        while (first < end)
        {
            var mid = first + (end - first) / 2;
            if (_times[mid] <= elapsed)
                first = mid + 1;
            else
                end = mid;
        }

        return first;
    }

    private static float Pause(int codePoint) => codePoint switch
    {
        ',' or ';' or ':' => 0.12f,
        '.' or '!' or '?' or '\u2026' => 0.25f,
        '\u2014' or '\u2013' => 0.08f,
        _ => 0f,
    };
}
