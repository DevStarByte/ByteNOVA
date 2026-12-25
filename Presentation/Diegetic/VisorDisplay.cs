using System;
using System.Linq;
using ByteNOVA.Gameplay.Characters;
using ByteNOVA.Gameplay.Combat;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Presentation.Cockpit;
using ByteNOVA.Simulation.Combat;
using Godot;

namespace ByteNOVA.Presentation.Diegetic;

/// <summary>
/// The helmet visor's projection (TD-089), drawn on the visor's inner surface so it moves with the head, and only while
/// a helmet is on: the aim point and the name of what you look at, the suit's warnings, radio traffic, helmet-cued
/// target marks (contacts, lock bracket and readout, lead markers, hit confirm), EVA readouts with the hatch marked,
/// and the dark of hypoxia or of being knocked out. Flight data lives on the canopy glass and cockpit screens.
/// </summary>
public partial class VisorDisplay : Node
{
    [Export] public PlayerCharacter Player { get; set; } = null!;
    [Export] public ShipController Ship { get; set; } = null!;
    [Export] public CombatWorld Combat { get; set; } = null!;
    [Export] public PlayerRespawn Respawn { get; set; } = null!;
    [Export] public PilotSuit Suit { get; set; } = null!;
    [Export] public World.Economy.TrafficController? Traffic { get; set; }

    ISuitMounts _mounts = null!;
    WorldScreen _glass = null!;
    MeshInstance3D _shade = null!;
    StandardMaterial3D _shadeMaterial = null!;
    float _hitPip, _killText, _time;
    bool _hitHull;

    public WorldScreen Glass => _glass;

