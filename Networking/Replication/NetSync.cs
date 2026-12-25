using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using ByteNOVA.Simulation.Universe;
using ByteNOVA.World.Universe;
using Godot;

namespace ByteNOVA.Networking.Replication;

/// <summary>
/// Co-op replication in the game scene (TD-077), at /root/Main/NetSync on every peer.
/// Host: runs the whole simulation as in single player, simulates a <see cref="RemotePlayer"/> per client from the input
/// it sends, and sends each ready client a <see cref="ShipSnapshot"/> 20 times a second.
/// Client: see NetSync.Client.cs.
/// </summary>
public partial class NetSync : Node
{
    public const double SnapshotInterval = 0.05;
    public const double InterpolationDelay = 0.1;
    public const float NearbyShipRangeM = 30_000f;
    const string KestrelScene = "res://Scenes/Ships/Kestrel.tscn";

    ShipController _ship = null!;
    ShipInterior _hull = null!;

    /// <summary>
    /// On the host, the host's player ship; on a client, the vessel the client is in. Switching hulls (TD-086, <see cref="PlayerShipSwap"/>) sets it: on the host
    /// the crew bodies come aboard the new hull; on a client the new hull becomes the puppet.
    /// </summary>
    public ShipController Ship
    {
        get => _ship;
        set
        {
            if (value == _ship || value == null) return;
            var old = _ship;
            _ship = value;
            _hull = value.GetNode<ShipInterior>("Hull");
            if (old == null) return;
            if (IsHost)
                foreach (var guest in _crew.Values.Where(c => !c.Player.HasShip)) guest.Player.TakeShip(value); // guests come along to the new hull
            else MakePuppet(value);
        }
    }
    PlayerCharacter _player = null!;
    StarSystemView _system = null!;
    Camera3D _eyes = null!;
    WorldOrigin _origin = null!;
    GravityField _gravity = null!;
    NetSession _session = null!;

    // Host
    readonly Dictionary<long, RemotePlayer> _crew = new();
    readonly HashSet<long> _ready = new();
    readonly Dictionary<ShipController, int> _shipIds = new();
    int _nextShipId = 1;
    double _hostTime, _sinceSnapshot;
    Label? _hostBanner;
    string _hostNote = "";

    // Client
    readonly List<ShipSnapshot> _snapshots = new();
    readonly Dictionary<long, SuitBody> _crewBodies = new();
    /// <summary>Client: the bodies drawn for the other people aboard, by peer (tests).</summary>
    public IReadOnlyDictionary<long, SuitBody> CrewBodies => _crewBodies;
    readonly Dictionary<int, ShipController> _puppets = new();
    double _clientTime, _timeOffset;
    bool _haveOffset;
    uint _inputSeq;
    int _badSnapshots;
    Gameplay.Combat.CombatWorld _combat = null!;
    readonly Dictionary<string, Dictionary<int, double>> _sentCuts = new();
    double _sinceRocks;
    MeshInstance3D? _tracers;
    ImmediateMesh? _tracerMesh;
    /// <summary>Client: effects and the most rounds in one snapshot seen so far (tests).</summary>
    public int EffectsReceived { get; private set; }
    public int MostRoundsSeen { get; private set; }

    public bool IsHost => _session.Role == NetRole.Host;
    /// <summary>Host: seconds of simulation since the session's game scene started (the snapshots' clock).</summary>
    public double HostTime => _hostTime;
    /// <summary>Everything sent goes through here, so tests can have a bad line.</summary>
    readonly LagSimulator _line = new();
    void Send(bool reliable, Action send) => _line.Send(reliable, () => { if (Live) send(); });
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
    public IReadOnlyDictionary<long, RemotePlayer> Crew => _crew;

