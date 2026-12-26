using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Gameplay.Interaction;

/// <summary>
/// The outer hatch of a vessel (a ship's or a wreck's), and where its body crosses between the vessel's walkable grid and
/// space (TD-083): no teleporting. The hatch is a real panel across <see cref="OpeningSize"/> at
/// <see cref="OpeningCenter"/>; shut, it blocks the doorway. Open, a body walking out past the doorstep is handed to
/// EVA, and a body floating into the doorway is handed to the grid, with the same world position and velocity
/// (<see cref="Doorway"/>, <see cref="Handover"/>). Docked, the hatch lets down a ramp to the station deck and the body
/// changes grids on it. F on this node (beside the hatch, inside) opens or shuts it; from outside, F at the doorstep
/// (<see cref="OuterOffset"/>) does. With <see cref="AirlockId"/> set it closes a cycling airlock (TD-086): it opens only at
/// vacuum, and from outside it first starts the chamber pumping down. A wreck's hatches stand open.
/// One component for every ship: place it as a child of the vessel, set the opening and the doorstep.
/// </summary>
public partial class Airlock : Interactable
{
    public new const string Group = "airlocks";

    /// <summary>The vessel: a <see cref="ShipController"/> or a <see cref="Wreck"/>.</summary>
    [Export] public RigidBody3D Ship { get; set; } = null!;
    /// <summary>Vessel-local doorstep: just outside the opening, where a suited body reaches the hatch from outside.</summary>
    [Export] public Vector3 OuterOffset { get; set; }
    /// <summary>Vessel-local point inside where crew stand to use the hatch (legacy; kept for scenes and diagnostics).</summary>
    [Export] public Vector3 InnerStandPoint { get; set; }
    /// <summary>The cycling airlock this hatch closes (ship data <c>cabin.airlocks</c>), or empty for a plain hatch.</summary>
    [Export] public string AirlockId { get; set; } = "";
    /// <summary>Vessel-local centre of the clear opening in the hull.</summary>
    [Export] public Vector3 OpeningCenter { get; set; }
    /// <summary>Vessel-local outward direction through the opening (a side door: horizontal).</summary>
    [Export] public Vector3 OpeningNormal { get; set; } = Vector3.Left;
    /// <summary>Clear width and height of the opening, m.</summary>
    [Export] public Vector2 OpeningSize { get; set; } = new(0.9f, 1.9f);
    /// <summary>A plain hatch (no cycle) that stands open: a wreck's.</summary>
    [Export] public bool StartsOpen { get; set; }
    /// <summary>The outer hatch panel's surface; empty = plain hull plating.</summary>
    [Export] public Material? PanelMaterial { get; set; }

    public Simulation.Ships.AirlockCycle? Cycle => AirlockId == "" || Ship is not ShipController s ? null : s.State.Airlocks.FirstOrDefault(a => a.Id == AirlockId);

    /// <summary>Opened from inside for someone outside: a rescuer's hatch for the person it picks up (TD-083).</summary>
    public bool Unlocked { get; set; }

    public Airlock() => Prompt = "Open the outer hatch";

    bool _plainOpen;
    float _fraction;
    MeshInstance3D? _panel;
    CollisionShape3D? _collider;

    /// <summary>The outer hatch stands open.</summary>
    public bool OuterOpen => Cycle?.OuterOpen ?? _plainOpen;
    /// <summary>0 shut … 1 fully open (the panel slides aside; passable from half open).</summary>
    public float OpenFraction => _fraction;

    public Doorway Doorway => new(ToN(OpeningCenter), ToN(OpeningNormal.Normalized()), System.Numerics.Vector3.UnitY, OpeningSize.X / 2f, OpeningSize.Y / 2f);

    /// <summary>The hatch's frame in the vessel: Z out through the opening, Y up, X along the panel.</summary>
    Basis OpeningBasis
    {
        get
        {
            var z = OpeningNormal.Normalized();
            var x = Vector3.Up.Cross(z).Normalized();
            return new Basis(x, z.Cross(x), z);
        }
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        AddToGroup(Group);
    }