    public override void _Ready()
    {
        _mounts = SuitMounts.For(Player);
        _glass = new WorldScreen { Name = "VisorGlass", Glass = true, RefreshS = 0f, ActiveDistanceM = 1f, Paint = Draw, VisualLayers = _mounts.Layers };
        _mounts.Visor.AddChild(_glass);
        _shadeMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0f, 0f, 0f, 0f), NoDepthTest = true, RenderPriority = 9, // under the projection's light
        };
        _shade = new MeshInstance3D { Name = "VisorShade", Mesh = new QuadMesh(), MaterialOverride = _shadeMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = _mounts.Layers };
        _mounts.Visor.AddChild(_shade);
        Combat.ShipEventRaised += OnShipEvent;
    }

    public override void _ExitTree() => Combat.ShipEventRaised -= OnShipEvent;

    void OnShipEvent(ShipController ship, Simulation.Ships.ShipEvent e)
    {
        if (ship == Ship || e.SourceId < 0 || e.SourceId != Combat.IdOf(Ship)) return;
        switch (e.Kind)
        {
            case Simulation.Ships.ShipEventKind.ShieldHit: _hitPip = 0.16f; _hitHull = false; break;
            case Simulation.Ships.ShipEventKind.HullHit: _hitPip = 0.16f; _hitHull = true; break;
            case Simulation.Ships.ShipEventKind.Destroyed: _killText = 2f; break;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        _hitPip = MathF.Max(0f, _hitPip - dt);
        _killText = MathF.Max(0f, _killText - dt);
        _glass.Visible = _mounts.HelmetOn && (Player.Body?.VisorDisplay ?? true); // TD-088: suits differ in their helmet systems
        // The glass fills the eye's field of view at its distance, so the page maps onto what you see.
        var size = GetViewport().GetVisibleRect().Size;
        float d = MathF.Max(0.06f, -(Player.Eyes.GlobalTransform.AffineInverse() * _glass.GlobalPosition).Z); // the mount's distance ahead of the eyes
        float h = 2f * d * MathF.Tan(Mathf.DegToRad(Player.Eyes.Fov) / 2f);
        var res = new Vector2I((int)MathF.Min(size.X, 1920f), (int)MathF.Min(size.Y, 1920f * size.Y / MathF.Max(1f, size.X)));
        var glassSize = new Vector2(h * size.X / MathF.Max(1f, size.Y), h);
        _glass.Resize(glassSize, res);
        // Out cold: hypoxia darkens the view over the seconds of consciousness left; after death it's black until you wake.
        float dark = Suit.Oxygen.HypoxiaS > 0f ? MathF.Min(0.97f, Suit.Oxygen.HypoxiaS / Suit.Oxygen.ConsciousSeconds) : 0f;
        if (Respawn.RespawnIn > 0f) dark = 1f;
        ((QuadMesh)_shade.Mesh).Size = glassSize * 1.05f;
        _shadeMaterial.AlbedoColor = new Color(0f, 0f, 0f, dark);
        _shade.Visible = dark > 0f;
    }

    Vector2? At(Vector3 world) => _glass.Project(Player.Eyes.GlobalPosition, world);

    void Draw(MfdCanvas c)
    {
        if (Ship.State == null) return;
        var size = new Vector2(_glass.Resolution.X, _glass.Resolution.Y);
        var center = size / 2f;
        float scale = size.Y / 1080f;
        int font = (int)(22 * scale);

        // Suit warnings, top centre, blinking.
        var cautions = Warnings.Suit(Suit, Player);
        if (cautions.Count > 0 && _time % 0.8f < 0.55f)
        {
            float y = 60f * scale;
            foreach (var w in cautions) { WorldScreen.Centered(c, new Vector2(center.X, y), w.Text, w.Danger ? WorldScreen.Danger : WorldScreen.Warn, font + 2); y += font + 14; }
        }
        if (Traffic != null && !string.IsNullOrEmpty(Traffic.Comms) && Traffic.CommsAge <= 20)
            WorldScreen.Centered(c, new Vector2(center.X, 150f * scale), $"COMMS  {Traffic.Comms}", Traffic.Comms.StartsWith("MAYDAY") ? WorldScreen.Danger : WorldScreen.Primary, font);

        if (GetTree().GetFirstNodeInGroup(Gameplay.Tutorial.Briefing.Group) is Gameplay.Tutorial.Briefing { Finished: false } briefing) // what's said, as subtitles
            WorldScreen.Centered(c, new Vector2(center.X, size.Y - 90f * scale), $"{briefing.Speaker}: {briefing.Subtitle}", WorldScreen.Primary, font - 2);

        switch (Player.State)
        {
            case PlayerCharacter.Mode.OnFoot:
                c.DrawCircle(center, 3f * scale, WorldScreen.Dim);
                if (Player.Focus is { } focus) WorldScreen.Centered(c, center + new Vector2(0f, 50f * scale), focus.Prompt.ToUpperInvariant(), WorldScreen.Primary, font);
                break;
            case PlayerCharacter.Mode.Eva:
                DrawEva(c, center, scale, font);
                break;
            default:
                DrawTargets(c, scale, font);
                if (_killText > 0f) WorldScreen.Centered(c, center + new Vector2(0f, -90f * scale), "TARGET DESTROYED", WorldScreen.Warn, font + 4);
                break;
        }

        if (Player.Body?.Emotes is { } emotes) // TD-094: the emote wheel, and why a pick didn't play
        {
            if (emotes.Open && emotes.Surface == EmoteController.WheelSurface.Visor) EmoteWheelArt.Draw(c, center, 340f * scale, emotes, font + 6);
            if (emotes.Notice.Length > 0) WorldScreen.Centered(c, center + new Vector2(0f, 90f * scale), emotes.Notice.ToUpperInvariant(), WorldScreen.Warn, font);
        }

        if (Respawn.RespawnIn > 0f)
            WorldScreen.Centered(c, center, $"{Respawn.LastCause}  —  WAKING IN {Mathf.CeilToInt(Respawn.RespawnIn)}", WorldScreen.Danger, font + 4);
    }

    void DrawTargets(MfdCanvas c, float scale, int font)
    {
        var sensors = Ship.State.Sensors;
        foreach (var contact in sensors.Contacts)
        {
            if (At(ToG(contact.Position)) is not { } p) continue;
            bool isLock = contact.Id == sensors.LockTargetId;
            float r = (isLock ? 22f : 12f) * scale;
            var color = isLock && sensors.LockStatus == LockStatus.Locked ? WorldScreen.Warn : WorldScreen.Primary;
            c.DrawRect(new Rect2(p - new Vector2(r, r), new Vector2(r, r) * 2f), color, filled: false, width: isLock ? 2f : 1f);
            if (Ship.State.Mode == Simulation.Ships.ShipMode.Scan && Combat.ShipById(contact.Id) is { } scanned)
            {
                var def = scanned.State.Definition;
                WorldScreen.Text(c, p + new Vector2(r + 6f, isLock ? 34f * scale : 4f),
                    $"{def.Manufacturer.ToUpperInvariant()} {def.Model.ToUpperInvariant()}  {(Combat.Reputation.Faction(scanned.Faction)?.Name ?? scanned.Faction).ToUpperInvariant()} ({Combat.Reputation.Attitude(scanned.Faction)})  {contact.Distance / 1000f:F1} km",
                    WorldScreen.Dim, font - 4);
            }
            if (!isLock) continue;
            string status = sensors.LockStatus == LockStatus.Locked ? $"LOCK  {contact.Distance / 1000f:F2} km" : $"LOCKING {sensors.LockProgress * 100f:F0} %";
            WorldScreen.Text(c, p + new Vector2(r + 6f, -6f), status, color, font - 2);
            if (Combat.ShipById(contact.Id)?.State is { } target)
                WorldScreen.Text(c, p + new Vector2(r + 6f, 16f * scale), $"SHD {target.ShieldCharge:F0}  HULL {target.HullHealth * 100f:F0} %", color, font - 2);
        }
        var ship = Ship.GetGlobalTransformInterpolated();
        if (_hitPip > 0f && At(ship.Origin - ship.Basis.Z * 5000f) is { } nose)
            foreach (var d in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
                c.DrawLine(nose + d * 7f * scale, nose + d * 15f * scale, _hitHull ? WorldScreen.Warn : WorldScreen.Primary, 2.5f);

        // Lead markers: where to point the nose so rounds meet the locked target (amber guns, blue energy weapons).
        if (sensors.LockStatus != LockStatus.Locked || sensors.LockedContact is not { } locked) return;
        foreach (bool energy in new[] { false, true })
        {
            float? speed = null;
            foreach (var w in Ship.State.Weapons)
                if (Ship.State.IsSelected(w) && w.Definition.UsesAmmo != energy) { speed = w.Definition.MuzzleVelocityMps; break; }
            if (speed is not { } muzzle) continue;
            var lead = Gunnery.LeadPoint(ToN(Ship.GlobalPosition), ToN(Ship.LinearVelocity), locked.Position, locked.Velocity, muzzle);
            if (lead is not { } aim || At(ToG(aim)) is not { } lp) continue;
            var col = energy ? new Color(0.45f, 0.8f, 1f) : WorldScreen.Warn;
            float k = 9f * scale;
            c.DrawPolyline(new[] { lp + new Vector2(0, -k), lp + new Vector2(k, 0), lp + new Vector2(0, k), lp + new Vector2(-k, 0), lp + new Vector2(0, -k) }, col, 2f);
        }
    }

    void DrawEva(MfdCanvas c, Vector2 center, float scale, int font)
    {
        var eva = Player.Eva;
        c.DrawCircle(center, 3f * scale, WorldScreen.Dim);
        var relative = eva.Velocity - eva.ShipPointVelocity();
        float range = eva.Ship == null ? 0f : eva.GlobalPosition.DistanceTo(eva.Ship.GlobalPosition);
        var o2 = Suit.Oxygen;
        WorldScreen.Lines(c, new Vector2(60f * scale, center.Y - 80f * scale), new (string, Color)[]
        {
            ($"REL  {relative.Length(),6:F2} m/s", relative.Length() > 3f ? WorldScreen.Warn : WorldScreen.Primary),
            ($"RNG  {range,6:F1} m", range > 100f ? WorldScreen.Warn : WorldScreen.Primary),
            ($"ΔV   {eva.Pack.RemainingDeltaV,6:F1} m/s", eva.Pack.RemainingDeltaV < 5f ? WorldScreen.Warn : WorldScreen.Primary),
            ($"O2   {(int)o2.RemainingS / 60}:{(int)o2.RemainingS % 60:D2}", o2.RemainingS < 60f ? WorldScreen.Danger : WorldScreen.Primary),
            (eva.MatchShip ? "MATCHING SHIP" : "", WorldScreen.Warn),
            (eva.Carried is { } crate ? $"CARRYING {crate.Tonnes:0.00} t {crate.Good.ToUpperInvariant()}" : "", WorldScreen.Warn),
            (eva.Notice, WorldScreen.Dim),
        }, font - 2);
        string? label = eva.NearHatch is not { } hatch ? null
            : eva.Carried is { } held
                ? !eva.NearOwnHatch ? "HANDS FULL"
                : Player.OwnShip.State.Cargo.FreeM3 > 0 ? $"STOW THE {held.Good.ToUpperInvariant()} IN THE HOLD" : $"HOLD FULL: LET GO OF THE {held.Good.ToUpperInvariant()}"
                : $"ENTER THE {hatch.Label(Player.OwnShip).ToUpperInvariant()}";
        if (label != null) WorldScreen.Centered(c, center + new Vector2(0f, 50f * scale), label, WorldScreen.Primary, font);
        if (eva.Ship != null) // the suit marks your own ship's hatch
            foreach (var node in GetTree().GetNodesInGroup(Gameplay.Interaction.Airlock.Group))
                if (node is Gameplay.Interaction.Airlock a && a.Ship == eva.Ship && At(a.OuterWorldPoint) is { } p)
                    c.DrawArc(p, 10f * scale, 0f, Mathf.Tau, 20, WorldScreen.Primary, 2f);
    }

    static Vector3 ToG(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
    static System.Numerics.Vector3 ToN(Vector3 v) => new(v.X, v.Y, v.Z);
}
