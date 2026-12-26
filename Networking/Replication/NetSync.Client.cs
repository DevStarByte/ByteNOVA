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
/// The client's side of <see cref="NetSync"/> (TD-092). The scene's own player, helm and suit run here on the very input
/// that is sent to the host, so walking, floating and flying one's own ship answer at once; every snapshot says where the
/// host had them at an earlier input frame, and <see cref="Prediction"/> carries the difference into the present. What a
/// player does to the world (sit, open, fire, dock) only happens on the host and comes back in the snapshot.
/// The scene's player ship plays whichever vessel the client is in; everything else is a puppet. All of it is shown at one
/// moment: the one at which the host will read the input being sent now (this clock plus <see cref="_lead"/>). Puppets are
/// carried there from the interpolated past by their own velocity, so ships side by side stay so at any speed.
/// </summary>
public partial class NetSync
{
    /// <summary>What drives the local player on a client: exactly the bits sent to the host.</summary>
    sealed class SentControls : RemoteControls { public override bool IsLocal => true; }

    readonly SentControls _controls = new();
    readonly Prediction _walk = new() { JumpM = 1.5f }, _float = new() { JumpM = 8f }, _flight = new();
    string _predictedFrom = ""; // the reference the prediction's history is measured from
    bool _flying, _started;
    /// <summary>How far the host's clock is past ours when it applies our input, s (smoothed), and our clock at each input frame.</summary>
    double _lead;
    bool _haveLead;
    readonly Dictionary<uint, double> _sentAt = new();
    readonly Dictionary<int, Vector3> _speeds = new();
    /// <summary>Client: the own ship is simulated here, ahead of the host's answer.</summary>
    public bool Flying => _flying;
    /// <summary>Client: how far off the host last found the own ship, suit or body, m (tests).</summary>
    public float PredictionErrorM => (_flying ? _flight : _player.State == PlayerCharacter.Mode.Eva ? _float : _walk).LastErrorM;
    ShipSnapshot? _answered;
    readonly List<ShipEvent> _unheard = new();

    /// <summary>Client: the seat the host says this player sits in (TD-086), or null.</summary>
    public PilotSeat? OwnSeat => Latest is { } snap ? SeatIn(snap) : null;

    PilotSeat? SeatIn(ShipSnapshot snap)
    {
        int i = Array.IndexOf(snap.SeatOccupants, Multiplayer.GetUniqueId());
        return i < 0 ? null : _ship.GetChildren().OfType<PilotSeat>().ElementAtOrDefault(i);
    }

    /// <summary>Client: a key press, as if made in the next input frame.</summary>
    public void SendPress(string action)
    {
        uint seq = _inputSeq + 1;
        Send(true, () => RpcId(1, MethodName.ClientPress, seq, (byte)Array.IndexOf(InputPacket.Presses, action)));
    }

