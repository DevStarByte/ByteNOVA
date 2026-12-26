using Godot;

namespace ByteNOVA.Gameplay.Ships.Brands.Tarnholt;

/// <summary>
/// The columns of fill lamps on a Tarnholt's ore bins, outside and at the bin hatches: they show the real hold, bins filling
/// in port and starboard pairs from the front. All lamps turn amber when the hold is full. One draw call; read-only.
/// </summary>
public partial class BinGauges : Node3D
{
    const double CheckS = 0.5;
    const float Full = 0.98f, NearM = 150f;

    [Export] public ShipController Ship { get; set; } = null!;
    /// <summary>Each lamp's centre and size (ship frame), and the share of the whole hold at which it lights.</summary>
    [Export] public Vector3[] At { get; set; } = System.Array.Empty<Vector3>();
    [Export] public Vector3[] Size { get; set; } = System.Array.Empty<Vector3>();
    [Export] public float[] Level { get; set; } = System.Array.Empty<float>();
    [Export] public Color Lit { get; set; } = Colors.White;

    static readonly Color Dark = new(0.02f, 0.02f, 0.022f), FullColor = new(1f, 0.55f, 0.12f);
    MultiMesh _lamps = null!;
    double _since;
    float _shown = -1f;

    /// <summary>Lamps lit now (diagnostics).</summary>
    public int LitCount { get; private set; }

    public override void _Ready()
    {
        _lamps = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = At.Length };
        for (int i = 0; i < At.Length; i++) _lamps.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Size[i]), At[i]));
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _lamps,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true },
        });
        Show(0f);
    }

    public override void _Process(double delta)
    {
        _since += delta;
        if (_since < CheckS) return;
        _since = 0;
        if (Ship.State is not { } state || GetViewport().GetCamera3D() is not { } camera || camera.GlobalPosition.DistanceSquaredTo(GlobalPosition) > NearM * NearM) return;
        Show(state.Power.Supply > 0f && state.Cargo.CapacityM3 > 0 ? (float)(state.Cargo.UsedM3 / state.Cargo.CapacityM3) : 0f);
    }

    void Show(float fill)
    {
        if (fill == _shown) return;
        _shown = fill;
        LitCount = 0;
        var lit = fill >= Full ? FullColor : Lit;
        for (int i = 0; i < Level.Length; i++)
        {
            bool on = fill >= Level[i];
            if (on) LitCount++;
            _lamps.SetInstanceColor(i, on ? lit : Dark);
        }
    }
}