    public override void _Ready()
    {
        _session = NetSession.Current ?? throw new InvalidOperationException("NetSync needs a session");
        ProcessMode = ProcessModeEnum.Always;
        Ship = GetNode<PlayerCharacter>("../Player").OwnShip;
        _player = GetNode<PlayerCharacter>("../Player");
        _system = GetNode<StarSystemView>("../StarSystem");
        _eyes = GetNode<Camera3D>("../PlayerEyes");
        _combat = GetNode<Gameplay.Combat.CombatWorld>("../CombatWorld");
        _origin = GetNode<WorldOrigin>("../WorldOrigin");
        _gravity = GetNode<GravityField>("../GravityField");
        GuestBerths.Build(GetTree());
        if (IsHost)
        {
            AddChild(new Bubbles { Name = "Bubbles", Origin = _origin });
            AddChild(new CoopShips { Name = "CoopShips", Combat = _combat });
            Multiplayer.PeerDisconnected += RemoveCrew;
            BuildHostBanner();
            _combat.ShipEventRaised += OnShipEvent;
            _combat.Burst += (bubble, at, missile) => _effects.Add((missile switch { null => EffectBatch.Kind.RockHit, true => EffectBatch.Kind.MissileHit, false => EffectBatch.Kind.MissileMiss }, null, bubble, at, 0f));
        }
        else
        {
            ConfigureClientScene();
            // Diagnostics: --net-yaw=deg starts the client looking that way (render the host's body from the client).
            if (OS.GetCmdlineUserArgs().FirstOrDefault(x => x.StartsWith("--net-yaw=")) is { } yawArg && float.TryParse(yawArg[10..], System.Globalization.CultureInfo.InvariantCulture, out float yawDeg))
                _player.SetLook(Mathf.DegToRad(yawDeg), 0f);
            // Who we are goes with the hello, so the host dresses our crew body right from the start (TD-088).
            SendHello();
        }
    }

    double _sinceHello;
    void SendHello() => RpcId(1, MethodName.ClientReady, System.Text.Json.JsonSerializer.Serialize(PlayerProfile.Current, Simulation.Ships.DataJson.Options));

    // ---------------------------------------------------------------- references: what snapshots measure places from

    static UniversePosition Minus(UniversePosition a, UniversePosition b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    /// <summary>How fast the local frame round a node moves through the system, m/s.</summary>
    Vector3 FrameVelocity(Node node) => _gravity.FrameVelocity(WorldOrigin.Of(node));

    static World.Stations.OrbitalAnchor? StationOf(Node? node)
    {
        for (; node != null; node = node.GetParent()) if (node is World.Stations.OrbitalAnchor anchor) return anchor;
        return null;
    }

    /// <summary>Where a reference is at a system time, and its velocity through the system.</summary>
    (UniversePosition At, Vector3 Velocity) Reference(string id, double timeS)
    {
        if (id == "") return default;
        if (GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group).OfType<World.Stations.OrbitalAnchor>().FirstOrDefault(a => a.MarketId == id) is { } station)
            return (station.UniversePosAt(timeS), station.RelativeVelocity + (station.Orbits ? G(_system.System.VelocityOf(station.Body, timeS) - default(UniversePosition)) : Vector3.Zero));
        return _system.System.Bodies.Any(b => b.Id == id) ? (_system.System.PositionOf(id, timeS), G(_system.System.VelocityOf(id, timeS) - default(UniversePosition))) : default;
    }

    /// <summary>What to measure a place from: the station within reach, else the body whose pull rules there, else the star.</summary>
    (string Id, (UniversePosition At, Vector3 Velocity) Now) ReferenceFor(Node3D vessel)
    {
        string id = GetTree().GetNodesInGroup(World.Stations.OrbitalAnchor.Group).OfType<World.Stations.OrbitalAnchor>()
            .Where(a => a.MarketId != "" && a.UniversePos.DistanceTo(WorldOrigin.ToUniverse(vessel)) < ShipController.ReferenceRangeM)
            .MinBy(a => a.UniversePos.DistanceTo(WorldOrigin.ToUniverse(vessel)))?.MarketId ?? WorldOrigin.Of(vessel).Frame?.Id ?? "";
        return (id, Reference(id, _system.TimeS));
    }