    /// <summary>Test hook: look at a point of the grid the own body stands in.</summary>
    public void LookAt(Vector3 local)
    {
        var to = local - _player.Interior.ToShipLocal(_player.GlobalPosition) - Vector3.Up * _player.CurrentEyeHeight;
        SetLook(MathF.Atan2(-to.X, -to.Z), MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()));
    }

    /// <summary>Test hook: look this way (rad).</summary>
    public void SetLook(float yaw, float pitch) => _player.SetLook(yaw, pitch);
    /// <summary>Test hook: a gunner's aim and trigger instead of the mouse (null: mouse and button).</summary>
    public (float Yaw, float Pitch, bool Fire)? TestTurret { get; set; }
    /// <summary>Test hook: keys held and the stick, on top of the real ones.</summary>
    public (uint Held, Vector2 Stick)? TestInput { get; set; }

    // ---------------------------------------------------------------- what the host sends

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable, TransferChannel = 2)]
    void HostSnapshot(byte[] data)
    {
        if (IsHost) return;
        ShipSnapshot snap;
        try { snap = ShipSnapshot.Decode(data); }
        catch (InvalidDataException ex) { if (_badSnapshots++ < 3) GD.PushWarning($"[net] dropped a bad snapshot: {ex.Message}"); return; }
        double target = snap.HostTimeS - _clientTime;
        if (!_haveOffset || Math.Abs(target - _timeOffset) > 0.5) { _timeOffset = target; _haveOffset = true; }
        // Follow the host's clock fast enough when the two peers' physics clocks drift apart under load,
        // so the render time stays inside the snapshot buffer (extrapolation covers a late snapshot).
        else _timeOffset += (target - _timeOffset) * 0.25;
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
            var point = _player.Vessel.GlobalPosition + new Vector3(e.X, e.Y, e.Z);
            switch (e.What)
            {
                case EffectBatch.Kind.ShieldHit or EffectBatch.Kind.HullHit or EffectBatch.Kind.Destroyed:
                    var ship = e.ShipId == Latest?.ShipId ? _ship : _puppets.GetValueOrDefault(e.ShipId);
                    if (ship?.State == null) break;
                    var kind = e.What switch { EffectBatch.Kind.ShieldHit => ShipEventKind.ShieldHit, EffectBatch.Kind.HullHit => ShipEventKind.HullHit, _ => ShipEventKind.Destroyed };
                    fx.PlayShipEvent(ship, new ShipEvent(kind, new System.Numerics.Vector3(e.X, e.Y, e.Z), e.Amount));
                    break;
                case EffectBatch.Kind.MissileHit or EffectBatch.Kind.MissileMiss: fx.PlayMissile(point, e.What == EffectBatch.Kind.MissileHit); break;
                default: fx.PlayRockHit(point); break;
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

    // ---------------------------------------------------------------- the scene

    /// <summary>Switches off what only the host may run, and hands the scene's player the controls that are sent.</summary>
    void ConfigureClientScene()
    {
        var root = GetParent();
        foreach (var name in new[] { "EconomyWorld", "TrafficController", "PatrolRotation", "CombatWorld", "ProjectileTracers",
                                     "CockpitShake", "CockpitAudio", "ShipVoice", "PlayerRespawn", "ShipQuickSave",
                                     "DebugShipDamage", "PilotSuit", "NavigationComputer", "AgentDirector" })
            if (root.GetNodeOrNull(name) is { } node) node.ProcessMode = ProcessModeEnum.Disabled;
        foreach (var node in GetTree().GetNodesInGroup(Gameplay.Combat.CombatWorld.ShipGroup))
            if (node is ShipController other && other != _ship && Swap?.Hulls.Contains(other) != true) other.QueueFree(); // the host's ships come as puppets
        MakePuppet(_ship);
        ProcessPhysicsPriority = -5; // the controls are in place before body, helm and suit read them
        _player.Controls = _player.FlightInput.Controls = _controls;
        _player.HasShip = false; // until the host says so
        _player.Visible = false;
        _eyes.AddChild(new Presentation.Diegetic.CrewVisor { Name = "CrewVisor", Sync = this, Eyes = _eyes });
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

    // ---------------------------------------------------------------- every tick

    void ClientPhysics(double delta)
    {
        _clientTime += delta;
        if (_snapshots.Count == 0) return;
        RenderHostTime = _clientTime + _timeOffset - InterpolationDelay;
        int b = _snapshots.FindIndex(x => x.HostTimeS >= RenderHostTime);
        if (b < 0) b = _snapshots.Count - 1; // nothing newer yet: carry on from the latest two
        var sb = _snapshots[b];
        var sa = _snapshots[Math.Max(0, b - 1)];
        if (sa.ShipId != sb.ShipId) sa = sb; // went aboard another vessel: nothing in between
        double along = ShipSnapshot.Along(sa, sb, RenderHostTime);
        float t = (float)Math.Min(1, along);

        // The clock runs by itself here. Set right when it is well off, the frame moves along: everything near us stays put.
        double systemTime = sb.SystemTimeS + RenderHostTime - sb.HostTimeS;
        if (Math.Abs(systemTime - _system.TimeS) > 0.25)
        {
            double before = _system.TimeS;
            var was = Reference(sb.Reference, before).At;
            _system.SetTime(systemTime);
            if (_started) WorldOrigin.Main.Offset += Minus(Reference(sb.Reference, systemTime).At, was);
            // The moment shown stays the same; everything told by the old clock is told by the new one.
            _lead -= systemTime - before;
            foreach (uint seq in _sentAt.Keys.ToList()) _sentAt[seq] += systemTime - before;
            _float.Retime(systemTime - before);
            _flight.Retime(systemTime - before);
        }
        _started = true;

        if (sb.SharedScene != _ship.SceneFilePath && sb.SharedScene != "" && Swap?.Hulls.FirstOrDefault(h => h.SceneFilePath == sb.SharedScene) is { } hull)
        {
            _flying = false;
            Swap.Board(hull); // another model (TD-086): sets Ship, which makes it the puppet
        }

        var newest = _snapshots[^1];
        if (_answered != newest) MeasureLead(newest);
        // From the moment interpolated to the moment shown.
        float carry = (float)(_system.TimeS + _lead - systemTime);
        var here = Between(sa, sb, along);
        var origin = Reference(sb.Reference, _system.TimeS);
        var offset = Lerp(sa.ShipOffset, sb.ShipOffset, (float)along);
        RenderedShipPosition = Reference(sb.Reference, sb.SystemTimeS + RenderHostTime - sb.HostTimeS).At + here + offset;
        var frame = FrameVelocity(_ship);
        if (!_flying)
        {
            _ship.GlobalTransform = new Transform3D(new Basis(Quat(sa.Rotation).Slerp(Quat(sb.Rotation), t).Normalized()), WorldOrigin.ToWorld(origin.At + here + offset) + V(sb.Velocity) * carry);
            _ship.LinearVelocity = V(sb.Velocity) + origin.Velocity - frame;
            _ship.AngularVelocity = V(sb.AngularVelocity);
        }
        if (Latest != sb) { Latest = sb; ApplyState(sb); MostRoundsSeen = Math.Max(MostRoundsSeen, sb.Rounds.Count); }
        UpdatePuppets(sa, sb, t, (float)along, origin.At, carry);
        UpdateCrew(sa, sb, t, (float)along, origin.At + here, carry);
        UpdateSensors(sb);
        if (_answered != newest) { _answered = newest; Follow(newest); }
        SendInput(newest);
        _ship.State.Events.DrainTo(_unheard); // what the prediction raises here is told by the host
        _unheard.Clear();
    }

    void MeasureLead(ShipSnapshot snap)
    {
        if (!_sentAt.TryGetValue(snap.You.AckSeq, out double sent)) return;
        double off = snap.SystemTimeS - sent - _lead;
        bool set = !_haveLead || Math.Abs(off) > 0.25;
        double change = set ? off : off * 0.02; // slowly: jitter must not show
        (_lead, _haveLead) = (_lead + change, true);
        if (set) { _float.Clear(); _flight.Clear(); }
        // The moment shown moved: so does what is simulated here, along its own way.
        var from = Reference(_predictedFrom, _system.TimeS).Velocity;
        if (_flying) { var by = (_ship.LinearVelocity + FrameVelocity(_ship) - from) * (float)change; _ship.GlobalPosition += by; _flight.Shift(N(by)); }
        else if (_player.State == PlayerCharacter.Mode.Eva) { var by = (_player.Eva.Velocity + FrameVelocity(_player.Eva) - from) * (float)change; _player.Eva.GlobalPosition += by; _float.Shift(N(by)); }
    }

    /// <summary>Where the snapshots' centre is between a and b, measured from b's reference now.</summary>
    UniversePosition Between(ShipSnapshot a, ShipSnapshot b, double along)
    {
        var to = new UniversePosition(b.Position[0], b.Position[1], b.Position[2]);
        var from = new UniversePosition(a.Position[0], a.Position[1], a.Position[2]);
        if (a.Reference != b.Reference) from = Minus(Reference(a.Reference, a.SystemTimeS).At + from, Reference(b.Reference, a.SystemTimeS).At);
        return from + UniversePosition.Scale(Minus(to, from), along);
    }

    static Quaternion Quat(float[] q) => new(q[0], q[1], q[2], q[3]);
    static Vector3 V(float[] v) => new(v[0], v[1], v[2]);
    static System.Numerics.Vector3 Lerp(float[] a, float[] b, float t) => System.Numerics.Vector3.Lerp(new(a[0], a[1], a[2]), new(b[0], b[1], b[2]), t);
    static System.Numerics.Vector3 N(Vector3 v) => new(v.X, v.Y, v.Z);
    static System.Numerics.Quaternion N(Quaternion q) => new(q.X, q.Y, q.Z, q.W);
    static Vector3 G(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    static Quaternion G(System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);

    // ---------------------------------------------------------------- the own body, suit and ship

    /// <summary>The host's latest word: get up, sit, go out or in as it says, take its numbers, and check the prediction.</summary>
    void Follow(ShipSnapshot snap)
    {
        var you = snap.You;
        if (snap.Crew.FirstOrDefault(c => c.PeerId == Multiplayer.GetUniqueId()) is not { PeerId: not 0 } me) return;
        _player.HasShip = you.Owner;
        _player.FlightInput.Ship = _ship;
        GetNode<PlayerRespawn>("../PlayerRespawn").Mirror(you.WakesInS, you.Cause);
        GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Account.Credits = you.Credits;
        GetNode<PilotSuit>("../PilotSuit").Oxygen.Mirror(you.OxygenS, you.HypoxiaS);
        if (snap.Reference != _predictedFrom) { _predictedFrom = snap.Reference; _float.Clear(); _flight.Clear(); }

        switch (you.Where)
        {
            case 1:
                if (SeatIn(snap) is { } seat && _player.Seat != seat)
                {
                    if (_player.State != PlayerCharacter.Mode.OnFoot || _player.Interior != _hull) _player.StandOn(_hull, new Vector3(me.X, me.Y, me.Z));
                    seat.TryOccupy(_player);
                    _player.Sit(seat);
                }
                break;
            case 2 or 3:
                var at = new Transform3D(new Basis(new Quaternion(me.Qx, me.Qy, me.Qz, me.Qw).Normalized()), PlaceOf(snap, new Vector3(me.X, me.Y, me.Z), new Vector3(you.Vx, you.Vy, you.Vz)));
                if (_player.State != PlayerCharacter.Mode.Eva) { _player.Float(_ship, at, Vector3.Zero); _float.Clear(); }
                var suit = _player.Eva;
                suit.InputEnabled = you.Where == 2;
                suit.Pack.Mirror(you.DeltaV);
                suit.Carry(you.Carried == "" ? null : new Simulation.Economy.Crate(you.Carried, you.CarriedT));
                suit.Notice = you.Notice;
                // shortcut: inside a wreck the body follows the host without prediction, until clients are told of wrecks and can stand in them.
                if (you.Where == 3) { suit.GlobalPosition = at.Origin; suit.Velocity = Vector3.Zero; break; }
                var pose = new Prediction.Pose(new(snap.Position[0], snap.Position[1], snap.Position[2]), new(you.Vx, you.Vy, you.Vz), System.Numerics.Quaternion.Identity, default, snap.SystemTimeS);
                if (_float.Answer(you.AckSeq, pose, _lead) is not { } c)
                {
                    if (suit.GlobalPosition.DistanceTo(at.Origin) > _float.JumpM) (suit.GlobalPosition, suit.Velocity) = (at.Origin, LocalVelocity(suit, V(new[] { you.Vx, you.Vy, you.Vz })));
                    break;
                }
                suit.GlobalPosition += G(c.Move);
                suit.Velocity += G(c.Velocity);
                if (c.Jump) suit.ResetPhysicsInterpolation();
                break;
            default:
                var grid = me.On == ShipSnapshot.OnStation ? StationGrid(snap.Reference) : _hull;
                if (grid == null) break;
                var local = new Vector3(me.X, me.Y, me.Z);
                if (_player.State != PlayerCharacter.Mode.OnFoot || _player.Interior != grid) { _player.StandOn(grid, local); _walk.Clear(); break; }
                if (_walk.Answer(you.AckSeq, new(new(me.X, me.Y, me.Z), new(you.Vx, you.Vy, you.Vz), System.Numerics.Quaternion.Identity, default)) is not { } step) break;
                _player.GlobalPosition += G(step.Move);
                _player.Velocity += G(step.Velocity);
                if (step.Jump) _player.ResetPhysicsInterpolation();
                break;
        }

        bool fly = you.Owner && you.Where == 1 && _player.Seat?.Role == StationRole.Pilot && !snap.Docked && snap.Hull > 0f && snap.Drive != (byte)LongRangeDrive.DriveState.Cruising;
        if (!fly) { if (_flying) { _flying = false; MakePuppet(_ship); } return; }
        var turn = Quat(snap.Rotation).Normalized();
        if (!_flying)
        {
            _flying = true;
            _flight.Clear();
            _ship.NetPuppet = false;
            _ship.Freeze = false;
            _ship.GlobalTransform = new Transform3D(new Basis(turn), PlaceOf(snap, V(snap.ShipOffset), V(snap.Velocity)));
            _ship.LinearVelocity = LocalVelocity(_ship, V(snap.Velocity));
            _ship.AngularVelocity = V(snap.AngularVelocity);
            _ship.ResetPhysicsInterpolation();
            return;
        }
        var host = new Prediction.Pose(new UniversePosition(snap.Position[0], snap.Position[1], snap.Position[2]) + N(V(snap.ShipOffset)), N(V(snap.Velocity)), N(turn), N(V(snap.AngularVelocity)), snap.SystemTimeS);
        if (_flight.Answer(you.AckSeq, host, _lead) is not { } fix) return;
        _ship.GlobalTransform = new Transform3D(new Basis((G(fix.Turn) * _ship.GlobalBasis.GetRotationQuaternion()).Normalized()), _ship.GlobalPosition + G(fix.Move));
        _ship.LinearVelocity += G(fix.Velocity);
        _ship.AngularVelocity += G(fix.Spin);
        if (fix.Jump) _ship.ResetPhysicsInterpolation();
    }

    /// <summary>Where something in a snapshot, going this fast, is at the moment shown, in the world.</summary>
    Vector3 PlaceOf(ShipSnapshot snap, Vector3 offset, Vector3 velocity) => velocity * (float)(_system.TimeS + _lead - snap.SystemTimeS) +
        WorldOrigin.ToWorld(Reference(snap.Reference, _system.TimeS).At + new UniversePosition(snap.Position[0], snap.Position[1], snap.Position[2]) + N(offset));

    Vector3 LocalVelocity(Node node, Vector3 fromReference) => fromReference + Reference(_predictedFrom, _system.TimeS).Velocity - FrameVelocity(node);

    ShipInterior? StationGrid(string marketId) =>
        GetTree().GetNodesInGroup(DockingPort.Group).OfType<DockingPort>().FirstOrDefault(p => p.Station?.MarketId == marketId)?.StationGrid;

    /// <summary>Remembers where body, suit or ship is as this frame's input is applied, then sends that input.</summary>
    void SendInput(ShipSnapshot newest)
    {
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured && !_player.InputLocked;
        uint held = captured ? PlayerControls.Local.HeldBits() : 0;
        void Hold(string action, bool on) { if (on) held |= 1u << Array.IndexOf(PlayerControls.HeldActions, action); }
        if (TestMove is { } move) { Hold("move_left", move.X < 0f); Hold("move_right", move.X > 0f); Hold("move_forward", move.Y < 0f); Hold("move_back", move.Y > 0f); }
        var helm = _player.FlightInput;
        if (TestInput is { } test) { held |= test.Held; helm.SetPointer(test.Stick, helm.TurretAim); }
        if (TestTurret is { } t) { helm.SetPointer(default, new Vector2(t.Yaw, t.Pitch)); Hold("fire_primary", t.Fire); }

        uint seq = ++_inputSeq;
        var from = Reference(_predictedFrom, _system.TimeS);
        Prediction.Pose Pose(Node3D body, Vector3 velocity, Quaternion turn, Vector3 spin) =>
            new(Minus(WorldOrigin.ToUniverse(body), from.At), N(velocity + FrameVelocity(body) - from.Velocity), N(turn), N(spin), _system.TimeS);
        _sentAt[seq] = _system.TimeS;
        _sentAt.Remove(seq - 256);
        var eva = _player.Eva;
        if (_flying) _flight.Record(seq, Pose(_ship, _ship.LinearVelocity, _ship.GlobalBasis.GetRotationQuaternion(), _ship.AngularVelocity));
        else if (_player.State == PlayerCharacter.Mode.Eva) _float.Record(seq, Pose(eva, eva.Velocity, Quaternion.Identity, default));
        else if (_player.State == PlayerCharacter.Mode.OnFoot)
        {
            var local = _player.Interior.ToShipLocal(_player.GlobalPosition);
            _walk.Record(seq, new(new(local.X, local.Y, local.Z), N(_player.Velocity), System.Numerics.Quaternion.Identity, default));
        }

        _controls.Step(held);
        var look = new System.Numerics.Vector2(_player.LookYaw, _player.LookPitch);
        if (newest.You.Where == 3 && newest.Crew.FirstOrDefault(c => c.PeerId == Multiplayer.GetUniqueId()) is { PeerId: not 0 } me)
        {
            // In a wreck: the walls are drawn as the host has them, the look is told relative to the deck.
            var deck = new Basis(new Quaternion(me.Qx, me.Qy, me.Qz, me.Qw).Normalized()) * new Basis(Vector3.Up, me.Yaw).Inverse();
            var ahead = deck.Inverse() * (eva.GlobalBasis * Vector3.Forward);
            look = new(MathF.Atan2(-ahead.X, -ahead.Z), MathF.Asin(Math.Clamp(ahead.Y, -1f, 1f)));
        }
        _sent.Add(new InputPacket.Frame(seq, held, _player.Crouching, look, new(helm.VirtualStick.X, helm.VirtualStick.Y), new(helm.TurretAim.X, helm.TurretAim.Y), N(eva.GlobalBasis.GetRotationQuaternion())));
        if (_sent.Count > InputPacket.MaxFrames) _sent.RemoveAt(0);
        var packet = InputPacket.Encode(_sent);
        Send(false, () => RpcId(1, MethodName.ClientInput, packet));
    }
    readonly List<InputPacket.Frame> _sent = new();

    // ---------------------------------------------------------------- what the screens show

    /// <summary>The ShipState values HUD, cockpit screens and doors read, from the host.</summary>
    void ApplyState(ShipSnapshot snap)
    {
        var s = _ship.State;
        s.Mirror(snap.Components, snap.Stores);
        s.Restore(snap.Hull, snap.Shield, snap.Capacitor, snap.Propellant, snap.TemperatureK);
        var order = snap.PowerOrder.Select(o => (PowerTier)o).ToArray();
        if (PowerBus.IsServeOrder(order)) { s.SetPowerOrder(order); s.Power.Resolve(snap.PowerSupplyW, snap.TierDemandW, order); }
        s.Drive?.Mirror((LongRangeDrive.DriveState)snap.Drive, snap.DriveSpeedMps);
        if (Enum.IsDefined(typeof(ShipMode), (int)snap.Mode)) s.SetMode((ShipMode)snap.Mode);
        _ship.FlightAssist = snap.FlightAssist;
        NavOf(_ship)?.Show(snap.Destination);
        if (!snap.Cargo.ToHashSet().SetEquals(s.Cargo.Goods.Select(id => new ShipSnapshot.Good(id, (float)s.Cargo.Tonnes(id)))))
            Simulation.Persistence.WorldSave.Fill(s.Cargo, snap.Cargo.GroupBy(g => g.Id).ToDictionary(g => g.Key, g => (double)g.First().Tonnes), GetNode<World.Economy.EconomyWorld>("../EconomyWorld").Data);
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

    /// <summary>The contacts the scope and visor draw: the ships drawn here, and the lock the host reports.</summary>
    void UpdateSensors(ShipSnapshot snap)
    {
        var s = _ship.State;
        var seen = _puppets.Values.Where(p => p.State != null).Select(p => new Simulation.Combat.SensorTarget(_combat.IdOf(p), N(p.GlobalPosition), N(p.LinearVelocity), p.State.Signature)).ToArray();
        s.Sensors.Mirror(null, Simulation.Combat.LockStatus.None, 0f);
        s.UpdateSensors(_combat.IdOf(_ship), N(_ship.GlobalPosition), N(-_ship.GlobalBasis.Z), seen, 0f);
        if (_puppets.TryGetValue(snap.LockId, out var target)) s.Sensors.Mirror(_combat.IdOf(target), (Simulation.Combat.LockStatus)snap.LockStatus, snap.LockProgress);
    }

    // ---------------------------------------------------------------- the others

    void UpdateCrew(ShipSnapshot sa, ShipSnapshot sb, float t, float along, UniversePosition centre, float carry)
    {
        long me = Multiplayer.GetUniqueId();
        var seen = new HashSet<long>();
        float dt = (float)GetPhysicsProcessDeltaTime();
        double span = Math.Max(0.001, sb.HostTimeS - sa.HostTimeS);
        foreach (var c in sb.Crew)
        {
            var to = new Vector3(c.X, c.Y, c.Z);
            var from = sa.Crew.FirstOrDefault(p => p.PeerId == c.PeerId && p.On == c.On) is { PeerId: not 0 } prev ? new Vector3(prev.X, prev.Y, prev.Z) : to;
            var local = from.Lerp(to, c.On == ShipSnapshot.Floating ? along : t);
            if (c.PeerId == me) { OwnCrewLocal = local; continue; }
            Transform3D? grid = c.On switch
            {
                ShipSnapshot.Aboard => _ship.GlobalTransform,
                ShipSnapshot.OnStation => StationGrid(sb.Reference)?.Host.GlobalTransform,
                ShipSnapshot.Floating => Transform3D.Identity,
                _ => _puppets.TryGetValue(c.On, out var other) ? other.GlobalTransform : null,
            };
            if (grid is not { } deck) continue; // aboard a ship not drawn here
            seen.Add(c.PeerId);
            if (!_crewBodies.TryGetValue(c.PeerId, out var body)) { body = CrewBody.Create(c.Look()); AddChild(body); _crewBodies[c.PeerId] = body; }
            else CrewBody.Match(body, c);
            body.Visible = c.Visible;
            body.Pose = (SuitBody.Stance)Math.Min(c.Pose, ShipSnapshot.MaxPose);
            if (c.On == ShipSnapshot.Floating) // they float along with what we are in, or nearly
                body.GlobalTransform = new Transform3D(new Basis(new Quaternion(c.Qx, c.Qy, c.Qz, c.Qw).Normalized()), WorldOrigin.ToWorld(centre + N(local)) + (CentreVelocity(sa, sb) + (to - from) / (float)span) * carry).TranslatedLocal(new Vector3(0f, 0.65f, 0f) - body.Eye);
            else body.GlobalTransform = CrewBody.Place(body, deck, local, c.Yaw);
            CrewBody.ApplyPose(body, c, deck.AffineInverse() * body.GlobalTransform);
            CrewBody.MatchEmote(body, c, sa.HostTimeS + span * t);
            body.Animate(dt, new Basis(Vector3.Up, c.Yaw).Inverse() * ((to - from) / (float)span), body.Pose != SuitBody.Stance.Float);
        }
        foreach (var gone in _crewBodies.Keys.Where(k => !seen.Contains(k)).ToList()) { _crewBodies[gone].QueueFree(); _crewBodies.Remove(gone); }
    }

    void UpdatePuppets(ShipSnapshot sa, ShipSnapshot sb, float t, float along, UniversePosition reference, float carry)
    {
        var seen = new HashSet<int>();
        // Offsets are from where the client was in each snapshot, which moved between them.
        var moved = Minus(Between(sa, sb, 0), Between(sa, sb, 1));
        var end = Between(sa, sb, 1);
        double span = Math.Max(0.001, sb.HostTimeS - sa.HostTimeS);
        foreach (var e in sb.Ships)
        {
            seen.Add(e.NetId);
            if (!_puppets.TryGetValue(e.NetId, out var puppet))
            {
                // The host's own scene and definition for that ship, but only from the ship folders (host data is untrusted).
                if (!(e.Scene.StartsWith("res://Scenes/Ships/") && e.Scene.EndsWith(".tscn") && ResourceLoader.Exists(e.Scene))) continue; // not introduced yet
                puppet = GD.Load<PackedScene>(e.Scene).Instantiate<ShipController>();
                if (e.Definition.StartsWith("res://Data/Ships/") && e.Definition.EndsWith(".json") && Godot.FileAccess.FileExists(e.Definition)) puppet.DefinitionPath = e.Definition;
                puppet.Name = $"NetShip{e.NetId}";
                puppet.Faction = e.Faction;
                MakePuppet(puppet);
                GetParent().AddChild(puppet);
                puppet.RemoveFromGroup(WorldOrigin.Group); // placed from universe positions every tick, never parked
                puppet.RemoveFromGroup(Gameplay.Combat.CombatWorld.ShipGroup);
                _combat.Register(puppet);
                _puppets[e.NetId] = puppet;
            }
            var to = new UniversePosition(e.X, e.Y, e.Z);
            var q = new Quaternion(e.Qx, e.Qy, e.Qz, e.Qw).Normalized();
            var from = to;
            if (sa.Ships.FirstOrDefault(p => p.NetId == e.NetId) is { NetId: not 0 } prev)
            {
                from = new UniversePosition(prev.X, prev.Y, prev.Z) + moved;
                q = new Quaternion(prev.Qx, prev.Qy, prev.Qz, prev.Qw).Normalized().Slerp(q, t);
            }
            var step = Minus(to, from);
            var speed = sa == sb || from == to ? V(sb.Velocity) : G(UniversePosition.Scale(step, 1 / span) - default(UniversePosition));
            speed = _speeds[e.NetId] = _speeds.TryGetValue(e.NetId, out var before) && before.DistanceTo(speed) < 200f ? before.Lerp(speed, 0.2f) : speed; // no jumps at each snapshot
            puppet.GlobalTransform = new Transform3D(new Basis(q), WorldOrigin.ToWorld(reference + end + from + UniversePosition.Scale(step, along)) + speed * carry);
            puppet.LinearVelocity = speed + Reference(sb.Reference, _system.TimeS).Velocity - FrameVelocity(puppet);
        }
        foreach (var gone in _puppets.Keys.Where(k => !seen.Contains(k)).ToList()) { _puppets[gone].QueueFree(); _puppets.Remove(gone); _speeds.Remove(gone); }
    }

    /// <summary>How fast the snapshots' centre goes, relative to the reference.</summary>
    Vector3 CentreVelocity(ShipSnapshot a, ShipSnapshot b) =>
        a == b ? V(b.Velocity) : G(UniversePosition.Scale(Minus(Between(a, b, 1), Between(a, b, 0)), 1 / Math.Max(0.001, b.HostTimeS - a.HostTimeS)) - default(UniversePosition));

    /// <summary>Rounds and missiles from the latest snapshot, carried to the time the view shows.</summary>
    void DrawTracers()
    {
        if (_tracerMesh == null || Latest is not { } snap) return;
        _tracerMesh.ClearSurfaces();
        if (snap.Rounds.Count == 0 && snap.Missiles.Count == 0) return;
        var centre = PlaceOf(snap, Vector3.Zero, Vector3.Zero);
        float age = (float)(_system.TimeS + _lead - snap.SystemTimeS);
        var station = Reference(snap.Reference, _system.TimeS).Velocity - FrameVelocity(_ship); // the centre itself moves with the reference
        _tracerMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        void Add(ShipSnapshot.Tracer t, float seconds, Color color)
        {
            var v = new Vector3(t.Vx, t.Vy, t.Vz) - station;
            var p = centre + new Vector3(t.X, t.Y, t.Z) + v * age;
            _tracerMesh.SurfaceSetColor(color); _tracerMesh.SurfaceAddVertex(p);
            _tracerMesh.SurfaceSetColor(color); _tracerMesh.SurfaceAddVertex(p - v * seconds);
        }
        foreach (var t in snap.Rounds) Add(t, 0.02f, new Color(1f, 0.85f, 0.4f));
        foreach (var t in snap.Missiles) Add(t, 0.05f, new Color(1f, 0.5f, 0.2f));
        _tracerMesh.SurfaceEnd();
    }
}
