using System.Speech.Synthesis;

namespace DesktopTranslation.Services;

public class TtsService : IDisposable
{
    private readonly Lazy<SpeechSynthesizer> _synth;
    private double _speed = 1.0;
    private string _spokenText = "";

    public TtsService()
    {
        // Created on first use: it loads the speech engine, which most sessions never need.
        _synth = new Lazy<SpeechSynthesizer>(() => new SpeechSynthesizer { Rate = ToRate(_speed) });
    }

    private bool IsSpeaking => _synth.IsValueCreated && _synth.Value.State == SynthesizerState.Speaking;

    public void SetSpeed(double speed)
    {
        _speed = speed;
        if (_synth.IsValueCreated)
            _synth.Value.Rate = ToRate(speed);
    }

    // Rate ranges from -10 to 10, default 0
    private static int ToRate(double speed) => (int)Math.Clamp((speed - 1.0) * 10, -10, 10);

    /// <summary>Reads the text aloud, or stops if it is being read already.</summary>
    /// <returns>False when Windows has no voice for the language. Another voice would only produce gibberish.</returns>
    public bool Toggle(string text, string language)
    {
        var isSameText = IsSpeaking && _spokenText == text;
        Stop();
        if (isSameText)
            return true;

        if (FindVoice(language) is not { } voice)
            return false;

        _synth.Value.SelectVoice(voice.Name);
        _spokenText = text;
        _synth.Value.SpeakAsync(text);
        return true;
    }

    public void Stop()
    {
        if (_synth.IsValueCreated)
            _synth.Value.SpeakAsyncCancelAll();
    }

    /// <summary>Prefers the exact region (zh-TW), then any voice of the same language (en-GB for en).</summary>
    private VoiceInfo? FindVoice(string language)
    {
        var voices = _synth.Value.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo).ToList();
        return voices.FirstOrDefault(v => v.Culture.Name.Equals(language, StringComparison.OrdinalIgnoreCase))
            ?? voices.FirstOrDefault(v => v.Culture.TwoLetterISOLanguageName == language.Split('-')[0]);
    }

    public void Dispose()
    {
        if (_synth.IsValueCreated)
            _synth.Value.Dispose();
    }
}
