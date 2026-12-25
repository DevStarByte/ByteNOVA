using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A suit locker (TD-088): your suits hang here; hold F to change out of the one you wear into the next one you own.
/// Changing takes <see cref="ChangeS"/> (suiting up properly takes minutes; this is the one compression). The new suit comes
/// with its own full oxygen tank; its pack fills when you next go outside. Lockers aboard your ship and at stations share one
/// wardrobe (shortcut: no per-locker inventory; the owned list travels with you).
/// </summary>
public partial class SuitLocker : Interactable
{
    public const float ChangeS = 3f;
    float _held;
    ulong _lastHoldFrame;

    public override void _Process(double delta)
    {
        if (Engine.GetPhysicsFrames() > _lastHoldFrame + 2) _held = 0f; // let go: start over
        var player = GetTree().CurrentScene?.GetNodeOrNull<PlayerCharacter>("Player");
        if (player == null) return;
        string next = SuitShop.NextOwned(player.Profile);
        Prompt = next == player.Profile.SuitId
            ? $"Suit locker: you own one suit ({player.Suit.Name}); outfitters sell others"
            : $"Hold: change into {SuitLibrary.Get(next).Name} ({ChangeS - _held:F1} s)";
    }

    public override void Hold(PlayerCharacter player, float dt)
    {
        _lastHoldFrame = Engine.GetPhysicsFrames();
        string next = SuitShop.NextOwned(player.Profile);
        if (next == player.Profile.SuitId) return;
        _held += dt;
        if (_held < ChangeS) return;
        _held = 0f;
        player.Wear(next);
    }
}
