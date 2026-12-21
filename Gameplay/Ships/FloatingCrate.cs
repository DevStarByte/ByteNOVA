using ByteNOVA.Simulation.Economy;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// A crate let go on EVA (TD-081): a box with its good's mass and volume, drifting on the velocity it was released with.
/// A suited player can take it again. It parks with the floating origin when far.
/// shortcut: no gravity pull and no ship scoop; crates are slow and small enough to fetch by hand.
/// </summary>
public partial class FloatingCrate : RigidBody3D
{
    public const string Group = "floating_crates";

    public Crate Crate { get; private set; }

    public static FloatingCrate Make(Crate crate, EconomyData data)
    {
        float side = Mathf.Max(0.3f, (float)System.Math.Cbrt(crate.Tonnes * data.Commodity(crate.Good).VolumePerTonneM3));
        var box = new FloatingCrate
        {
            Crate = crate,
            Mass = (float)(crate.Tonnes * 1000),
            GravityScale = 0f,
            LinearDampMode = DampMode.Replace, LinearDamp = 0f,
            AngularDampMode = DampMode.Replace, AngularDamp = 0f,
            CanSleep = false,
        };
        box.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * side } });
        box.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Vector3.One * side },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.5f, 0.35f), Roughness = 0.8f },
        });
        return box;
    }

    public override void _EnterTree()
    {
        AddToGroup(Group);
        AddToGroup(World.Universe.WorldOrigin.Group);
    }
}
