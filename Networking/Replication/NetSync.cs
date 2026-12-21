using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// Co-op replication in the game scene (TD-077), at /root/Main/NetSync on every peer.
/// Host: runs the whole simulation as in single player, simulates a <see cref="CrewAvatar"/> per client from the input
/// it sends, and sends each ready client a <see cref="ShipSnapshot"/> 20 times a second.
/// Client: the scene becomes a view. Authority systems (economy, AI, combat, saves, the local player) are switched off,
/// the shared Kestrel is a puppet placed from interpolated snapshots via universe positions (each peer keeps its own
/// floating origin), nearby ships are puppets, and the client's camera rides its own crew body.
/// </summary>
public partial class NetSync : Node
{
    public const double SnapshotInterval = 0.05;
    public const double InterpolationDelay = 0.1;
    public const float NearbyShipRangeM = 30_000f;
    const string KestrelScene = "res://Scenes/Ships/Kestrel.tscn";

    ShipController _ship = null!;
    ShipInterior _hull = null!;
    PlayerCharacter _player = null!;
    StarSystemView _system = null!;
    Camera3D _eyes = null!;
    NetSession _session = null!;

    // Host
    readonly Dictionary<long, CrewAvatar> _crew = new();
    readonly HashSet<long> _ready = new();
    readonly Dictionary<ShipController, int> _shipIds = new();
    int _nextShipId = 1;
    double _hostTime, _sinceSnapshot;
    Label? _hostBanner;
    string _hostNote = "";

    // Client
    readonly List<ShipSnapshot> _snapshots = new();
    readonly Dictionary<long, MeshInstance3D> _crewBodies = new();
    readonly Dictionary<int, ShipController> _puppets = new();
    double _clientTime, _timeOffset;
    bool _haveOffset;
    uint _inputSeq;
    float _yaw, _pitch;
    int _badSnapshots;

    public bool IsHost => _session.Role == NetRole.Host;
    /// <summary>Host: seconds of simulation since the session's game scene started (the snapshots' clock).</summary>
    public double HostTime => _hostTime;
    bool Live => NetSession.Current == _session && _session.IsInsideTree();
    /// <summary>Client: the latest snapshot applied (HUD, tests).</summary>
    public ShipSnapshot? Latest { get; private set; }
    /// <summary>Client: host time the view currently shows (interpolated), and the universe position drawn for it.</summary>
    public double RenderHostTime { get; private set; }
    public UniversePosition RenderedShipPosition { get; private set; }
    /// <summary>Client: the own crew body's ship-local position as drawn; null until the host has spawned it.</summary>
    public Vector3? OwnCrewLocal { get; private set; }
    /// <summary>Test hook: overrides the keyboard's walk input on a client (null: read the keys).</summary>
    public Vector2? TestMove { get; set; }
    /// <summary>Host: the crew bodies by peer (tests, HUD).</summary>
    public IReadOnlyDictionary<long, CrewAvatar> Crew => _crew;

    public override void _Ready()
    {
        _session = NetSession.Current ?? throw new InvalidOperationException("NetSync needs a session");
        ProcessMode = ProcessModeEnum.Always;
        _ship = GetNode<ShipController>("../PlayerShip");
        _hull = _ship.GetNode<ShipInterior>("Hull");
        _player = GetNode<PlayerCharacter>("../Player");
        _system = GetNode<StarSystemView>("../StarSystem");
        _eyes = GetNode<Camera3D>("../PlayerEyes");
        if (IsHost)
        {
            Multiplayer.PeerDisconnected += RemoveCrew;
            BuildHostBanner();
        }
        else
        {
            ConfigureClientScene();
            RpcId(1, MethodName.ClientReady);
        }
    }