    public override void _Ready()
    {
        _plainOpen = StartsOpen;
        _fraction = StartsOpen ? 1f : 0f;
        if (OpeningSize.X <= 0f || Ship.GetNodeOrNull<ShipInterior>("Hull") is not { } grid) return;
        var size = new Vector3(OpeningSize.X + 0.1f, OpeningSize.Y + 0.1f, 0.06f);
        var shipLocal = new Transform3D(OpeningBasis, OpeningCenter);
        _panel = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = PanelMaterial ?? GD.Load<Material>("res://Assets/Materials/hull_plates.tres"),
            Transform = Transform.AffineInverse() * shipLocal,
        };
        AddChild(_panel);
        _collider = grid.AddCollider(new BoxShape3D { Size = size }, shipLocal);
    }

    public override void _Process(double delta)
    {
        _fraction = Mathf.MoveToward(_fraction, OuterOpen ? 1f : 0f, (float)delta / 1.2f);
        if (_panel != null)
        {
            var shipLocal = new Transform3D(OpeningBasis, OpeningCenter + OpeningBasis.X * (OpeningSize.X + 0.1f) * 0.95f * _fraction);
            _panel.Transform = Transform.AffineInverse() * shipLocal;
        }
        if (_collider != null) _collider.Disabled = _fraction > 0.5f;
        Prompt = OuterOpen ? "Shut the outer hatch"
               : Cycle is { OuterOpenable: false } ? "Outer hatch sealed: cycle the airlock first"
               : "Open the outer hatch";
    }

    public override void _PhysicsProcess(double delta) => UpdateRamp();

    public Vector3 OuterWorldPoint => Ship.GlobalTransform * OuterOffset;

    /// <summary>Opens or shuts the outer hatch. Opening needs the chamber at vacuum (a cycling airlock). False if it can't.</summary>
    public bool SetOuter(bool open)
    {
        if (Cycle is { } c)
        {
            if (open) return c.OpenOuter(outsidePressurised: Ship is ShipController { DockedAt: not null }); // shortcut: a docked ship's hangar counts as at pressure; cycling bays (TD-093) may say otherwise
            c.CloseOuter();
            return true;
        }
        _plainOpen = open;
        return true;
    }

    /// <summary>
    /// Opens from outside for someone whose own ship is <paramref name="own"/>: their own ship while it is whole and in
    /// play, a wreck, or a ship adrift (no working engine or reactor: nobody can fly it away, TD-075).
    /// </summary>
    public bool OpensFor(ShipController own) => Ship.Visible && Ship switch
    {
        Wreck => true,
        ShipController s when s == own || PlayerCharacter.OwnerOf(s) != null => !s.State.Destroyed, // friends' ships open to each other (TD-092)
        ShipController s => Unlocked || Simulation.Economy.Salvage.Adrift(s.State),
        _ => false,
    };

    /// <summary>The vessel as the HUD names it.</summary>
    public string Label(ShipController own) => Ship switch
    {
        Wreck w => $"wrecked {w.Model}",
        ShipController s when s == own => s.State.Definition.Model,
        ShipController s when PlayerCharacter.OwnerOf(s) is { } friend => $"{friend.Name}'s {s.State.Definition.Model}",
        ShipController s => Unlocked ? $"rescuer's {s.State.Definition.Model}" : $"adrift {s.State.Definition.Model}",
        _ => Ship.Name,
    };

    /// <summary>Inside, at the hatch: open or shut it.</summary>
    public override void Interact(PlayerCharacter player) => SetOuter(!OuterOpen);

    /// <summary>
    /// Outside, at the doorstep: open the hatch. A cycling airlock that isn't at vacuum starts pumping down first (by hand if
    /// the ship is dead). The body then floats in through the open doorway itself.
    /// </summary>
    public void Enter(PlayerCharacter player)
    {
        if (OuterOpen) return;
        if (Cycle is { OuterOpenable: false } cycle) { cycle.CycleOut(); return; }
        SetOuter(true);
    }

    /// <summary>The vessel as a moving frame (for <see cref="Handover"/>).</summary>
    public Handover.Frame Frame => FrameOf(Ship);

    /// <summary>The doorstep in world space.</summary>
    public Vector3 OuterPointNow => Ship.GlobalTransform * OuterOffset;

    /// <summary>
    /// A grid's host as a moving frame: a ship or wreck body, or a station (moving with its orbit). During the physics
    /// callbacks a body's node pose is the start of the step (measured: plain and custom-integrated bodies alike), the
    /// instant an EVA body is at before <c>MoveAndSlide</c> moves it on; pair them so (in orbit a step is ~270 m).
    /// </summary>
    public static Handover.Frame FrameOf(Node3D host)
    {
        var t = host.GlobalTransform;
        var q = t.Basis.Orthonormalized().GetRotationQuaternion();
        var (v, w) = host is RigidBody3D body ? (body.LinearVelocity, body.AngularVelocity) : (Vector3.Zero, Vector3.Zero);
        if (host is not RigidBody3D && FindAnchor(host) is { } anchor) v = anchor.RelativeVelocity;
        return new Handover.Frame(ToN(t.Origin), new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W), ToN(v), ToN(w));
    }

    static World.Stations.OrbitalAnchor? FindAnchor(Node node)
    {
        for (var n = node; n != null; n = n.GetParent())
            if (n is World.Stations.OrbitalAnchor anchor) return anchor;
        return null;
    }

    // ---- Docked: a ramp from the doorstep down to the station deck ----

    /// <summary>The ramp let down while docked, in the station grid's frame.</summary>
    public sealed class RampInfo
    {
        public ShipInterior Station = null!;
        /// <summary>Ship-local to station-local, fixed while docked (from the pad, not from the two bodies' node poses,
        /// which may be a tick apart while the station moves at km/s).</summary>
        public Transform3D ShipToStation;
        public float DeckY, Run, HalfWidth;
        public Vector3 Top, Out;
        internal CollisionShape3D InStation = null!, InShip = null!;
        internal MeshInstance3D Mesh = null!;

        /// <summary>Over the ramp's footprint (station-local), and how high above the deck.</summary>
        public bool Over(Vector3 stationLocal, out float aboveDeck)
        {
            aboveDeck = stationLocal.Y - DeckY;
            var d = stationLocal - Top;
            float along = d.X * Out.X + d.Z * Out.Z, side = d.X * Out.Z - d.Z * Out.X;
            return along > -0.3f && along < Run + 0.4f && Mathf.Abs(side) < HalfWidth + 0.3f;
        }
    }

    /// <summary>Body centre height above the deck below which a body walking down the ramp is on the station's deck.</summary>
    public const float OnDeckBelow = 1.05f;
    /// <summary>Body centre height above the deck above which a body walking up the ramp is on the ship's grid.</summary>
    public const float OnRampAbove = 1.25f;
    const float RampSlopeDeg = 30f;

    public RampInfo? Ramp { get; private set; }

    void UpdateRamp()
    {
        var port = (Ship as ShipController)?.DockedAt;
        if (port == null)
        {
            if (Ramp != null) { Ramp.InStation.QueueFree(); Ramp.InShip.QueueFree(); Ramp.Mesh.QueueFree(); Ramp = null; }
            return;
        }
        if (Ramp != null || OpeningSize.X <= 0f || Ship.GetNodeOrNull<ShipInterior>("Hull") is not { } grid) return;
        var station = port.StationGrid;
        var toStation = station.Host.GlobalTransform.AffineInverse() * port.GlobalTransform; // the ship sits exactly on the pad
        var space = GetWorld3D().DirectSpaceState;
        // Out of the doorway the walk first follows the ship's own walkable top (the Kestrel's hull, aft of its pod) to its
        // edge; the ramp goes down from there.
        var normal = OpeningNormal.Normalized();
        var outShip = new Vector3(normal.X, 0f, normal.Z).Normalized();
        var edge = OpeningCenter + Vector3.Down * (OpeningSize.Y / 2f);
        for (float d = 0.3f; d < 8f; d += 0.05f)
        {
            var at = OpeningCenter + Vector3.Down * (OpeningSize.Y / 2f) + outShip * d;
            var top = space.IntersectRay(PhysicsRayQueryParameters3D.Create(grid.ToProxy(at + Vector3.Up * 0.4f), grid.ToProxy(at + Vector3.Down * 0.6f), ShipInterior.GridLayer));
            if (top.Count == 0) break;
            edge = new Vector3(at.X, grid.ToShipLocal((Vector3)top["position"]).Y, at.Z);
        }
        var sill = toStation * (edge + Vector3.Up * 0.02f); // a hair above the walkway's edge: no lip to catch a foot walking up
        var outward = toStation.Basis * outShip;
        outward = new Vector3(outward.X, 0f, outward.Z).Normalized();
        var probe = sill + outward * 1.5f;
        var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(
            station.ToProxy(probe + Vector3.Up * 0.2f), station.ToProxy(probe + Vector3.Down * 20f), ShipInterior.GridLayer));
        if (hit.Count == 0) return; // nothing below to stand on: no ramp
        float deckY = station.ToShipLocal((Vector3)hit["position"]).Y;
        float drop = Mathf.Max(0.05f, sill.Y - deckY);
        float run = drop / Mathf.Tan(Mathf.DegToRad(RampSlopeDeg));
        var bottom = new Vector3(sill.X, deckY, sill.Z) + outward * run;
        var z = (bottom - sill).Normalized();
        var x = outward.Cross(Vector3.Up).Normalized();
        var y = z.Cross(x);
        if (y.Y < 0f) { x = -x; y = -y; }
        var size = new Vector3(OpeningSize.X, 0.08f, (bottom - sill).Length());
        var stationLocal = new Transform3D(new Basis(x, y, z), (sill + bottom) / 2f - y * 0.04f);
        var shipLocal = toStation.AffineInverse() * stationLocal;
        var shape = new BoxShape3D { Size = size };
        Ramp = new RampInfo
        {
            Station = station, ShipToStation = toStation, DeckY = deckY, Top = sill, Out = outward, Run = run, HalfWidth = OpeningSize.X / 2f,
            InStation = station.AddCollider(shape, stationLocal),
            InShip = grid.AddCollider(shape, shipLocal),
            Mesh = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = GD.Load<Material>("res://Assets/Materials/deck_plate.tres"),
                Transform = Transform.AffineInverse() * shipLocal,
            },
        };
        AddChild(Ramp.Mesh);
    }

    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
