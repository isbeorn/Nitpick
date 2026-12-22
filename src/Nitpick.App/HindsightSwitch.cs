namespace Nitpick.App;

/// <summary>
/// Decides whether Hindsight is on: as the settings say, or the opposite for a single game after the user switched it.
/// </summary>
internal sealed class HindsightSwitch
{
    private bool _isSwitched;

    /// <summary>The game the user switched Hindsight for, or null until one runs.</summary>
    private int? _game;

    /// <summary>Whether Hindsight turns on by itself. Changing it ends an exception.</summary>
    internal bool Automatic
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            End();
        }
    }

    internal bool IsOn => Automatic != _isSwitched;

    /// <summary>Whether Hindsight has to look for games: to record them, or to notice the end of an exception.</summary>
    internal bool NeedsGames => Automatic || _isSwitched;

    /// <summary>Turns Hindsight on or off for one game, or returns to the setting.</summary>
    internal void Toggle()
    {
        _isSwitched = !_isSwitched;
        _game = null;
    }

    /// <summary>Ends the exception together with its game.</summary>
    /// <param name="activeGame">Process of the fullscreen game with the focus, or null.</param>
    /// <param name="hasContent">Whether something of a game can still be saved, which keeps Hindsight on.</param>
    /// <returns>Whether <see cref="IsOn"/> changed.</returns>
    internal bool Update(int? activeGame, bool hasContent, Func<int, bool> isRunning)
    {
        if (!_isSwitched)
            return false;

        _game = activeGame ?? _game;
        if (_game is not { } game || (IsOn && hasContent) || isRunning(game))
            return false;

        End();
        return true;
    }

    private void End()
    {
        _isSwitched = false;
        _game = null;
    }
}