    // ---------------------------------------------------------------- host

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void ClientReady()
    {
        if (!IsHost) return;
        long peer = Multiplayer.GetRemoteSenderId();
        if (peer <= 1 || _crew.ContainsKey(peer)) return;
        float side = (_crew.Count % 2 == 0 ? 0.8f : -0.8f);
        var avatar = new CrewAvatar { Name = $"Crew{peer}", PeerId = peer, Grid = _hull, SpawnSide = side };
        AddChild(avatar);
        _crew[peer] = avatar;
        _ready.Add(peer);
        GD.Print($"[net] crew {peer} aboard");
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered, TransferChannel = 1)]
    void ClientInput(uint seq, float moveX, float moveZ, float yaw, bool jump)
    {
        if (IsHost && _crew.TryGetValue(Multiplayer.GetRemoteSenderId(), out var avatar)) avatar.SetInput(seq, new Vector2(moveX, moveZ), yaw, jump);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void ClientInteract()
    {
        if (IsHost && _crew.TryGetValue(Multiplayer.GetRemoteSenderId(), out var avatar)) avatar.ToggleNearestDoor();
    }

    void RemoveCrew(long peer)
    {
        _ready.Remove(peer);
        if (_crew.Remove(peer, out var avatar)) { avatar.QueueFree(); GD.Print($"[net] crew {peer} left"); }
    }

    void HostTick(double delta)
    {
        _hostTime += delta;
        _sinceSnapshot += delta;
        if (_sinceSnapshot < SnapshotInterval || _ready.Count == 0) return;
        _sinceSnapshot = 0;
        var bytes = BuildSnapshot().Encode();
        foreach (long peer in _ready) RpcId(peer, MethodName.HostSnapshot, bytes);
    }

    /// <summary>The host's view of the shared ship right now.</summary>
    public ShipSnapshot BuildSnapshot()
    {
        var s = _ship.State;
        var u = WorldOrigin.ToUniverse(_ship.GlobalPosition);
        var q = _ship.GlobalBasis.GetRotationQuaternion();
        var snap = new ShipSnapshot
        {
            HostTimeS = _hostTime,
            SystemTimeS = _system.TimeS,
            Position = new[] { u.X, u.Y, u.Z },
            Rotation = new[] { q.X, q.Y, q.Z, q.W },
            Velocity = new[] { _ship.LinearVelocity.X, _ship.LinearVelocity.Y, _ship.LinearVelocity.Z },
            AngularVelocity = new[] { _ship.AngularVelocity.X, _ship.AngularVelocity.Y, _ship.AngularVelocity.Z },
            Hull = s.HullIntegrity, Shield = s.ShieldCharge, Capacitor = s.CapacitorCharge, Propellant = s.Propellant,
            TemperatureK = s.Thermal.Temperature, PowerSupplyW = s.Power.Supply,
            TierDemandW = Enumerable.Range(0, PowerBus.TierCount).Select(t => s.Power.TierDemand((PowerTier)t)).ToArray(),
            PowerOrder = s.PowerOrder.ToArray().Select(t => (byte)t).ToArray(),
            Mode = (byte)s.Mode, FlightAssist = _ship.FlightAssist, Docked = _ship.DockedAt != null,
            ZoneAirKg = s.Atmosphere?.Zones.Select(z => z.AirMassKg).ToArray() ?? Array.Empty<float>(),
            DoorOpenFraction = s.Atmosphere?.Doors.Select(d => d.OpenFraction).ToArray() ?? Array.Empty<float>(),
        };
        if (HostBodyLocal() is { } host) snap.Crew.Add(new ShipSnapshot.CrewEntry(1, host.Local.X, host.Local.Y, host.Local.Z, host.Yaw, true));
        foreach (var (peer, avatar) in _crew)
        {
            var p = avatar.ShipLocal;
            snap.Crew.Add(new ShipSnapshot.CrewEntry(peer, p.X, p.Y, p.Z, avatar.Yaw, true));
        }
        foreach (var node in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup))
        {
            if (node is not ShipController other || other == _ship || !other.Visible || other.State == null || other.State.Destroyed) continue;
            if (other.GlobalPosition.DistanceTo(_ship.GlobalPosition) > NearbyShipRangeM) continue;
            if (!_shipIds.TryGetValue(other, out int id)) _shipIds[other] = id = _nextShipId++;
            var ou = WorldOrigin.ToUniverse(other.GlobalPosition);
            var oq = other.GlobalBasis.GetRotationQuaternion();
            snap.Ships.Add(new ShipSnapshot.ShipEntry(id, ou.X, ou.Y, ou.Z, oq.X, oq.Y, oq.Z, oq.W));
            if (snap.Ships.Count >= ShipSnapshot.MaxEntries) break;
        }
        return snap;
    }

    /// <summary>The host player's body in the shared ship (null when on EVA or on a station's deck).</summary>
    (Vector3 Local, float Yaw)? HostBodyLocal()
    {
        if (_player.State == PlayerCharacter.Mode.Seated && _player.Seat is { } seat)
            return (seat.EyeShipLocal.Origin - new Vector3(0f, 0.75f, 0f), 0f);
        if (_player.State == PlayerCharacter.Mode.OnFoot && _player.Interior == _hull)
            return (_hull.ToShipLocal(_player.GlobalPosition), _player.Rotation.Y);
        return null;
    }

    void BuildHostBanner()
    {
        var layer = new CanvasLayer { Layer = 5 };
        _hostBanner = new Label { Position = new Vector2(24, 8) };
        _hostBanner.AddThemeColorOverride("font_color", new Color(0.55f, 0.9f, 1f));
        layer.AddChild(_hostBanner);
        AddChild(layer);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (IsHost)
        {
            if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 })
                _hostNote = _session.Transport.Invite() ? "" : "  (no Steam overlay: friends can use Join game in Steam, or the lobby id)";
            return;
        }
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            var d = m.Relative * (0.0025f * Core.Config.GameSettings.LookSensitivity);
            _yaw = Mathf.Wrap(_yaw - d.X, -Mathf.Pi, Mathf.Pi);
            _pitch = Math.Clamp(_pitch + (Core.Config.GameSettings.InvertY ? d.Y : -d.Y), -1.5f, 1.5f);
        }
        else if (e.IsActionPressed("interact")) RpcId(1, MethodName.ClientInteract);
    }

    // ---------------------------------------------------------------- client

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable, TransferChannel = 2)]
    void HostSnapshot(byte[] data)
    {
        if (IsHost) return;
        ShipSnapshot snap;
        try { snap = ShipSnapshot.Decode(data); }
        catch (InvalidDataException ex) { if (_badSnapshots++ < 3) GD.PushWarning($"[net] dropped a bad snapshot: {ex.Message}"); return; }
        double target = snap.HostTimeS - _clientTime;
        if (!_haveOffset || Math.Abs(target - _timeOffset) > 0.5) { _timeOffset = target; _haveOffset = true; }
        else _timeOffset += (target - _timeOffset) * 0.05; // follow the host's clock gently (no jitter from packet timing)
        int at = _snapshots.FindLastIndex(x => x.HostTimeS < snap.HostTimeS) + 1;
        if (at < _snapshots.Count && _snapshots[at].HostTimeS == snap.HostTimeS) return;
        _snapshots.Insert(at, snap);
        if (_snapshots.Count > 32) _snapshots.RemoveAt(0);
    }

    /// <summary>Switches off what only the host may run, and turns the shared ship into a puppet.</summary>
    void ConfigureClientScene()
    {
        var root = GetParent();
        foreach (var name in new[] { "EconomyWorld", "TrafficController", "PatrolRotation", "CombatWorld", "ProjectileTracers", "ImpactEffects",
                                     "CockpitShake", "CockpitAudio", "PlayerRespawn", "ShipQuickSave", "PlayerInput", "Player", "PlayerEva",
                                     "DebugShipDamage", "PilotSuit", "NavigationComputer", "GravityField", "MiningLaser" })
            if (root.GetNodeOrNull(name) is { } node) node.ProcessMode = ProcessModeEnum.Disabled;
        foreach (var node in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup))
            if (node is ShipController other && other != _ship) other.QueueFree(); // the host's ships come as puppets
        _ship.NetPuppet = true;
        _ship.FreezeMode = RigidBody3D.FreezeModeEnum.Kinematic;
        _ship.Freeze = true;
        _player.Visible = false;
        var hud = root.GetNode<CanvasLayer>("HUD");
        foreach (var name in new[] { "FlightHud", "TradePanel" })
            if (hud.GetNodeOrNull<CanvasItem>(name) is { } item) { item.Visible = false; item.ProcessMode = ProcessModeEnum.Disabled; }
        hud.AddChild(new Presentation.HUD.CrewHud { Name = "CrewHud", Sync = this, Ship = _ship });
        _eyes.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _eyes.MakeCurrent();
    }

    void ClientPhysics(double delta)
    {
        _clientTime += delta;
        if (_snapshots.Count == 0) return;
        RenderHostTime = _clientTime + _timeOffset - InterpolationDelay;
        int b = _snapshots.FindIndex(x => x.HostTimeS >= RenderHostTime);
        if (b < 0) b = _snapshots.Count - 1; // nothing newer yet: hold the latest
        int a = Math.Max(0, b - 1);
        var sa = _snapshots[a];
        var sb = _snapshots[b];
        double span = sb.HostTimeS - sa.HostTimeS;
        float t = span <= 0 ? 1f : (float)Math.Clamp((RenderHostTime - sa.HostTimeS) / span, 0, 1);

        var (x, y, z) = ShipSnapshot.LerpPosition(sa, sb, RenderHostTime);
        RenderedShipPosition = new UniversePosition(x, y, z);
        var rotation = Quat(sa.Rotation).Slerp(Quat(sb.Rotation), t).Normalized();
        _ship.GlobalTransform = new Transform3D(new Basis(rotation), WorldOrigin.ToWorld(RenderedShipPosition));
        if (Latest != sb) { Latest = sb; ApplyState(sb); }
        UpdateCrew(sa, sb, t);
        UpdatePuppets(sa, sb, t);
        SendInput();
    }

    static Quaternion Quat(float[] q) => new(q[0], q[1], q[2], q[3]);

    /// <summary>The ShipState values HUD, cockpit screens and doors read, from the host.</summary>
    void ApplyState(ShipSnapshot snap)
    {
        var s = _ship.State;
        s.Restore(snap.Hull, snap.Shield, snap.Capacitor, snap.Propellant, snap.TemperatureK);
        var order = snap.PowerOrder.Select(o => (PowerTier)o).ToArray();
        if (PowerBus.IsServeOrder(order)) s.Power.Resolve(snap.PowerSupplyW, snap.TierDemandW, order);
        if (Enum.IsDefined(typeof(ShipMode), (int)snap.Mode)) s.SetMode((ShipMode)snap.Mode);
        _ship.FlightAssist = snap.FlightAssist;
        _system.SetTime(snap.SystemTimeS);
        if (s.Atmosphere is { } air)
        {
            if (snap.ZoneAirKg.Length == air.Zones.Count)
                for (int i = 0; i < air.Zones.Count; i++) air.Zones[i].AirMassKg = Math.Max(0f, snap.ZoneAirKg[i]);
            if (snap.DoorOpenFraction.Length == air.Doors.Count)
                for (int i = 0; i < air.Doors.Count; i++) { air.Doors[i].OpenFraction = Math.Clamp(snap.DoorOpenFraction[i], 0f, 1f); air.Doors[i].Open = snap.DoorOpenFraction[i] > 0.5f; }
        }
    }

    void UpdateCrew(ShipSnapshot sa, ShipSnapshot sb, float t)
    {
        long me = Multiplayer.GetUniqueId();
        var seen = new HashSet<long>();
        var shipXform = _ship.GlobalTransform;
        foreach (var c in sb.Crew)
        {
            seen.Add(c.PeerId);
            var to = new Vector3(c.X, c.Y, c.Z);
            var from = sa.Crew.FirstOrDefault(p => p.PeerId == c.PeerId) is { PeerId: not 0 } prev ? new Vector3(prev.X, prev.Y, prev.Z) : to;
            var local = from.Lerp(to, t);
            if (c.PeerId == me) { OwnCrewLocal = local; continue; }
            if (!_crewBodies.TryGetValue(c.PeerId, out var body)) { body = CrewBody.Create(); AddChild(body); _crewBodies[c.PeerId] = body; }
            body.Visible = c.Visible;
            body.GlobalTransform = shipXform * new Transform3D(new Basis(Vector3.Up, c.Yaw), local);
        }
        foreach (var gone in _crewBodies.Keys.Where(k => !seen.Contains(k)).ToList()) { _crewBodies[gone].QueueFree(); _crewBodies.Remove(gone); }
    }

    void UpdatePuppets(ShipSnapshot sa, ShipSnapshot sb, float t)
    {
        var seen = new HashSet<int>();
        foreach (var e in sb.Ships)
        {
            seen.Add(e.NetId);
            if (!_puppets.TryGetValue(e.NetId, out var puppet))
            {
                puppet = GD.Load<PackedScene>(KestrelScene).Instantiate<ShipController>();
                puppet.Name = $"NetShip{e.NetId}";
                puppet.NetPuppet = true;
                puppet.FreezeMode = RigidBody3D.FreezeModeEnum.Kinematic;
                puppet.Freeze = true;
                GetParent().AddChild(puppet);
                puppet.RemoveFromGroup(WorldOrigin.Group); // placed from universe positions every tick, never parked
                puppet.RemoveFromGroup(Gameplay.Combat.CombatWorld.ShipGroup);
                _puppets[e.NetId] = puppet;
            }
            var prev = sa.Ships.FirstOrDefault(p => p.NetId == e.NetId);
            bool has = prev.NetId == e.NetId;
            var pos = has ? new UniversePosition(prev.X + (e.X - prev.X) * t, prev.Y + (e.Y - prev.Y) * t, prev.Z + (e.Z - prev.Z) * t) : new UniversePosition(e.X, e.Y, e.Z);
            var q = new Quaternion(e.Qx, e.Qy, e.Qz, e.Qw).Normalized();
            if (has) q = new Quaternion(prev.Qx, prev.Qy, prev.Qz, prev.Qw).Normalized().Slerp(q, t);
            puppet.GlobalTransform = new Transform3D(new Basis(q), WorldOrigin.ToWorld(pos));
        }
        foreach (var gone in _puppets.Keys.Where(k => !seen.Contains(k)).ToList()) { _puppets[gone].QueueFree(); _puppets.Remove(gone); }
    }

    void SendInput()
    {
        bool menu = Input.MouseMode != Input.MouseModeEnum.Captured;
        var move = TestMove ?? (menu ? Vector2.Zero : Input.GetVector("move_left", "move_right", "move_forward", "move_back"));
        bool jump = !menu && TestMove == null && Input.IsActionJustPressed("jump");
        RpcId(1, MethodName.ClientInput, ++_inputSeq, move.X, move.Y, _yaw, jump);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Live) return; // the session ended (the scene is about to go)
        if (IsHost) HostTick(delta);
        else ClientPhysics(delta);
    }

    public override void _Process(double delta)
    {
        if (IsHost)
        {
            if (_hostBanner != null)
                _hostBanner.Text = $"CO-OP HOST  {_session.Transport.Status}  ·  {_crew.Count} CREW ABOARD  ·  F3 INVITE FRIENDS{_hostNote}";
            return;
        }
        if (OwnCrewLocal is not { } local) return;
        var ship = _ship.GetGlobalTransformInterpolated();
        _eyes.GlobalTransform = ship * new Transform3D(Basis.FromEuler(new Vector3(_pitch, _yaw, 0f)), local + Vector3.Up * 0.75f);
    }

    public override void _ExitTree()
    {
        if (IsHost) foreach (var avatar in _crew.Values) avatar.QueueFree();
    }
}
