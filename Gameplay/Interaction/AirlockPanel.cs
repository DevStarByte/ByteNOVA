using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// The control panel of a cycling airlock (TD-086): cycles it out (pump down to vacuum) when pressurised, back in when at
/// vacuum. Its lamp shows the state: green pressurised, amber cycling, red at vacuum.
/// </summary>
public partial class AirlockPanel : Interactable
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public string AirlockId { get; set; } = "";

    StandardMaterial3D _lamp = null!;

    public AirlockCycle? Cycle => Ship.State?.Airlocks.FirstOrDefault(a => a.Id == AirlockId);

    public override void _Ready()
    {
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.3f, 0.4f, 0.04f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.21f, 0.22f), Metallic = 0.5f, Roughness = 0.5f },
        });
        _lamp = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.2f, 0.06f, 0.02f) }, Position = new Vector3(0f, 0.14f, 0.03f), MaterialOverride = _lamp });
    }

    public override void _Process(double delta)
    {
        if (Cycle is not { } c) return;
        float kpa = c.Zone.PressurePa / 1000f;
        (Prompt, _lamp.AlbedoColor) = c.State switch
        {
            AirlockCycle.Phase.Pressurised => ($"Cycle airlock out ({kpa:F0} kPa)", new Color(0.3f, 0.9f, 0.5f)),
            AirlockCycle.Phase.Vacuum => ("Cycle airlock in (vacuum)", new Color(1f, 0.25f, 0.2f)),
            _ => ($"Airlock cycling… {kpa:F0} kPa", new Color(1f, 0.75f, 0.25f)),
        };
    }

    public override void Interact(PlayerCharacter player) => Operate();

    /// <summary>Cycles out or in, whichever applies (the player, or co-op crew via the host).</summary>
    public bool Operate() => Cycle is { } c && (c.CycleOut() || c.CycleIn());
}
