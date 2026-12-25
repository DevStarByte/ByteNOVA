using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// A station's suit outfitter (TD-088): every suit sold here stands on a mannequin with a card of its real figures (oxygen,
/// pack, mass, armour, helmet systems, price) printed in the world beside it. Look at one and hold F to buy it with your
/// credits; it goes into your lockers (a <see cref="SuitLocker"/> stands next to the rack to change at once).
/// Build it as a child of a station grid node; its local -Z faces the customer.
/// </summary>
public partial class SuitOutfitter : Node3D
{
    [Export] public DockingPort Port { get; set; } = null!;
    public const float Spacing = 1.3f;

    public override void _Ready()
    {
        string market = Port.Station?.MarketId ?? "";
        var suits = SuitLibrary.Catalog.PlayerSuits.Where(s => s.SoldAt.Contains(market)).ToList();
        float x0 = -(suits.Count - 1) * Spacing / 2f;
        for (int i = 0; i < suits.Count; i++)
            AddChild(new SuitStand { Name = $"Stand_{suits[i].Id}", Suit = suits[i], Market = market, Position = new Vector3(x0 + i * Spacing, 0f, 0f) });
        AddChild(new SuitLocker { Name = "ChangingLocker", Position = new Vector3(x0 + suits.Count * Spacing, 1.1f, 0f) });
        var lockerMat = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.38f, 0.42f), Metallic = 0.5f, Roughness = 0.5f };
        AddChild(new MeshInstance3D { Name = "LockerBox", Mesh = new BoxMesh { Size = new Vector3(0.7f, 2.0f, 0.55f), Material = lockerMat },
                                      Position = new Vector3(x0 + suits.Count * Spacing, 1.0f, 0.3f) });
        AddChild(new Label3D { Text = "SUIT LOCKER", Position = new Vector3(x0 + suits.Count * Spacing, 2.15f, 0.02f), PixelSize = 0.004f,
                               FontSize = 40, Modulate = new Color(0.55f, 0.9f, 1f), RotationDegrees = new Vector3(0f, 180f, 0f) });
    }
}

/// <summary>One suit on a mannequin, with its card; hold F to buy.</summary>
public partial class SuitStand : Interactable
{
    public SuitDefinition Suit { get; init; } = null!;
    public string Market { get; init; } = "";
    public const float BuyHoldS = 1.2f;
    float _held;
    ulong _lastHoldFrame;
    string _note = "";
    Label3D _card = null!;

    World.Economy.EconomyWorld? Eco => GetTree().GetFirstNodeInGroup(World.Economy.EconomyWorld.Group) as World.Economy.EconomyWorld;

    public override void _Ready()
    {
        Position += new Vector3(0f, 1.1f, 0f); // the aim point: the mannequin's chest
        var body = new SuitBody(Suit) { Name = "Mannequin", Position = new Vector3(0f, -1.1f, 0.25f) }; // faces the customer (-Z)
        AddChild(body);
        body.Animate(0.016f, Vector3.Zero);
        AddChild(new MeshInstance3D
        {
            Name = "Plinth", Mesh = new CylinderMesh { TopRadius = 0.4f, BottomRadius = 0.45f, Height = 0.06f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.21f, 0.23f), Metallic = 0.4f },
            Position = new Vector3(0f, -1.07f, 0.25f),
        });
        // The figures, printed on a card at eye height beside the mannequin (in the world, not on the player's screen).
        _card = new Label3D
        {
            Position = new Vector3(0f, 1.0f, 0.0f), PixelSize = 0.0022f, FontSize = 32, OutlineSize = 6, Width = 520f,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = new Color(0.85f, 0.95f, 1f), RotationDegrees = new Vector3(0f, 180f, 0f),
        };
        AddChild(_card);
    }

    public override void _Process(double delta)
    {
        if (Engine.GetPhysicsFrames() > _lastHoldFrame + 2) _held = 0f;
        var player = GetTree().CurrentScene?.GetNodeOrNull<PlayerCharacter>("Player");
        bool owned = player?.Profile.OwnedSuits.Contains(Suit.Id) == true;
        float bodyKg = player?.Profile.BodyMassKg ?? SuitDefinition.ReferenceWearerKg;
        var pack = Suit.PackFor(bodyKg);
        _card.Text = $"{Suit.Name.ToUpperInvariant()}\n{Suit.Description}\n"
                     + $"O2 {Suit.OxygenSecondsFor(bodyKg) / 60f:F0} min · pack Δv {pack.DeltaVCapacityMps:F0} m/s, {pack.AccelerationMps2:F1} m/s²\n"
                     + $"{Suit.MassKg:F0} kg · walk {Suit.WalkSpeedFactorFor(bodyKg):P0} · armour {Suit.Armor:P0}\n"
                     + $"visor display {(Suit.VisorDisplay ? "yes" : "no")} · wrist device {(Suit.WristDevice ? "yes" : "no")}\n"
                     + (owned ? "OWNED" : $"{Suit.Price:N0} cr") + (_note.Length > 0 ? $"\n{_note}" : "");
        Prompt = owned ? $"{Suit.Name}: owned (change at a suit locker)" : $"Hold: buy {Suit.Name} for {Suit.Price:N0} cr";
    }

    public override void Hold(PlayerCharacter player, float dt)
    {
        _lastHoldFrame = Engine.GetPhysicsFrames();
        if (player.Profile.OwnedSuits.Contains(Suit.Id) || Eco is not { } eco) return;
        _held += dt;
        if (_held < BuyHoldS) return;
        _held = 0f;
        var result = SuitShop.Buy(player.Profile, Suit, eco.Account, Market);
        _note = result switch
        {
            SuitPurchase.Bought => "Bought: it's in your lockers.",
            SuitPurchase.NotEnoughCredits => "Not enough credits.",
            _ => "",
        };
        if (result == SuitPurchase.Bought) player.SetProfile(player.Profile); // keep the wardrobe with the character
    }
}
