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

    /// <summary>
    /// The shared ship: the host's player ship. Switching hulls (TD-086, <see cref="PlayerShipSwap"/>) sets it: on the host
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
    float _yaw, _pitch;
    /// <summary>Client look angles, also used to orient the client's first-person body upright on the deck.</summary>
    public float ClientYaw => _yaw;
    public float ClientPitch => _pitch;
    /// <summary>Client: crouched (C toggles), sent to the host with the input.</summary>
    public bool ClientCrouching { get; private set; }
    float _clientCrouchBlend;
    int _badSnapshots;
    Gameplay.Combat.CombatWorld _combat = null!;
    readonly List<EffectBatch.Effect> _effects = new();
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
        GuestBerths.Build(GetTree());
        if (IsHost)
        {
            AddChild(new Bubbles { Name = "Bubbles", Origin = GetNode<WorldOrigin>("../WorldOrigin") });
            AddChild(new CoopShips { Name = "CoopShips", Combat = _combat });
            Multiplayer.PeerDisconnected += RemoveCrew;
            BuildHostBanner();
            _combat.ShipEventRaised += OnShipEvent;
            _combat.MissileDetonated += (at, hit) => QueuePoint(hit ? EffectBatch.Kind.MissileHit : EffectBatch.Kind.MissileMiss, at);
            _combat.ObstacleHit += at => QueuePoint(EffectBatch.Kind.RockHit, at);
        }
        else
        {
            ConfigureClientScene();
            // Who we are goes with the hello, so the host dresses our crew body right from the start (TD-088).
            RpcId(1, MethodName.ClientReady, System.Text.Json.JsonSerializer.Serialize(PlayerProfile.Current, Simulation.Ships.DataJson.Options));
        }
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
            var batch = EffectBatch.Encode(_effects);
            _effects.Clear();
            foreach (long peer in _ready) RpcId(peer, MethodName.HostEffects, batch);
        }
        _sinceRocks += delta;
        if (_sinceRocks >= 1.0) { _sinceRocks = 0; SendRockChanges(); }
        if (_sinceSnapshot < SnapshotInterval) return;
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
        if (HostBodyLocal() is { } host) snap.Crew.Add(HostEntry(host.Local, host.Yaw));
        foreach (var avatar in _crew.Values.Where(c => c.Player.State != PlayerCharacter.Mode.Eva && c.Player.Interior == _hull)) snap.Crew.Add(avatar.ToEntry());
        foreach (var node in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup))
        {
            if (node is not ShipController other || other == _ship || !other.Visible || other.State == null || other.State.Destroyed) continue;
            if (other.GlobalPosition.DistanceTo(_ship.GlobalPosition) > NearbyShipRangeM) continue;
            int id = ShipId(other);
            var ou = WorldOrigin.ToUniverse(other.GlobalPosition);
            var oq = other.GlobalBasis.GetRotationQuaternion();
            snap.Ships.Add(new ShipSnapshot.ShipEntry(id, ou.X, ou.Y, ou.Z, oq.X, oq.Y, oq.Z, oq.W, other.SceneFilePath, other.DefinitionPath));
            if (snap.Ships.Count >= ShipSnapshot.MaxEntries) break;
        }
        var origin = _ship.GlobalPosition;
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
        Tracers(_combat.Projectiles.Select(p => (p.Position, p.Velocity)), snap.Rounds);
        Tracers(_combat.Missiles.Select(m => (m.Position, m.Velocity)), snap.Missiles);
        if (s.Fires is { } fires) foreach (var f in fires.Fires.Take(255)) snap.Fires.Add(new(f.Component.Slot, f.Intensity, f.FuelKg));
        if (s.Atmosphere is { } air) foreach (var b in air.Breaches.Take(255)) snap.Breaches.Add(new(b.LocalPoint.X, b.LocalPoint.Y, b.LocalPoint.Z, b.AreaM2));
        snap.SharedScene = _ship.SceneFilePath;
        snap.SeatOccupants = _ship.GetChildren().OfType<PilotSeat>().Take(ShipSnapshot.MaxSeats)
            .Select(seat => seat.Occupant switch { PlayerCharacter p => PeerOf(p), _ => 0L }).ToArray();
        foreach (var t in s.Turrets.Take(ShipSnapshot.MaxSeats)) snap.Turrets.Add(new(t.Yaw, t.Pitch));
        return snap;
    }

    public const float TracerRangeM = 5000f;

    int ShipId(ShipController ship)
    {
        if (!_shipIds.TryGetValue(ship, out int id)) _shipIds[ship] = id = _nextShipId++;
        return id;
    }

    void OnShipEvent(ShipController ship, ShipEvent e)
    {
        if (e.Kind is not (ShipEventKind.ShieldHit or ShipEventKind.HullHit or ShipEventKind.Destroyed)) return;
        if (ship != _ship && ship.GlobalPosition.DistanceTo(_ship.GlobalPosition) > NearbyShipRangeM) return;
        var kind = e.Kind switch { ShipEventKind.ShieldHit => EffectBatch.Kind.ShieldHit, ShipEventKind.HullHit => EffectBatch.Kind.HullHit, _ => EffectBatch.Kind.Destroyed };
        _effects.Add(new(kind, ship == _ship ? -1 : ShipId(ship), e.LocalPoint.X, e.LocalPoint.Y, e.LocalPoint.Z, e.Amount));
    }

    void QueuePoint(EffectBatch.Kind kind, Vector3 at)
    {
        var rel = at - _ship.GlobalPosition;
        if (rel.Length() <= NearbyShipRangeM) _effects.Add(new(kind, -1, rel.X, rel.Y, rel.Z, 0f));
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

    /// <summary>The host player's body in the shared ship (null when on EVA or on a station's deck).</summary>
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

    /// <summary>The host player's crew entry: where, and how their body is posed (seated, crouched, reaching, carrying).</summary>
    ShipSnapshot.CrewEntry HostEntry(Vector3 local, float yaw)
    {
        var body = _player.Body?.Body;
        var reach = _player.Body?.ReachShipLocal;
        byte seat = _player.State == PlayerCharacter.Mode.Seated ? (byte)0 : ShipSnapshot.NoSeat;
        return new ShipSnapshot.CrewEntry(1, local.X, local.Y, local.Z, yaw, true, (byte)(body?.Pose ?? SuitBody.Stance.Stand),
            _player.State == PlayerCharacter.Mode.OnFoot ? _player.LookPitch : 0f, (byte)(body?.Carry ?? SuitBody.CarryKind.None), seat,
            reach != null, reach?.X ?? 0f, reach?.Y ?? 0f, reach?.Z ?? 0f).WithLook(_player.Profile);
    }

    (Vector3 Local, float Yaw)? HostBodyLocal()
    {
        if (_player.State == PlayerCharacter.Mode.Seated && _player.Seat != null)
            return (_player.SeatedEyeShipLocal.Origin - new Vector3(0f, 0.75f, 0f), 0f);
        if (_player.State == PlayerCharacter.Mode.OnFoot && _player.Interior == _hull)
            return (_hull.ToShipLocal(_player.GlobalPosition), _player.LookYaw);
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
        else if (e.IsActionPressed("crouch")) ClientCrouching = !ClientCrouching;
        else foreach (var key in InputPacket.Presses) if (e.IsActionPressed(key)) SendPress(key);
    }

    /// <summary>Client: the seat the host says this crew member sits in (TD-086), or null.</summary>
    public PilotSeat? OwnSeat
    {
        get
        {
            if (Latest == null) return null;
            int i = Array.IndexOf(Latest.SeatOccupants, Multiplayer.GetUniqueId());
            return i < 0 ? null : _ship.GetChildren().OfType<PilotSeat>().ElementAtOrDefault(i);
        }
    }

    /// <summary>Client: a key press, as if made in the next input frame.</summary>
    public void SendPress(string action) => RpcId(1, MethodName.ClientPress, _inputSeq + 1, (byte)Array.IndexOf(InputPacket.Presses, action));

    /// <summary>Test hook: look at a point of the ship the own body stands in.</summary>
    public void LookAt(Vector3 shipLocal)
    {
        if (OwnCrewLocal is not { } own) return;
        var to = shipLocal - own - Vector3.Up * PlayerCharacter.EyeAboveCentre(PlayerProfile.Current.HeightM / 1.80f, 0f);
        (_yaw, _pitch) = (MathF.Atan2(-to.X, -to.Z), MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()));
    }

    /// <summary>Test hook: a gunner's aim and trigger instead of the mouse (null: mouse and button).</summary>
    public (float Yaw, float Pitch, bool Fire)? TestTurret { get; set; }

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

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void HostEffects(byte[] data)
    {
        if (IsHost) return;
        List<EffectBatch.Effect> effects;
        try { effects = EffectBatch.Decode(data); }
        catch (InvalidDataException ex) { GD.PushWarning($"[net] dropped bad effects: {ex.Message}"); return; }
        var fx = GetNodeOrNull<Presentation.Effects.ImpactEffects>("../ImpactEffects");
        foreach (var e in effects)
        {
            EffectsReceived++;
            if (fx == null) continue;
            var point = new Vector3(e.X, e.Y, e.Z);
            switch (e.What)
            {
                case EffectBatch.Kind.ShieldHit or EffectBatch.Kind.HullHit or EffectBatch.Kind.Destroyed:
                    var ship = e.ShipId == -1 ? _ship : _puppets.GetValueOrDefault(e.ShipId);
                    if (ship?.State == null) break;
                    var kind = e.What switch { EffectBatch.Kind.ShieldHit => ShipEventKind.ShieldHit, EffectBatch.Kind.HullHit => ShipEventKind.HullHit, _ => ShipEventKind.Destroyed };
                    fx.PlayShipEvent(ship, new ShipEvent(kind, new System.Numerics.Vector3(e.X, e.Y, e.Z), e.Amount));
                    break;
                case EffectBatch.Kind.MissileHit or EffectBatch.Kind.MissileMiss: fx.PlayMissile(_ship.GlobalPosition + point, e.What == EffectBatch.Kind.MissileHit); break;
                default: fx.PlayRockHit(_ship.GlobalPosition + point); break;
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void RockCuts(string fieldId, int[] indices, double[] cutKg)
    {
        if (IsHost || indices.Length != cutKg.Length) return;
        // Recorded whether or not the field is loaded here: the client streams its own fields (TD-084).
        if (Sectors.Field(fieldId) is not { } rocks) return;
        var node = Sectors.Node(fieldId);
        for (int i = 0; i < indices.Length; i++)
        {
            try { rocks.SetCut(indices[i], cutKg[i]); node?.RefreshRock(indices[i]); }
            catch (InvalidOperationException ex) { GD.PushWarning($"[net] dropped a bad rock record: {ex.Message}"); }
        }
    }

    /// <summary>Switches off what only the host may run, and turns the shared ship into a puppet.</summary>
    void ConfigureClientScene()
    {
        var root = GetParent();
        foreach (var name in new[] { "EconomyWorld", "TrafficController", "PatrolRotation", "CombatWorld", "ProjectileTracers",
                                     "CockpitShake", "CockpitAudio", "PlayerRespawn", "ShipQuickSave", "PlayerInput", "Player", "PlayerEva",
                                     "DebugShipDamage", "PilotSuit", "NavigationComputer", "GravityField", "MiningLaser", "Visor", "Wrist" })
            if (root.GetNodeOrNull(name) is { } node) node.ProcessMode = ProcessModeEnum.Disabled;
        foreach (var node in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup))
            if (node is ShipController other && other != _ship && Swap?.Hulls.Contains(other) != true) other.QueueFree(); // the host's ships come as puppets
        MakePuppet(_ship);
        _player.Visible = false;
        _eyes.AddChild(new Presentation.Diegetic.CrewVisor { Name = "CrewVisor", Sync = this, Eyes = _eyes });
        _eyes.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _eyes.MakeCurrent();
        _tracerMesh = new ImmediateMesh();
        _tracers = new MeshInstance3D
        {
            TopLevel = true, Mesh = _tracerMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true },
        };
        AddChild(_tracers);
    }

    PlayerShipSwap? Swap => GetTree().GetFirstNodeInGroup(PlayerShipSwap.Group) as PlayerShipSwap;

    static void MakePuppet(ShipController ship)
    {
        ship.NetPuppet = true;
        ship.FreezeMode = RigidBody3D.FreezeModeEnum.Kinematic;
        ship.Freeze = true;
    }

    void ClientPhysics(double delta)
    {
        _clientTime += delta;
        if (_snapshots.Count == 0) return;
        RenderHostTime = _clientTime + _timeOffset - InterpolationDelay;
        int b = _snapshots.FindIndex(x => x.HostTimeS >= RenderHostTime);
        if (b < 0) b = _snapshots.Count - 1; // nothing newer yet: carry on from the latest two
        int a = Math.Max(0, b - 1);
        var sa = _snapshots[a];
        var sb = _snapshots[b];
        double span = sb.HostTimeS - sa.HostTimeS;
        float t = span <= 0 ? 1f : (float)Math.Clamp((RenderHostTime - sa.HostTimeS) / span, 0, 1);

        var (x, y, z) = ShipSnapshot.LerpPosition(sa, sb, RenderHostTime);
        RenderedShipPosition = new UniversePosition(x, y, z);
        if (sb.SharedScene != _ship.SceneFilePath && sb.SharedScene != "" && Swap?.Hulls.FirstOrDefault(h => h.SceneFilePath == sb.SharedScene) is { } hull)
            Swap.Board(hull); // the host switched hulls (TD-086): sets Ship, which makes it the puppet
        var rotation = Quat(sa.Rotation).Slerp(Quat(sb.Rotation), t).Normalized();
        _ship.GlobalTransform = new Transform3D(new Basis(rotation), WorldOrigin.ToWorld(RenderedShipPosition));
        if (Latest != sb) { Latest = sb; ApplyState(sb); MostRoundsSeen = Math.Max(MostRoundsSeen, sb.Rounds.Count); }
        UpdateCrew(sa, sb, t);
        UpdatePuppets(sa, sb, t, ShipSnapshot.Along(sa, sb, RenderHostTime));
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
        for (int i = 0; i < snap.Turrets.Count && i < s.Turrets.Count; i++) s.Turrets[i].Restore(snap.Turrets[i].Yaw, snap.Turrets[i].Pitch);
        if (s.Fires is { } fires) // fires aboard: rebuild only when the set of burning components changes (the cabin's fire points follow)
        {
            var slots = snap.Fires.Select(f => f.Slot).ToHashSet();
            if (!slots.SetEquals(fires.Fires.Select(f => f.Component.Slot)))
                s.RestoreFires(s.ExtinguisherAgentKg, snap.Fires.Select(f => (f.Slot, f.Intensity, f.FuelKg)));
            else foreach (var f in fires.Fires) f.Intensity = snap.Fires.First(x => x.Slot == f.Component.Slot).Intensity;
        }
        if (s.Atmosphere is { } air)
        {
            bool sameBreaches = air.Breaches.Count == snap.Breaches.Count && air.Breaches.Zip(snap.Breaches)
                .All(p => System.Numerics.Vector3.Distance(p.First.LocalPoint, new System.Numerics.Vector3(p.Second.X, p.Second.Y, p.Second.Z)) < 0.01f);
            if (!sameBreaches) air.Restore(air.AirMassKg, air.ReserveKg, snap.Breaches.Select(b => (new System.Numerics.Vector3(b.X, b.Y, b.Z), b.AreaM2)));
            else for (int i = 0; i < snap.Breaches.Count; i++) air.Breaches[i].AreaM2 = snap.Breaches[i].AreaM2;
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
        float dt = (float)GetProcessDeltaTime();
        double span = Math.Max(0.001, sb.HostTimeS - sa.HostTimeS);
        foreach (var c in sb.Crew)
        {
            seen.Add(c.PeerId);
            var to = new Vector3(c.X, c.Y, c.Z);
            var from = sa.Crew.FirstOrDefault(p => p.PeerId == c.PeerId) is { PeerId: not 0 } prev ? new Vector3(prev.X, prev.Y, prev.Z) : to;
            var local = from.Lerp(to, t);
            if (c.PeerId == me) { OwnCrewLocal = local; continue; }
            if (!_crewBodies.TryGetValue(c.PeerId, out var body)) { body = CrewBody.Create(c.Look()); AddChild(body); _crewBodies[c.PeerId] = body; }
            else CrewBody.Match(body, c);
            body.Visible = c.Visible;
            body.Pose = (SuitBody.Stance)Math.Min(c.Pose, ShipSnapshot.MaxPose);
            body.GlobalTransform = CrewBody.Place(body, shipXform, local, c.Yaw);
            CrewBody.ApplyPose(body, c, shipXform.AffineInverse() * body.GlobalTransform);
            var velocity = new Basis(Vector3.Up, c.Yaw).Inverse() * ((to - from) / (float)span);
            body.Animate(dt, velocity, body.Pose != SuitBody.Stance.Float);
        }
        foreach (var gone in _crewBodies.Keys.Where(k => !seen.Contains(k)).ToList()) { _crewBodies[gone].QueueFree(); _crewBodies.Remove(gone); }
    }

    void UpdatePuppets(ShipSnapshot sa, ShipSnapshot sb, float t, double along)
    {
        var seen = new HashSet<int>();
        foreach (var e in sb.Ships)
        {
            seen.Add(e.NetId);
            if (!_puppets.TryGetValue(e.NetId, out var puppet))
            {
                // The host's own scene and definition for that ship, but only from the ship folders (host data is untrusted).
                string scene = e.Scene.StartsWith("res://Scenes/Ships/") && e.Scene.EndsWith(".tscn") && ResourceLoader.Exists(e.Scene) ? e.Scene : KestrelScene;
                puppet = GD.Load<PackedScene>(scene).Instantiate<ShipController>();
                if (e.Definition.StartsWith("res://Data/Ships/") && e.Definition.EndsWith(".json") && Godot.FileAccess.FileExists(e.Definition)) puppet.DefinitionPath = e.Definition;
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
            var pos = has ? new UniversePosition(prev.X + (e.X - prev.X) * along, prev.Y + (e.Y - prev.Y) * along, prev.Z + (e.Z - prev.Z) * along) : new UniversePosition(e.X, e.Y, e.Z);
            var q = new Quaternion(e.Qx, e.Qy, e.Qz, e.Qw).Normalized();
            if (has) q = new Quaternion(prev.Qx, prev.Qy, prev.Qz, prev.Qw).Normalized().Slerp(q, t);
            puppet.GlobalTransform = new Transform3D(new Basis(q), WorldOrigin.ToWorld(pos));
        }
        foreach (var gone in _puppets.Keys.Where(k => !seen.Contains(k)).ToList()) { _puppets[gone].QueueFree(); _puppets.Remove(gone); }
    }

    readonly List<InputPacket.Frame> _sent = new();
    /// <summary>Test hook: keys held and the stick, on top of the real ones.</summary>
    public (uint Held, Vector2 Stick)? TestInput { get; set; }
    /// <summary>Test hook: look this way (rad).</summary>
    public void SetLook(float yaw, float pitch) => (_yaw, _pitch) = (yaw, pitch);

    void SendInput()
    {
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        uint held = captured ? PlayerControls.Local.HeldBits() : 0;
        if (TestMove is { } move)
        {
            void Hold(string action, bool on) { if (on) held |= 1u << Array.IndexOf(PlayerControls.HeldActions, action); }
            Hold("move_left", move.X < 0f); Hold("move_right", move.X > 0f); Hold("move_forward", move.Y < 0f); Hold("move_back", move.Y > 0f);
        }
        if (TestInput is { } test) held |= test.Held;
        // At a turret the mouse trains it: the view's yaw and pitch are the gunner's line of sight, in the ship frame.
        var aim = new System.Numerics.Vector2(_yaw, _pitch);
        if (TestTurret is { } t)
        {
            aim = new(t.Yaw, t.Pitch);
            if (t.Fire) held |= 1u << Array.IndexOf(PlayerControls.HeldActions, "fire_primary");
        }
        _sent.Add(new InputPacket.Frame(++_inputSeq, held, ClientCrouching, new(_yaw, _pitch), TestInput is { } stick ? new(stick.Stick.X, stick.Stick.Y) : default, aim, System.Numerics.Quaternion.Identity));
        if (_sent.Count > InputPacket.MaxFrames) _sent.RemoveAt(0);
        RpcId(1, MethodName.ClientInput, InputPacket.Encode(_sent));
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
        if (!Live) return; // the session ended (the scene is about to go)
        DrawTracers();
        var ship = _ship.GetGlobalTransformInterpolated();
        _clientCrouchBlend = Mathf.MoveToward(_clientCrouchBlend, ClientCrouching ? 1f : 0f, (float)delta * 4f); // same rate as SuitBody
        if (OwnSeat is { } seat)
        {
            // Seated: the seat's eye (a gunner's turns with the turret). Off the turret, mouse look turns the head.
            var eye = seat.EyeShipLocal;
            _eyes.GlobalTransform = ship * (seat is TurretSeat ? eye : new Transform3D(eye.Basis * Basis.FromEuler(new Vector3(_pitch, _yaw, 0f)), eye.Origin));
            return;
        }
        if (OwnCrewLocal is not { } local) return;
        float eyeHeight = PlayerCharacter.EyeAboveCentre(PlayerProfile.Current.HeightM / 1.80f, _clientCrouchBlend);
        _eyes.GlobalTransform = ship * new Transform3D(Basis.FromEuler(new Vector3(_pitch, _yaw, 0f)), local + Vector3.Up * eyeHeight);
    }

    /// <summary>Rounds and missiles from the latest snapshot, carried to the time the view shows.</summary>
    void DrawTracers()
    {
        if (_tracerMesh == null || Latest is not { } snap) return;
        _tracerMesh.ClearSurfaces();
        if (snap.Rounds.Count == 0 && snap.Missiles.Count == 0) return;
        var shipAt = WorldOrigin.ToWorld(new UniversePosition(snap.Position[0], snap.Position[1], snap.Position[2]));
        float age = (float)(RenderHostTime - snap.HostTimeS);
        _tracerMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        void Add(ShipSnapshot.Tracer t, float seconds, Color color)
        {
            var v = new Vector3(t.Vx, t.Vy, t.Vz);
            var p = shipAt + new Vector3(t.X, t.Y, t.Z) + v * age;
            _tracerMesh.SurfaceSetColor(color); _tracerMesh.SurfaceAddVertex(p);
            _tracerMesh.SurfaceSetColor(color); _tracerMesh.SurfaceAddVertex(p - v * seconds);
        }
        foreach (var t in snap.Rounds) Add(t, 0.02f, new Color(1f, 0.85f, 0.4f));
        foreach (var t in snap.Missiles) Add(t, 0.05f, new Color(1f, 0.5f, 0.2f));
        _tracerMesh.SurfaceEnd();
    }

    public override void _ExitTree()
    {
        if (IsHost) foreach (var avatar in _crew.Values) avatar.QueueFree();
    }
}
