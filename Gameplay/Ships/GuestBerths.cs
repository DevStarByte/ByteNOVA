using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using Godot;

namespace ByteNOVA.Gameplay.Ships;

/// <summary>
/// Extra landing pads in every station's hangar for a co-op session (TD-092): two on each side of the main pad, Kestrel
/// size, each with its boarding post. Built the same on the host and on every client.
/// shortcut: placed for the shared Highport hangar (54 × 64 m) all stations use; put them in the station's scene when hangars differ.
/// </summary>
public static class GuestBerths
{
    /// <summary>What fits between the main pad's lane and the hangar wall, m.</summary>
    const float MaxWidthM = 12f, MaxLengthM = 16f;

    public static void Build(SceneTree tree)
    {
        foreach (var main in tree.GetNodesInGroup(DockingPort.Group).OfType<DockingPort>().Where(p => p.Name == "DockingPort").ToList())
            foreach (var (x, z) in new[] { (18.6f, -10f), (-18.6f, -10f), (18.6f, -28f), (-18.6f, -28f) })
            {
                var hangar = main.GetParent();
                string name = $"Berth{(x > 0 ? "E" : "W")}{(z > -20f ? 1 : 2)}";
                float side = Mathf.Sign(x);
                var port = new DockingPort
                {
                    Name = name, StationGrid = main.StationGrid, Position = new Vector3(x, main.Position.Y, z), Rotation = main.Rotation,
                    DeckStand = new Vector3(side * 12f, 0f, z), MaxWidthM = MaxWidthM, MaxLengthM = MaxLengthM,
                };
                hangar.AddChild(port);
                var post = new BoardingGantry { Name = name + "Gantry", Port = port, Position = new Vector3(side * 12.6f, 1.2f, z) };
                post.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(0.25f, 1.2f, 0.25f) }, Position = new Vector3(0f, -0.6f, 0f),
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.55f, 0.12f), Metallic = 0.4f, Roughness = 0.6f },
                });
                hangar.AddChild(post);
            }
    }
}
