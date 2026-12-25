using System.Collections.Generic;
using System.Linq;
using ByteNOVA.Gameplay.Ships;
using Godot;

namespace ByteNOVA.Presentation.Cockpit;

/// <summary>
/// The master caution lamp on the glare shield (TD-089): dark when all is well, amber for a caution, red for a warning,
/// flashing while anything is wrong; a chime sounds when a new one appears (only heard by someone in the cockpit).
/// The caution screen says what it is.
/// </summary>
public partial class MasterCaution : Node3D
{
    [Export] public ShipController Ship { get; set; } = null!;

    StandardMaterial3D _lamp = null!;
    AudioStreamPlayer _chime = null!;
    readonly HashSet<string> _known = new();
    double _since, _time;

    /// <summary>Lit now: 0 off, 1 caution, 2 warning (diagnostics).</summary>
    public int Level { get; private set; }

    public override void _Ready()
    {
        _lamp = new StandardMaterial3D { AlbedoColor = new Color(0.15f, 0.1f, 0.05f), EmissionEnabled = true, Emission = Colors.Black };
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.025f, 0.03f) }, MaterialOverride = _lamp });
        AddChild(new Label3D { Text = "MASTER CAUTION", PixelSize = 0.0004f, FontSize = 24, OutlineSize = 0, Position = new Vector3(0f, 0.022f, 0.012f), Modulate = new Color(0.8f, 0.8f, 0.8f) });
        _chime = new AudioStreamPlayer { Stream = Audio.ProceduralSounds.WarningBeep(), VolumeDb = -6f };
        AddChild(_chime);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        _since += delta;
        if (_since >= 0.25 && Ship.State != null)
        {
            _since = 0;
            var now = Warnings.Ship(Ship, GetTree().GetFirstNodeInGroup(Gameplay.Combat.CombatWorld.WorldGroup) as Gameplay.Combat.CombatWorld);
            Level = now.Count == 0 ? 0 : now.Any(w => w.Danger) ? 2 : 1;
            var names = now.Select(w => w.Text.Split(' ')[0]).ToHashSet(); // "CABIN 40 kPa" and "CABIN 35 kPa" are one caution
            bool fresh = names.Any(n => !_known.Contains(n));
            _known.Clear();
            _known.UnionWith(names);
            if (fresh && GetViewport().GetCamera3D() is { } cam && cam.GlobalPosition.DistanceTo(GlobalPosition) < 3f) _chime.Play();
        }
        bool on = Level > 0 && _time % 0.8 < 0.5;
        _lamp.Emission = !on ? Colors.Black : Level == 2 ? new Color(1f, 0.15f, 0.1f) : new Color(1f, 0.6f, 0.1f);
        _lamp.EmissionEnergyMultiplier = on ? 3f : 0f;
    }
}