    // ---------------------------------------------------------------- host

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void ClientReady(string profileJson)
    {
        if (!IsHost) return;
        long peer = Multiplayer.GetRemoteSenderId();
        if (peer <= 1 || _crew.ContainsKey(peer)) return;
        SpawnCrew(peer, PeerProfile(profileJson));
        _ready.Add(peer);
        GD.Print($"[net] crew {peer} aboard");
        foreach (var (fieldId, cut) in Sectors.Map.CaptureCut()) // everything cut so far, loaded or not; changes follow as they happen
            RpcId(peer, MethodName.RockCuts, fieldId, cut.Keys.ToArray(), cut.Values.ToArray());
    }

    void SpawnCrew(long peer, Simulation.Crew.CharacterProfile profile)
    {
        float side = (_crew.Count % 2 == 0 ? 0.8f : -0.8f);
        var avatar = new RemotePlayer { Name = $"Remote{peer}", PeerId = peer, Key = _session.Transport.IdentityOf(peer) ?? $"name:{profile.Name}", Aboard = _hull, Combat = _combat, SpawnSide = side, Profile = profile };
        AddChild(avatar);
        _crew[peer] = avatar;
    }

    /// <summary>A client's latest input frames (<see cref="InputPacket"/>).</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable, TransferChannel = 1)]
    void ClientInput(byte[] data)
    {
        if (!IsHost || !_crew.TryGetValue(Multiplayer.GetRemoteSenderId(), out var who)) return;
        try { foreach (var frame in InputPacket.Decode(data)) who.Receive(frame); }
        catch (InvalidDataException) { } // a broken or hostile client's packet: ignored
    }

    /// <summary>Client: play (or with "" stop) an emote; the host plays it on our crew body for everyone (TD-094).</summary>
    public void SendEmote(string id) => RpcId(1, MethodName.ClientEmote, id);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void ClientEmote(string id)
    {
        if (!IsHost || !_crew.TryGetValue(Multiplayer.GetRemoteSenderId(), out var avatar)) return;
        if (EmoteLibrary.Catalog.Find(id) is { } emote) avatar.Body.PlayEmote(emote); // the client checked its own rules; an unknown id is ignored
        else avatar.Body.StopEmote();
    }

    /// <summary>A client pressed a key (index into <see cref="InputPacket.Presses"/>) in input frame <paramref name="seq"/>.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void ClientPress(uint seq, byte key)
    {
        if (IsHost && key < InputPacket.Presses.Length && _crew.TryGetValue(Multiplayer.GetRemoteSenderId(), out var who)) who.Press(seq, InputPacket.Presses[key]);
    }

    /// <summary>Whose player this is: 1 = the host's own.</summary>
    long PeerOf(PlayerCharacter p) => _crew.Values.FirstOrDefault(c => c.Player == p)?.PeerId ?? 1L;

    void RemoveCrew(long peer)
    {
        _ready.Remove(peer);
        if (_crew.Remove(peer, out var avatar)) { avatar.QueueFree(); GD.Print($"[net] crew {peer} left"); }
    }

    void HostTick(double delta)
    {
        _hostTime += delta;
        _sinceSnapshot += delta;
        if (_ready.Count == 0) { _effects.Clear(); return; }
        if (_effects.Count > 0)
        {
            foreach (long peer in _ready)
                if (EffectsFor(_crew[peer]) is { Count: > 0 } seen && EffectBatch.Encode(seen) is var batch) Send(true, () => { if (_ready.Contains(peer)) RpcId(peer, MethodName.HostEffects, batch); });
            _effects.Clear();
        }
        _sinceRocks += delta;
        if (_sinceRocks >= 1.0) { _sinceRocks = 0; SendRockChanges(); }
        if (_sinceSnapshot < SnapshotInterval) return;
        _sinceSnapshot = 0;
        foreach (long peer in _ready)
        {
            var bytes = BuildSnapshot(_crew[peer]).Encode(ShipSnapshot.PacketBytes);
            Send(false, () => { if (_ready.Contains(peer)) RpcId(peer, MethodName.HostSnapshot, bytes); });
        }
    }

