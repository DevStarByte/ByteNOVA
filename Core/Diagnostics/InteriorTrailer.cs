using System;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.World.Stations;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// Cinematic station-interior capture (<c>--trailer-interior[=seconds]</c>) for the trailer. Docks at Veyra Highport so the
/// real station, its lights and props are live, hides the HUD and glides a free camera through the concourse and into the
/// Long Haul cantina. Two moves in one clip: 0..4.5 s concourse, 4.5..8.0 s cantina (Tools/make_trailer.sh splits them).
/// Record with Godot's Movie Maker:
///   godot-mono --path . --resolution 1600x900 --write-movie /tmp/interior/i.png --fixed-fps 30 -- --trailer-interior=9
/// </summary>
public partial class InteriorTrailer : Node
{
    public float DurationS { get; init; } = 9f;
    public const float ConcourseS = 4.5f, CantinaS = 3.5f;

    Node _root = null!;
    Node3D _grid = null!;
    Camera3D _cam = null!;
    bool _started;
    float _time;

    public override void _Ready()
    {
        _root = GetParent();
        _cam = new Camera3D { Fov = 52f, Near = 0.08f, Far = 4000f };
        _root.AddChild(_cam);
        _cam.MakeCurrent();
        Callable.From(Stage).CallDeferred();
    }

    void Stage()
    {
        // Same start as --docked: the ship on Highport's pad, the player standing on the hangar deck.
        var player = _root.GetNode<Gameplay.Player.PlayerCharacter>("Player");
        var station = _root.GetNode<OrbitalAnchor>("VeyraHighport");
        var port = station.GetNode<DockingPort>("Highport/DockingPort");
        _root.GetNode<World.Universe.WorldOrigin>("WorldOrigin").Recenter(station.UniversePos);
        station.Call("_PhysicsProcess", 0.0);
        var ship = player.OwnShip;
        ship.GlobalTransform = port.GlobalTransform;
        ship.LinearVelocity = port.StationVelocity;
        port.Toggle(ship);
        port.Disembark(player);
        _grid = player.Interior;
        foreach (var node in _root.FindChildren("*", "CanvasLayer", true, false))
            if (node is CanvasLayer layer) layer.Visible = false;
        // Put the camera inside the station grid so the path below is in station coordinates.
        _cam.Reparent(_grid, false);
        _cam.Position = new Vector3(-9.5f, 1.9f, -71.5f);
        _started = true;
        GD.Print("INTERIOR_TRAILER staged");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_started) return;
        _time += (float)delta;
        if (_time >= DurationS) { GD.Print("INTERIOR_TRAILER done"); GetTree().Quit(0); }
    }

    public override void _Process(double delta)
    {
        if (!_started || _grid == null) return;
        Vector3 pos, look;
        float fov;
        var up = Vector3.Up;
        if (_time < ConcourseS) // glide west along the concourse towards the arrivals board
        {
            float t = Ease(_time / ConcourseS);
            pos = new Vector3(Mathf.Lerp(-9.5f, -31.0f, t), Mathf.Lerp(1.95f, 1.72f, t), Mathf.Lerp(-71.5f, -67.0f, t));
            look = new Vector3(Mathf.Lerp(-39.5f, -41.5f, t), Mathf.Lerp(2.3f, 2.0f, t), Mathf.Lerp(-69.0f, -71.0f, t));
            fov = Mathf.Lerp(52f, 48f, t);
        }
        else // from the west door into the Long Haul cantina, towards the bar
        {
            float t = Ease(Mathf.Min(1f, (_time - ConcourseS) / CantinaS));
            pos = new Vector3(Mathf.Lerp(-45.5f, -54.0f, t), Mathf.Lerp(1.85f, 1.62f, t), Mathf.Lerp(-66.5f, -63.8f, t));
            look = new Vector3(Mathf.Lerp(-64.0f, -64.5f, t), Mathf.Lerp(1.7f, 1.25f, t), Mathf.Lerp(-58.9f, -58.3f, t));
            fov = 52f;
        }
        _cam.LookAtFromPosition(_grid.ToGlobal(pos), _grid.ToGlobal(look), _grid.GlobalBasis * up);
        _cam.Fov = fov;
    }

    static float Ease(float t)
    {
        t = Mathf.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
