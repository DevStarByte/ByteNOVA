using ByteNOVA.Networking.Replication;
using Godot;

namespace ByteNOVA.Presentation.Diegetic;

/// <summary>
/// A co-op crew member's visor (TD-077, TD-089): the link to the host and whether you're aboard yet, projected inside
/// the helmet. The ship's own state is on its cockpit screens, which crew read like anyone else.
/// </summary>
public partial class CrewVisor : Node3D
{
    public NetSync Sync { get; set; } = null!;
    public Camera3D Eyes { get; set; } = null!;
    WorldScreen _glass = null!;

    public override void _Ready()
    {
        Position = new Vector3(0f, 0f, -0.12f);
        _glass = new WorldScreen { Name = "VisorGlass", Glass = true, RefreshS = 0.25f, ActiveDistanceM = 1f, Paint = Draw };
        AddChild(_glass);
    }

    public override void _Process(double delta)
    {
        float h = 2f * 0.12f * Mathf.Tan(Mathf.DegToRad(Eyes.Fov) / 2f);
        var size = GetViewport().GetVisibleRect().Size;
        _glass.Resize(new Vector2(h * size.X / Mathf.Max(1f, size.Y), h), new Vector2I(1280, (int)(1280 * size.Y / Mathf.Max(1f, size.X))));
    }

    void Draw(Cockpit.MfdCanvas c)
    {
        string status = Sync.Latest == null ? "WAITING FOR THE HOST'S SHIP..." : Sync.OwnCrewLocal == null ? "BOARDING..." : "";
        WorldScreen.Text(c, new Vector2(30, 40), $"CO-OP CREW  {Networking.NetSession.Current?.Transport.Status}", WorldScreen.Dim, 18);
        if (status.Length > 0) WorldScreen.Centered(c, new Vector2(_glass.Resolution.X / 2f, 90), status, WorldScreen.Warn, 24);
    }
}