    /// <summary>What a client is told right now (null: as the host's own player would be).</summary>
    public ShipSnapshot BuildSnapshot(RemotePlayer? who = null)
    {
        var p = who?.Player ?? _player;
        var vessel = p.Vessel; // the snapshot is centred on what carries them
        var ship = p.State != PlayerCharacter.Mode.Eva && p.Interior.Ship is { } inside ? inside : p.HasShip ? p.OwnShip : _ship;
        var s = ship.State;
        var eye = WorldOrigin.ToUniverse(vessel);
        var (reference, from) = ReferenceFor(vessel);
        var at = Minus(eye, from.At);
        var q = ship.GlobalBasis.GetRotationQuaternion();
        var v = ship.LinearVelocity + FrameVelocity(ship) - from.Velocity;
        var away = _origin.UniverseOf(ship) - eye;
        var (health, stores) = s.Mirrored();
        var snap = new ShipSnapshot
        {
            HostTimeS = _hostTime,
            SystemTimeS = _system.TimeS,
            Reference = reference,
            Position = new[] { at.X, at.Y, at.Z },
            ShipId = ShipId(ship), ShipOffset = new[] { away.X, away.Y, away.Z },
            Rotation = new[] { q.X, q.Y, q.Z, q.W },
            Velocity = new[] { v.X, v.Y, v.Z },
            AngularVelocity = new[] { ship.AngularVelocity.X, ship.AngularVelocity.Y, ship.AngularVelocity.Z },
            Hull = s.HullIntegrity, Shield = s.ShieldCharge, Capacitor = s.CapacitorCharge, Propellant = s.Propellant,
            TemperatureK = s.Thermal.Temperature, PowerSupplyW = s.Power.Supply,
            TierDemandW = Enumerable.Range(0, PowerBus.TierCount).Select(t => s.Power.TierDemand((PowerTier)t)).ToArray(),
            PowerOrder = s.PowerOrder.ToArray().Select(t => (byte)t).ToArray(),
            Mode = (byte)s.Mode, FlightAssist = ship.FlightAssist, Docked = ship.DockedAt != null,
            ZoneAirKg = s.Atmosphere?.Zones.Select(z => z.AirMassKg).ToArray() ?? Array.Empty<float>(),
            DoorOpenFraction = s.Atmosphere?.Doors.Select(d => d.OpenFraction).ToArray() ?? Array.Empty<float>(),
            Components = health, Stores = stores,
            Drive = (byte)(s.Drive?.State ?? LongRangeDrive.DriveState.Idle), DriveSpeedMps = s.Drive?.SpeedMps ?? 0,
            Destination = NavOf(ship)?.Target.Name ?? "",
            Cargo = s.Cargo.Goods.Take(ShipSnapshot.MaxGoods).Select(id => new ShipSnapshot.Good(id, (float)s.Cargo.Tonnes(id))).ToList(),
            LockId = s.Sensors.LockTargetId is { } target && _combat.ShipById(target) is { } locked ? ShipId(locked) : 0,
            LockStatus = (byte)s.Sensors.LockStatus, LockProgress = s.Sensors.LockProgress,
        };
        foreach (var (player, entry) in _crew.Values.Select(c => (c.Player, CrewBody.WithEmote(c.ToEntry(), c.Body, _hostTime))).Prepend((_player, _player.Body?.Body is { } hostBody ? CrewBody.WithEmote(HostEntry(), hostBody, _hostTime) : HostEntry())))
            if (Placed(player, entry, ship, vessel, reference) is { } placed) snap.Crew.Add(placed);
        // The nearest first: what doesn't fit the packet is left out from the end.
        foreach (var other in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup).OfType<ShipController>()
                     .Where(o => o != ship && o.Visible && o.State is { Destroyed: false } && WorldOrigin.Together(o, vessel) && o.GlobalPosition.DistanceTo(vessel.GlobalPosition) <= NearbyShipRangeM)
                     .OrderBy(o => o.GlobalPosition.DistanceSquaredTo(vessel.GlobalPosition)).Take(ShipSnapshot.MaxEntries))
        {
            int id = ShipId(other);
            var o = other.GlobalPosition - vessel.GlobalPosition;
            var oq = other.GlobalBasis.GetRotationQuaternion();
            bool name = who == null || Introduce(who, id);
            snap.Ships.Add(new ShipSnapshot.ShipEntry(id, o.X, o.Y, o.Z, oq.X, oq.Y, oq.Z, oq.W, name ? other.SceneFilePath : "", name ? other.DefinitionPath : "", name ? other.Faction : ""));
        }
        var origin = vessel.GlobalPosition;
        void Tracers(IEnumerable<(System.Numerics.Vector3 P, System.Numerics.Vector3 V)> items, List<ShipSnapshot.Tracer> into)
        {
            foreach (var (pos, vel) in items)
            {
                var rel = new Vector3(pos.X, pos.Y, pos.Z) - origin;
                if (rel.Length() > TracerRangeM) continue;
                into.Add(new ShipSnapshot.Tracer(rel.X, rel.Y, rel.Z, vel.X, vel.Y, vel.Z));
                if (into.Count >= ShipSnapshot.MaxTracers) break;
            }
        }
        var around = _combat.Around(vessel);
        Tracers(around.Rounds.Select(r => (r.Position, r.Velocity)), snap.Rounds);
        Tracers(around.Missiles.Select(m => (m.Position, m.Velocity)), snap.Missiles);
        if (s.Fires is { } fires) foreach (var f in fires.Fires.Take(255)) snap.Fires.Add(new(f.Component.Slot, f.Intensity, f.FuelKg));
        if (s.Atmosphere is { } air) foreach (var b in air.Breaches.Take(255)) snap.Breaches.Add(new(b.LocalPoint.X, b.LocalPoint.Y, b.LocalPoint.Z, b.AreaM2));
        snap.SharedScene = ship.SceneFilePath;
        snap.SeatOccupants = ship.GetChildren().OfType<PilotSeat>().Take(ShipSnapshot.MaxSeats)
            .Select(seat => seat.Occupant switch { PlayerCharacter sitting => PeerOf(sitting), _ => 0L }).ToArray();
        foreach (var t in s.Turrets.Take(ShipSnapshot.MaxSeats)) snap.Turrets.Add(new(t.Yaw, t.Pitch));
        if (who == null) return snap;
        bool eva = p.State == PlayerCharacter.Mode.Eva;
        var body = eva ? p.Eva.Velocity + FrameVelocity(p.Eva) - from.Velocity : p.Velocity;
        var life = who.Respawn;
        snap.You = new(who.AckSeq, eva ? (byte)2 : p.State == PlayerCharacter.Mode.Seated ? (byte)1 : p.Interior.Host is Wreck ? (byte)3 : (byte)0, p.HasShip, p.HasShip && ship == p.OwnShip,
            body.X, body.Y, body.Z, who.Mine?.Account.Credits ?? 0, who.SuitAir?.Oxygen.RemainingS ?? float.MaxValue, who.SuitAir?.Oxygen.HypoxiaS ?? 0f,
            life?.RespawnIn ?? 0f, life is { RespawnIn: > 0f } ? life.LastCause : "", p.Eva.Carried?.Good ?? "", (float)(p.Eva.Carried?.Tonnes ?? 0), p.Eva.Pack.RemainingDeltaV,
            p.Eva.Notice.Length <= ShipSnapshot.MaxText ? p.Eva.Notice : "");
        return snap;
    }

    public const float TracerRangeM = 5000f;
    /// <summary>People farther than this from a client aren't told to it, m.</summary>
    const float PeopleRangeM = 2000f;

    /// <summary>Tells a client a ship's model the first few times it is mentioned and every second after (packets get lost).</summary>
    bool Introduce(RemotePlayer who, int shipId)
    {
        int told = _told.GetValueOrDefault((who.PeerId, shipId));
        _told[(who.PeerId, shipId)] = told + 1;
        return told < 3 || (told + shipId) % 20 == 0;
    }
    readonly Dictionary<(long Peer, int Ship), int> _told = new();

    NavigationComputer? NavOf(ShipController ship) => GetTree().GetNodesInGroup(NavigationComputer.Group).OfType<NavigationComputer>().FirstOrDefault(n => n.Ship == ship);

    /// <summary>A crew entry for someone a client may see, saying what they stand on; null if they are elsewhere.</summary>
    ShipSnapshot.CrewEntry? Placed(PlayerCharacter p, ShipSnapshot.CrewEntry entry, ShipController centre, Node3D eye, string reference)
    {
        if (!WorldOrigin.Together(p.Vessel, eye) || p.Vessel.GlobalPosition.DistanceTo(eye.GlobalPosition) > PeopleRangeM) return null;
        Transform3D floating;
        if (p.State == PlayerCharacter.Mode.Eva) floating = p.Eva.GlobalTransform;
        else if (p.Interior.Ship is { } ship) return entry with { On = ship == centre ? ShipSnapshot.Aboard : ShipId(ship) };
        else if (p.Interior.Host is Wreck wreck) floating = wreck.GlobalTransform * new Transform3D(new Basis(Vector3.Up, p.LookYaw), new Vector3(entry.X, entry.Y, entry.Z));
        else return StationOf(p.Interior.Host)?.MarketId == reference ? entry with { On = ShipSnapshot.OnStation } : null;
        var at = floating.Origin - eye.GlobalPosition;
        var q = floating.Basis.GetRotationQuaternion();
        return entry with { On = ShipSnapshot.Floating, X = at.X, Y = at.Y, Z = at.Z, Qx = q.X, Qy = q.Y, Qz = q.Z, Qw = q.W };
    }

    /// <summary>Each ship's id towards the clients (0 = none).</summary>
    int ShipId(ShipController ship)
    {
        if (!_shipIds.TryGetValue(ship, out int id)) _shipIds[ship] = id = _nextShipId++;
        return id;
    }

    /// <summary>What happened this tick: on a ship (point in its frame) or at a point in a bubble.</summary>
    readonly List<(EffectBatch.Kind Kind, ShipController? Ship, Bubble In, Vector3 At, float Amount)> _effects = new();

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind is not (ShipEventKind.ShieldHit or ShipEventKind.HullHit or ShipEventKind.Destroyed)) return;
        var kind = e.Kind switch { ShipEventKind.ShieldHit => EffectBatch.Kind.ShieldHit, ShipEventKind.HullHit => EffectBatch.Kind.HullHit, _ => EffectBatch.Kind.Destroyed };
        _effects.Add((kind, ship, WorldOrigin.Of(ship), new Vector3(e.LocalPoint.X, e.LocalPoint.Y, e.LocalPoint.Z), e.Amount));
    }

    /// <summary>The effects a client is near enough to see, points as offsets from what carries it.</summary>
    List<EffectBatch.Effect> EffectsFor(RemotePlayer who)
    {
        var vessel = who.Player.Vessel;
        var bubble = WorldOrigin.Of(vessel);
        var seen = new List<EffectBatch.Effect>();
        foreach (var (kind, ship, where, at, amount) in _effects)
        {
            if (where != bubble || ship != null && !IsInstanceValid(ship)) continue;
            var rel = (ship?.GlobalPosition ?? at) - vessel.GlobalPosition;
            if (rel.Length() > NearbyShipRangeM) continue;
            var point = ship != null ? at : rel;
            seen.Add(new(kind, ship != null ? ShipId(ship) : -1, point.X, point.Y, point.Z, amount));
        }
        return seen;
    }

    World.Universe.SectorStreamer Sectors => (World.Universe.SectorStreamer)GetTree().GetFirstNodeInGroup(World.Universe.SectorStreamer.GroupName);

    void SendRockChanges()
    {
        foreach (var (fieldId, now) in Sectors.Map.CaptureCut())
        {
            var sent = _sentCuts.TryGetValue(fieldId, out var d) ? d : _sentCuts[fieldId] = new();
            var changed = now.Where(kv => !sent.TryGetValue(kv.Key, out double was) || was != kv.Value).ToList();
            if (changed.Count == 0) continue;
            foreach (var (i, kg) in changed) sent[i] = kg;
            foreach (long peer in _ready) RpcId(peer, MethodName.RockCuts, fieldId, changed.Select(c => c.Key).ToArray(), changed.Select(c => c.Value).ToArray());
        }
    }

    /// <summary>A peer's character from its hello: size-limited, parsed, sanitized; anything wrong gives a default character.</summary>
    static Simulation.Crew.CharacterProfile PeerProfile(string json)
    {
        if (json is not { Length: > 0 and <= 4096 }) return new Simulation.Crew.CharacterProfile();
        try
        {
            return (System.Text.Json.JsonSerializer.Deserialize<Simulation.Crew.CharacterProfile>(json, Simulation.Ships.DataJson.Options) ?? new()).Sanitized(SuitLibrary.Catalog);
        }
        catch (System.Text.Json.JsonException) { return new Simulation.Crew.CharacterProfile(); }
    }

    /// <summary>The host player's crew entry: where in their grid, and how their body is posed (seated, crouched, reaching, carrying).</summary>
    ShipSnapshot.CrewEntry HostEntry()
    {
        bool seated = _player.State == PlayerCharacter.Mode.Seated && _player.Seat != null;
        var local = seated ? _player.SeatedEyeShipLocal.Origin - new Vector3(0f, 0.75f, 0f) : _player.Interior.ToShipLocal(_player.GlobalPosition);
        var body = _player.Body?.Body;
        var reach = _player.Body?.ReachShipLocal;
        return new ShipSnapshot.CrewEntry(1, local.X, local.Y, local.Z, seated ? 0f : _player.LookYaw, true, (byte)(body?.Pose ?? SuitBody.Stance.Stand),
            _player.State == PlayerCharacter.Mode.OnFoot ? _player.LookPitch : 0f, (byte)(body?.Carry ?? SuitBody.CarryKind.None), seated ? (byte)0 : ShipSnapshot.NoSeat,
            reach != null, reach?.X ?? 0f, reach?.Y ?? 0f, reach?.Z ?? 0f).WithLook(_player.Profile);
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
        if (!_player.InputLocked) foreach (var key in InputPacket.Presses) if (e.IsActionPressed(key)) SendPress(key);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Live) return; // the session ended (the scene is about to go)
        _line.Flush();
        if (IsHost) HostTick(delta);
        else
        {
            // The host may still be loading its world and miss the first hello; it ignores repeats once we're aboard.
            if (_snapshots.Count == 0 && (_sinceHello += delta) >= 2) { _sinceHello = 0; SendHello(); }
            ClientPhysics(delta);
        }
    }

    public override void _Process(double delta)
    {
        if (IsHost)
        {
            if (_hostBanner != null)
                _hostBanner.Text = $"CO-OP HOST  {_session.Transport.Status}  ·  {_crew.Count} CREW ABOARD  ·  F3 INVITE FRIENDS{_hostNote}";
            return;
        }
        if (!Live) return; // the session ended (the scene is about to go)
        DrawTracers();
    }

    public override void _ExitTree()
    {
        if (IsHost) foreach (var avatar in _crew.Values) avatar.QueueFree();
    }
}
