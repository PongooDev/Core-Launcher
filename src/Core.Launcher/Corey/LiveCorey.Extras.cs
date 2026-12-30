using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Core.Launcher.Hosting.Backend;

namespace Core.Launcher;

/// <summary>The tour, the intro, the wardrobe, the pet and the lines after a match hook in here.</summary>
public sealed partial class LiveCorey
{
    private IDisposable? _welcoming;
    private AfterMatch? _match;
    private (PlayerStats? Stats, string Player, bool Remote, DateTime At) _before;

    public CoreyPet Pet { get; private set; } = null!;

    public void StartTour() => _parts.Welcome.StartTour();

    public void PlayIntro() => _parts.Welcome.PlayIntro();

    /// <summary>Called once from Attach, before the clock starts.</summary>
    private void AttachExtras()
    {
        _parts.Welcome.Flow.Changed += OnWelcome;

        _parts.Wardrobe.Changed += Dress;
        Dress();

        Pet = new CoreyPet(PetSees);
        Panel.SetZIndex(Pet.View, -1);
        _stage.Children.Add(Pet.View);
        Moved += () =>
        {
            // Without him the clock stands still, so it wouldn't notice.
            if (!Shown)
            {
                Pet.Hide();
            }
        };
        // Behind him in the clock's round, so it sees what he just did.
        _stage.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Clock.Add(Pet);
            GiveToday();
        });
        _parts.Activity.Changed += () =>
        {
            if (_parts.Activity.Awake)
            {
                GiveToday();
            }
        };

        _parts.Activity.GameStarted += () => _before = (_model.Stats.Stats, _model.PlayerName, _model.UsingRemote, DateTime.UtcNow);
        _parts.Activity.GameEnded += () => _ = LookAtMatchAsync();
    }

    private void Dress() => Wear(_parts.Wardrobe.Pieces, _parts.Wardrobe.Idle);

    private void GiveToday()
    {
        foreach (var gift in _parts.Wardrobe.GiveToday())
        {
            Tell(CoreyNews.OutfitUnlocked, gift);
        }
    }

    private PetSees PetSees()
    {
        var look = _parts.Look.Current;
        var here = Shown && View.Opacity > 0 && look.Pet && look.Unlocked.Contains(Wardrobe.Llama);
        return new(here, Animate, _moving is Moving.Air or Moving.Carried ? null : _ledge, View.Foot.X, Partying, View.Animation is "sleep" or "campfire" or "ground_doze" or "sit_doze", _petRides, Sitting.IsSitting(View.Animation));
    }

    /// <summary>Reads the numbers again and compares them with those from before the game.</summary>
    private async Task LookAtMatchAsync()
    {
        var (before, player, remote, at) = _before;
        await _model.Stats.RefreshAsync(again: true);
        // Another player or backend: those numbers don't belong together.
        var same = player == _model.PlayerName && remote == _model.UsingRemote;
        _match = AfterMatch.From(same ? before : null, same ? _model.Stats.Stats : null, DateTime.UtcNow - at, _random);
        if (_match is not null)
        {
            Tell(CoreyNews.GameEnded, "match");
        }
    }

    private void SayAfterMatch(AfterMatch match)
    {
        if (match.Confetti > 0)
        {
            Throw(match.Confetti);
        }

        Do(match.Animation, match.Animation == "cheer" ? 3300 : 0);
        Say(match.Text);
    }

    /// <summary>The intro, the question and the tour draw him themselves: until they are over he waits, then he is where they left him.</summary>
    private void OnWelcome()
    {
        if (_parts.Welcome.Flow.Step != WelcomeStep.Nothing)
        {
            // The intro brought him; the glider would be a second arrival.
            _arrived = true;
            CloseBubble();
            _welcoming ??= Hold();
        }
        else if (_welcoming is { } holding)
        {
            _welcoming = null;
            holding.Dispose();
            if (_parts.Welcome.Feet is { } feet)
            {
                StandNear(feet);
            }
        }
    }

    private void StandNear(Point at)
    {
        _stale = true;
        Look();
        if (Shown && CoreyPlaces.Nearest(_ledges, at) is { } ledge)
        {
            View.Opacity = 1;
            View.IsHitTestVisible = true;
            Stand(new Point(ledge.Clamp(at.X), ledge.Y));
            _ledge = ledge;
        }
    }

    /// <summary>Off to the far end of where he stands.</summary>
    internal void WalkForPicture()
    {
        if (_ledge is { } ledge && _moving == Moving.No)
        {
            WalkTo(View.Foot.X - ledge.Left > ledge.Right - View.Foot.X ? ledge.Left : ledge.Right);
        }
    }

    internal void StandForPicture(double x = 800) => StandNear(new Point(x, 730));

    internal void SayForPicture(string gift)
    {
        StopParty();
        StandForPicture();
        SayUnlocked(gift);
    }

    private void SayUnlocked(string gift)
    {
        if (gift == Wardrobe.Llama)
        {
            Say("60 days in a row! This llama is yours now.");
        }
        else if (CoreySheet.Shared.Looks.TryGetValue(gift, out var look))
        {
            Say($"New outfit: {look.Name}!", "Wear it", () =>
            {
                CloseBubble();
                if (_parts.Look.Current.MatchSeason || !_parts.Look.Current.Outfit.Contains(gift))
                {
                    _parts.Wardrobe.Choose(gift);
                }
            });
        }
    }
}
