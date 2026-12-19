using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// Access panel inside a ship: holding interact on it field-repairs the most damaged component it services, at
/// <see cref="RepairRate"/> of that component's integrity per second, up to <see cref="ShipState.FieldRepairLimit"/>.
/// </summary>
public partial class RepairPanel : Interactable
{
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public string Title { get; set; } = "Access panel";
    /// <summary>Component slots reachable from this panel.</summary>
    [Export] public string[] Slots { get; set; } = System.Array.Empty<string>();
    /// <summary>Fraction of the component's integrity restored per second of work.</summary>
    [Export] public float RepairRate { get; set; } = 0.08f;

    MeshInstance3D _lamp = null!;
    StandardMaterial3D _lampMaterial = null!;

    /// <summary>True while someone held interact on the panel this tick (presentation: work light).</summary>
    public bool Working { get; private set; }

    public override void _Ready()
    {
        AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.6f, 0.05f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.21f, 0.22f), Metallic = 0.5f, Roughness = 0.5f },
        });
        _lampMaterial = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        _lamp = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.4f, 0.04f, 0.02f) }, Position = new Vector3(0f, 0.24f, 0.03f), MaterialOverride = _lampMaterial };
        AddChild(_lamp);
    }

    public override void _Process(double delta)
    {
        var target = MostDamaged(belowLimit: true);
        bool damaged = Components().Any(c => c.Health < 1f);
        if (target != null)
            Prompt = $"Hold: repair {Label(target)} ({target.Health:P0})";
        else
            Prompt = damaged ? $"{Title}: field repair limit reached (dock for full repair)" : $"{Title}: all systems nominal";
        _lampMaterial.AlbedoColor = Working ? new Color(1f, 0.85f, 0.3f) : target != null ? new Color(1f, 0.3f, 0.2f) : new Color(0.3f, 0.9f, 0.5f);
        Working = false;
    }

    public override void Hold(PlayerCharacter player, float dt)
    {
        if (MostDamaged(belowLimit: true) is not { } component) return;
        Working = Ship.State.FieldRepair(component, component.Definition.Integrity * RepairRate * dt) > 0f;
    }

    System.Collections.Generic.IEnumerable<ComponentState> Components() =>
        Ship.State.Components.Where(c => Slots.Contains(c.Slot));

    ComponentState? MostDamaged(bool belowLimit) =>
        Components().Where(c => !belowLimit || c.Integrity < c.Definition.Integrity * ShipState.FieldRepairLimit - 1e-3f)
                    .OrderBy(c => c.Health).FirstOrDefault();

    static string Label(ComponentState c) => c.Slot.ToUpperInvariant().Replace('_', ' ');
}
