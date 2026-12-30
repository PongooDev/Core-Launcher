using System.Windows.Threading;

namespace Core.Launcher;

/// <summary>What he does with time on his hands: music, and the <see cref="Pastimes"/>. News, a bubble, a hand or the tour end it at once.</summary>
public sealed partial class LiveCorey
{
    private bool _music;
    private bool? _heard;

    private void AttachPastimes()
    {
        ListenToMusic();
        // After the music's own change is through.
        _parts.Music.Changed += () => _stage.Dispatcher.BeginInvoke(DispatcherPriority.Background, ListenToMusic);
        _parts.Activity.Changed += () => _stage.Dispatcher.BeginInvoke(DispatcherPriority.Background, ListenToMusic);
    }

    /// <summary>Muted, the headphones come off at once.</summary>
    private void ListenToMusic() => TakeOffWhenQuiet(_music = _heard ?? _parts.Music.Playing);

    /// <summary>For the pictures, where nothing plays.</summary>
    internal void HearMusic(bool? playing)
    {
        _heard = playing;
        ListenToMusic();
    }

    private void TakeOffWhenQuiet(bool playing)
    {
        if (!playing && View.Animation == "headphones")
        {
            View.Play("idle", Now);
            _until = Now + 1000;
            Clock.Update();
        }
    }
}
