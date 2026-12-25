using System;
using ByteNOVA.Networking.Replication;
using Godot;
using V3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// A whole articulated human in a spacesuit (TD-082), the one body used everywhere: the local player's first-person body,
/// co-op crew seen by others, and (later) station NPCs. Spawnable on its own: <c>new SuitBody(style)</c>, add it anywhere,
/// set its transform (feet on the floor, facing -Z), set the pose inputs, call <see cref="Animate"/> every frame.
/// Bones are a hand-built set of joint nodes solved each frame: two-bone IK for arms and legs (<see cref="BodyMath"/>),
/// a distance-driven gait so feet plant, and procedural poses for standing, crouching, seated and floating.
/// Plain materials (core first, art later).
/// </summary>
public sealed partial class SuitBody : Node3D, Characters.IHumanBody
{
    public enum Stance : byte { Stand, Crouch, Seated, Float }
    public enum CarryKind : byte { None, Crate, Extinguisher }

    // Eye points (body-local) per stance. The player's camera sits here; drivers place the body from the eye.
    public static readonly Vector3 EyeStand = new(0f, 1.65f, -0.10f);
    public static readonly Vector3 EyeCrouch = new(0f, 1.12f, -0.22f);
    public static readonly Vector3 EyeSeated = new(0f, 1.25f, -0.10f);

    /// <summary>
    /// Default seated reach targets relative to the seated eye: the Kestrel's side throttle (left) and side stick (right)
    /// grips, and the rudder pedals on the cockpit floor.
    /// </summary>
    public static readonly Vector3 ThrottleFromEye = new(-0.85f, -0.39f, -0.15f), StickFromEye = new(0.85f, -0.35f, -0.12f);
    public static readonly Vector3 PedalLFromEye = new(-0.17f, -1.14f, -0.58f), PedalRFromEye = new(0.17f, -1.14f, -0.58f);

    // ---------------------------------------------------------------- pose inputs (set before Animate)
    public Stance Pose { get; set; } = Stance.Stand;
    /// <summary>Head pitch, rad (negative looks down). Looking down bends the waist so you can see your boots.</summary>
    public float Pitch { get; set; }
    /// <summary>Hand target in body-local space (a panel, a patch point, a door control), or null.</summary>
    public Vector3? Reach { get; set; }
    public CarryKind Carry { get; set; }
    /// <summary>Suit pack thrusters firing (EVA).</summary>
    public bool Thrusting { get; set; }
    /// <summary>Raise the left forearm in front of the eyes to read the wrist display.</summary>
    public bool RaiseWrist { get; set; }
    /// <summary>0 arm down … 1 wrist raised and readable.</summary>
    public float WristRaised => _wrist;
    /// <summary>
    /// Mount for a wrist display: on the back of the left forearm, +Y out of the screen, -Z toward the hand. A small screen
    /// (about 0.09 × 0.06 m) goes here; it rides the arm through every pose.
    /// </summary>
    public Node3D WristMount { get; private set; } = null!;
    /// <summary>Mount at the visor's centre in front of the eyes (-Z = where the head looks, +Y up) for crew seen from outside.</summary>
    public Node3D VisorMount { get; private set; } = null!;
    /// <summary>Seated: stick deflection (-1..1) and throttle lever travel (-1 back … 1 forward).</summary>
    public Vector2 Stick { get; set; }
    public float Throttle { get; set; }
    /// <summary>Seated overrides (body-local) for seats other than the pilot's (turret grips, co-pilot pedals...).</summary>
    public Vector3? SeatHandL { get; set; }
    public Vector3? SeatHandR { get; set; }
    public Vector3? SeatFootL { get; set; }
    public Vector3? SeatFootR { get; set; }
    /// <summary>Helmet on (spacesuit sealed) or off (bare head: indoors, station crew).</summary>
    public bool Helmet
    {
        get => _helmet.Visible;
        set { _helmet.Visible = value; _bareHead.Visible = !value; }
    }
    /// <summary>Overall size: 1 = 1.80 m.</summary>
    public float HeightScale { get => _rig.Scale.X; set => _rig.Scale = Vector3.One * value; }

    /// <summary>The (smoothed) eye point for the current stance, body-local, before height scaling.</summary>
    public Vector3 Eye => EyeRig * HeightScale;
    /// <summary>The eye in the rig's own (1.80 m) frame; everything is posed in this frame, then scaled.</summary>
    Vector3 EyeRig => Pose == Stance.Seated ? EyeSeated : EyeStand.Lerp(EyeCrouch, _crouch);
    /// <summary>A point given in the body's frame (world-sized, e.g. a grip or a panel) in the rig's 1.80 m frame.</summary>
    Vector3 ToRig(Vector3 bodyLocal) => bodyLocal / HeightScale;

    public readonly bool FirstPerson;
    public readonly PlayerModel.Style Style;

    readonly Node3D _rig = new() { Name = "Rig" };
    Node3D _pelvis = null!, _torso = null!, _head = null!;
    Node3D _upperArmL = null!, _upperArmR = null!, _forearmL = null!, _forearmR = null!, _handL = null!, _handR = null!;
    Node3D _thighL = null!, _thighR = null!, _shinL = null!, _shinR = null!, _footL = null!, _footR = null!;
    Node3D _elbowL = null!, _elbowR = null!, _kneeL = null!, _kneeR = null!;
    readonly Node3D[] _fingersL = new Node3D[10], _fingersR = new Node3D[10];
    Node3D _crate = null!, _extinguisher = null!, _helmet = null!, _bareHead = null!;
    StandardMaterial3D _thrusterMat = null!;
    readonly uint _layers;

    BodyMath.Gait _gait;
    float _crouch, _reach, _time, _float, _wrist;
    Vector3 _reachTarget;

    public SuitBody() : this(PlayerModel.Styles[0]) { }

    public SuitBody(PlayerModel.Style style, bool firstPerson = false, uint layers = 1)
    {
        Style = style;
        FirstPerson = firstPerson;
        _layers = layers;
        Name = "SuitBody";
        AddChild(_rig);
        Build();
    }

    // ---------------------------------------------------------------- NPC body (TD-085's IHumanBody)

    /// <summary>A station person: their clothes' colour on the suit, no helmet, their height.</summary>
    public static SuitBody ForNpc(Characters.BodyLook look) => new(new PlayerModel.Style(
        look.Clothing, look.Clothing.Darkened(0.55f), look.Clothing.Lightened(0.35f), new Color(0.3f, 0.5f, 0.6f), "Npc"))
    {
        Name = "Body", Helmet = false, HeightScale = look.HeightM / 1.80f,
    };

    Node3D Characters.IHumanBody.Root => this;

    void Characters.IHumanBody.Animate(Vector3 localVelocity, Characters.BodyActivity activity, float dt)
    {
        Pose = activity is Characters.BodyActivity.Sit or Characters.BodyActivity.Sleep ? Stance.Seated : Stance.Stand; // shortcut: sleeping sits until a lying pose exists
        bool sitting = Pose == Stance.Seated;
        SeatHandL = sitting ? new Vector3(-0.16f, 0.62f, -0.30f) : null; // hands in the lap, not on a flight stick
        SeatHandR = sitting ? new Vector3(0.16f, 0.62f, -0.30f) : null;
        SeatFootL = sitting ? new Vector3(-0.14f, BodyMath.AnkleHeight, -0.50f) : null;
        SeatFootR = sitting ? new Vector3(0.14f, BodyMath.AnkleHeight, -0.50f) : null;
        Reach = activity == Characters.BodyActivity.Work ? new Vector3(0.18f, 1.10f, -0.50f) * HeightScale : null;
        Pitch = activity == Characters.BodyActivity.Work ? -0.35f : 0f;
        Animate(dt, localVelocity);
    }

    // ---------------------------------------------------------------- animation

    /// <summary>Solves the pose for this frame. <paramref name="localVelocity"/> is the body's velocity in its own frame, m/s.</summary>
    public void Animate(float dt, Vector3 localVelocity, bool onFloor = true)
    {
        dt = Math.Clamp(dt, 0f, 0.1f);
        _time += dt;
        bool walking = (Pose == Stance.Stand || Pose == Stance.Crouch) && onFloor;
        float speed = walking ? new Vector2(localVelocity.X, localVelocity.Z).Length() : 0f;
        _gait.Advance(dt, speed);
        _crouch = Mathf.MoveToward(_crouch, Pose == Stance.Crouch ? 1f : 0f, dt * 4f);
        _float = Mathf.MoveToward(_float, Pose == Stance.Float || (!onFloor && Pose != Stance.Seated) ? 1f : 0f, dt * 2f);
        _reach = Mathf.MoveToward(_reach, Reach != null ? 1f : 0f, dt * 5f);
        _wrist = Mathf.MoveToward(_wrist, RaiseWrist && Carry == CarryKind.None && Pose != Stance.Seated ? 1f : 0f, dt * 4f);
        if (Reach is { } r) _reachTarget = ToRig(r);

        var j = Pose == Stance.Seated ? Seated() : Standing(localVelocity, speed);
        Apply(j);
    }

    /// <summary>Joint positions in body-local space, plus palm directions and finger grip.</summary>
    struct Joints
    {
        public Vector3 Pelvis, Chest, ShoulderL, ShoulderR, HipL, HipR, HandL, HandR, AnkleL, AnkleR;
        public Vector3 ElbowPoleL, ElbowPoleR, KneePole;
        public float GripL, GripR, ToeL, ToeR;
    }

    Joints Standing(Vector3 velocity, float speed)
    {
        var eye = EyeRig;
        float lean = BodyMath.WaistLean(Pitch) * (1f - _float);
        // The head pitches on the neck, so looking down puts the eyes ahead of the chest; the waist bends a little more.
        var chest = NeckFor(eye, Pitch) + new Vector3(0f, -0.07f, 0.6f * lean + 0.04f * _crouch);
        var pelvis = new Vector3(0f, Mathf.Lerp(0.97f, 0.50f, _crouch), lean + 0.10f * _crouch);

        // Gait: feet planted for the stance part of the cycle (they slide back exactly as the body moves on).
        var dir = speed > 0.05f ? new Vector3(velocity.X, 0f, velocity.Z) / speed : Vector3.Forward;
        float stride = BodyMath.StrideLength(speed), stance = BodyMath.StanceFraction(stride);
        float lift = 0.10f + 0.06f * Mathf.Clamp(speed / 5f, 0f, 1f);
        var (alongL, liftL) = BodyMath.Foot(_gait.Phase, stride, stance, lift);
        var (alongR, liftR) = BodyMath.Foot(_gait.Phase + 0.5f, stride, stance, lift);
        float b = _gait.Blend * (1f - _float);
        pelvis.Y -= b * 0.03f * (0.5f + 0.5f * MathF.Cos(_gait.Phase * Mathf.Tau * 2f)); // lowest at double support
        float restZ = -0.04f * _crouch;
        var ankleL = new Vector3(-0.12f - 0.04f * _crouch, BodyMath.AnkleHeight, restZ) + dir * (alongL * b) + Vector3.Up * (liftL * b);
        var ankleR = new Vector3(0.12f + 0.04f * _crouch, BodyMath.AnkleHeight, restZ) + dir * (alongR * b) + Vector3.Up * (liftR * b);

        // Arms swing with the opposite leg.
        var shoulderL = chest + new Vector3(-0.20f, 0f, 0f);
        var shoulderR = chest + new Vector3(0.20f, 0f, 0f);
        var handL = shoulderL + new Vector3(-0.07f, -0.54f + 0.12f * _crouch, -0.04f - 0.10f * _crouch) + new Vector3(0f, 0f, dir.Z * alongR * 0.45f * b);
        var handR = shoulderR + new Vector3(0.07f, -0.54f + 0.12f * _crouch, -0.04f - 0.10f * _crouch) + new Vector3(0f, 0f, dir.Z * alongL * 0.45f * b);
        float gripL = 0.35f, gripR = 0.35f;

        if (_float > 0f)
        {
            // Weightless: no walk cycle; the body hangs relaxed (knees and hips a little flexed, arms forward) and drifts.
            float drift = MathF.Sin(_time * 1.1f), sway = MathF.Cos(_time * 0.8f);
            var fPelvis = new Vector3(0f, 0.99f, 0.05f);
            var fAnkleL = new Vector3(-0.15f, 0.17f + drift * 0.04f, 0.14f - sway * 0.05f);
            var fAnkleR = new Vector3(0.16f, 0.15f - drift * 0.04f, 0.10f + sway * 0.05f);
            var fHandL = shoulderL + new Vector3(-0.14f, -0.36f + drift * 0.03f, -0.28f);
            var fHandR = shoulderR + new Vector3(0.14f, -0.36f - drift * 0.03f, -0.28f);
            pelvis = pelvis.Lerp(fPelvis, _float);
            ankleL = ankleL.Lerp(fAnkleL, _float); ankleR = ankleR.Lerp(fAnkleR, _float);
            handL = handL.Lerp(fHandL, _float); handR = handR.Lerp(fHandR, _float);
        }

        var j = new Joints
        {
            Pelvis = pelvis, Chest = chest, ShoulderL = shoulderL, ShoulderR = shoulderR,
            HipL = pelvis + new Vector3(-0.10f, -0.06f, 0f), HipR = pelvis + new Vector3(0.10f, -0.06f, 0f),
            HandL = handL, HandR = handR, AnkleL = ankleL, AnkleR = ankleR,
            ElbowPoleL = new Vector3(-0.4f, -0.3f, 1f), ElbowPoleR = new Vector3(0.4f, -0.3f, 1f),
            KneePole = new Vector3(0f, 0f, -1f), GripL = gripL, GripR = gripR,
            ToeL = liftL * b * 2.5f, ToeR = liftR * b * 2.5f,
        };
        Hold(ref j);
        return j;
    }

    Joints Seated()
    {
        var eye = EyeSeated;
        var chest = NeckFor(eye, Pitch) + new Vector3(0f, -0.07f, 0f);
        var pelvis = new Vector3(0f, 0.57f, 0.06f);
        // Grips and pedals are where they are in the cockpit (offsets from the eye, world-sized): taller or shorter bodies reach for the same spots.
        float k = 1f / HeightScale;
        var throttle = SeatHandL is { } hl ? ToRig(hl) : eye + (ThrottleFromEye + new Vector3(0f, 0f, -Throttle * 0.06f)) * k;
        var stick = SeatHandR is { } hr ? ToRig(hr) : eye + (StickFromEye + new Vector3(Stick.X * 0.04f, 0f, -Stick.Y * 0.04f)) * k;
        var j = new Joints
        {
            Pelvis = pelvis, Chest = chest,
            ShoulderL = chest + new Vector3(-0.20f, 0f, 0f), ShoulderR = chest + new Vector3(0.20f, 0f, 0f),
            HipL = pelvis + new Vector3(-0.10f, -0.06f, 0f), HipR = pelvis + new Vector3(0.10f, -0.06f, 0f),
            HandL = throttle, HandR = stick,
            AnkleL = SeatFootL is { } fl ? ToRig(fl) : eye + PedalLFromEye * k, AnkleR = SeatFootR is { } fr ? ToRig(fr) : eye + PedalRFromEye * k,
            ElbowPoleL = new Vector3(-1f, -1f, 0.6f), ElbowPoleR = new Vector3(1f, -1f, 0.6f),
            KneePole = new Vector3(0f, 0.6f, -1f), GripL = 0.9f, GripR = 0.9f, ToeL = 0.25f, ToeR = 0.25f,
        };
        Hold(ref j);
        return j;
    }

    /// <summary>Carried things go in the hands; a reach target pulls the nearer hand to it (overriding what it held).</summary>
    void Hold(ref Joints j)
    {
        var front = j.Chest + new Vector3(0f, -0.30f, -0.44f);
        if (Carry == CarryKind.Crate)
        {
            j.HandL = front + new Vector3(-0.22f, 0f, 0f);
            j.HandR = front + new Vector3(0.22f, 0f, 0f);
            j.ElbowPoleL = new Vector3(-1f, -1f, 0f); j.ElbowPoleR = new Vector3(1f, -1f, 0f);
            j.GripL = j.GripR = 0.6f;
        }
        else if (Carry == CarryKind.Extinguisher)
        {
            j.HandR = j.Chest + new Vector3(0.17f, -0.40f, -0.38f);
            j.HandL = j.Chest + new Vector3(-0.04f, -0.26f, -0.50f);
            j.ElbowPoleR = new Vector3(1f, -1f, 0.3f); j.ElbowPoleL = new Vector3(-1f, -1f, 0f);
            j.GripL = j.GripR = 0.85f;
        }
        if (_wrist > 0f)
        {
            // Forearm across in front of the face, back of the wrist turned up toward the eyes.
            float lift = _wrist * _wrist * (3f - 2f * _wrist);
            j.HandL = j.HandL.Lerp(EyeRig + new Vector3(0.02f, -0.22f, -0.30f), lift);
            j.ElbowPoleL = j.ElbowPoleL.Lerp(new Vector3(-1f, -0.6f, 0f), lift);
        }
        if (_reach <= 0f) return;
        bool left = Carry == CarryKind.None && _wrist <= 0f && _reachTarget.X < -0.05f;
        float w = _reach * _reach * (3f - 2f * _reach);
        if (left) { j.HandL = j.HandL.Lerp(_reachTarget, w); j.GripL = Mathf.Lerp(j.GripL, 0.15f, w); }
        else { j.HandR = j.HandR.Lerp(_reachTarget, w); j.GripR = Mathf.Lerp(j.GripR, 0.15f, w); }
    }

    void Apply(Joints j)
    {
        var torso = Bone(j.Chest, j.Pelvis, Vector3.Back);
        _torso.Transform = new Transform3D(torso, j.Chest);
        _pelvis.Transform = new Transform3D(torso, j.Pelvis);
        _head.Transform = new Transform3D(Basis.FromEuler(new Vector3(Pitch, 0f, 0f)), NeckFor(EyeRig, Pitch));

        // Raising the wrist twists the left forearm so the display on its back turns toward the eyes.
        var twistL = Vector3.Forward.Lerp(Vector3.Down, _wrist * _wrist * (3f - 2f * _wrist)).Normalized();
        Arm(j.ShoulderL, j.HandL, j.ElbowPoleL, j.GripL, -1f, twistL, _upperArmL, _elbowL, _forearmL, _handL, _fingersL);
        Arm(j.ShoulderR, j.HandR, j.ElbowPoleR, j.GripR, 1f, Vector3.Forward, _upperArmR, _elbowR, _forearmR, _handR, _fingersR);
        Leg(j.HipL, j.AnkleL, j.KneePole, j.ToeL, _thighL, _kneeL, _shinL, _footL);
        Leg(j.HipR, j.AnkleR, j.KneePole, j.ToeR, _thighR, _kneeR, _shinR, _footR);

        _crate.Visible = Carry == CarryKind.Crate;
        _crate.Position = (_handL.Position + _handR.Position) * 0.5f;
        _extinguisher.Visible = Carry == CarryKind.Extinguisher;
        _thrusterMat.EmissionEnergyMultiplier = Thrusting ? 3f : 0.15f;
    }

    static void Arm(Vector3 shoulder, Vector3 hand, Vector3 pole, float grip, float side, Vector3 twist,
                    Node3D upper, Node3D elbowNode, Node3D fore, Node3D handNode, Node3D[] fingers)
    {
        var wrist = ToGodot(BodyMath.Reachable(ToNum(shoulder), ToNum(hand), BodyMath.UpperArm, BodyMath.Forearm));
        var elbow = ToGodot(BodyMath.SolveJoint(ToNum(shoulder), ToNum(wrist), BodyMath.UpperArm, BodyMath.Forearm, ToNum(pole)));
        upper.Transform = new Transform3D(Bone(shoulder, elbow, Vector3.Back), shoulder);
        elbowNode.Position = elbow;
        var foreBasis = Bone(elbow, wrist, twist);
        fore.Transform = new Transform3D(foreBasis, elbow);
        // The hand continues the forearm: fingers down local -Y, index toward local -Z, palm facing side·X (the midline).
        handNode.Transform = new Transform3D(foreBasis, wrist);
        float curl = Mathf.Lerp(0.15f, 1.35f, grip);
        for (int i = 0; i < 8; i++) fingers[i].Rotation = new Vector3(0f, 0f, side * curl * (i % 2 == 0 ? 0.8f : 1.1f));
        fingers[8].Rotation = new Vector3(-0.5f - curl * 0.3f, 0f, side * curl * 0.4f);
        fingers[9].Rotation = new Vector3(0f, 0f, side * curl * 0.6f);
    }

    static void Leg(Vector3 hip, Vector3 ankle, Vector3 pole, float toe, Node3D thigh, Node3D kneeNode, Node3D shin, Node3D foot)
    {
        var a = ToGodot(BodyMath.Reachable(ToNum(hip), ToNum(ankle), BodyMath.Thigh, BodyMath.Shin));
        var knee = ToGodot(BodyMath.SolveJoint(ToNum(hip), ToNum(a), BodyMath.Thigh, BodyMath.Shin, ToNum(pole)));
        thigh.Transform = new Transform3D(Bone(hip, knee, Vector3.Back), hip);
        var shinBasis = Bone(knee, a, Vector3.Back);
        kneeNode.Transform = new Transform3D(shinBasis, knee);
        shin.Transform = new Transform3D(shinBasis, knee);
        foot.Transform = new Transform3D(new Basis(Vector3.Right, Mathf.Clamp(toe, -0.5f, 0.6f)), a); // toes up in the swing
    }

    /// <summary>The eye point in the head's frame (the head pivots at the top of the neck).</summary>
    static readonly Vector3 EyeFromNeck = new(0f, 0.13f, -0.10f);

    /// <summary>Top of the neck for an eye point and head pitch: the eye is where the camera is, the neck follows.</summary>
    static Vector3 NeckFor(Vector3 eye, float pitch) => eye - Basis.FromEuler(new Vector3(pitch, 0f, 0f)) * EyeFromNeck;

    /// <summary>A bone frame at <paramref name="from"/> whose local -Y points at <paramref name="to"/>; local +Z follows <paramref name="hint"/>.</summary>
    static Basis Bone(Vector3 from, Vector3 to, Vector3 hint)
    {
        var y = from - to;
        y = y.LengthSquared() < 1e-10f ? Vector3.Up : y.Normalized();
        var z = hint - y * hint.Dot(y);
        if (z.LengthSquared() < 1e-6f) z = Vector3.Up - y * y.Y;
        if (z.LengthSquared() < 1e-6f) z = Vector3.Back;
        z = z.Normalized();
        return new Basis(y.Cross(z), y, z);
    }

    static V3 ToNum(Vector3 v) => new(v.X, v.Y, v.Z);
    static Vector3 ToGodot(V3 v) => new(v.X, v.Y, v.Z);

    // ---------------------------------------------------------------- build

    void Build()
    {
        var suit = Mat(Style.Suit, 0.6f, 0.1f);
        var trim = Mat(Style.Trim, 0.65f, 0.25f);
        var accent = Mat(Style.Accent, 0.45f, 0.1f, 0.3f);
        var rubber = Mat(new Color(0.08f, 0.09f, 0.11f), 0.9f, 0f);
        var metal = Mat(new Color(0.48f, 0.5f, 0.54f), 0.35f, 0.8f);
        var visor = Mat(new Color(0.05f, 0.08f, 0.11f), 0.08f, 0.6f);
        visor.Emission = Style.VisorGlow; visor.EmissionEnergyMultiplier = 0.3f;
        _thrusterMat = Mat(Style.VisorGlow, 0.3f, 0.1f, 0.15f);

        // Torso: bone origin at the shoulder line, -Y down the spine to the pelvis.
        _torso = Node(_rig, "Torso");
        Box(_torso, "Chest", suit, new(0.40f, 0.30f, 0.24f), new(0f, -0.14f, 0f));
        Box(_torso, "Abdomen", suit, new(0.32f, 0.20f, 0.21f), new(0f, -0.36f, 0f));
        Box(_torso, "ChestPlate", trim, new(0.30f, 0.20f, 0.04f), new(0f, -0.10f, -0.13f));
        Box(_torso, "ChestStatus", accent, new(0.09f, 0.03f, 0.012f), new(-0.08f, -0.05f, -0.155f));
        Box(_torso, "AbdomenRibs", trim, new(0.24f, 0.03f, 0.02f), new(0f, -0.33f, -0.11f));
        Box(_torso, "Pack", trim, new(0.32f, 0.42f, 0.15f), new(0f, -0.18f, 0.20f));
        Box(_torso, "PackStripe", accent, new(0.04f, 0.32f, 0.01f), new(0f, -0.18f, 0.28f));
        Box(_torso, "Harness", rubber, new(0.05f, 0.34f, 0.02f), new(-0.10f, -0.17f, -0.125f));
        Box(_torso, "Harness2", rubber, new(0.05f, 0.34f, 0.02f), new(0.10f, -0.17f, -0.125f));
        var collar = Add(_torso, "Collar", new TorusMesh { InnerRadius = 0.085f, OuterRadius = 0.125f, Rings = 16, RingSegments = 8, Material = rubber }, new(0f, 0.02f, 0f));
        collar.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
        for (int side = -1; side <= 1; side += 2)
        {
            Add(_torso, $"Pauldron{side}", new SphereMesh { Radius = 0.085f, Height = 0.15f, Material = trim }, new(side * 0.20f, -0.01f, 0f));
            Box(_torso, $"PauldronStripe{side}", accent, new(0.015f, 0.08f, 0.12f), new(side * 0.285f, -0.02f, 0f));
            var nozzle = Add(_torso, $"PackNozzle{side}", new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.045f, Height = 0.07f, Material = _thrusterMat }, new(side * 0.10f, -0.42f, 0.21f));
            nozzle.Name = $"PackNozzle{side}";
        }

        // Pelvis
        _pelvis = Node(_rig, "Pelvis");
        Box(_pelvis, "Hips", suit, new(0.34f, 0.18f, 0.22f), new(0f, -0.04f, 0f));
        Box(_pelvis, "Belt", trim, new(0.37f, 0.06f, 0.25f), new(0f, 0.05f, 0f));
        Box(_pelvis, "Buckle", metal, new(0.07f, 0.045f, 0.02f), new(0f, 0.05f, -0.135f));
        for (int side = -1; side <= 1; side += 2)
            Box(_pelvis, $"Pouch{side}", trim, new(0.07f, 0.10f, 0.08f), new(side * 0.20f, -0.02f, 0.0f));

        // Head and helmet: in first person only its shadow shows (the camera sits inside it; the visor rim is drawn by the camera).
        _head = Node(_rig, "Head");
        _bareHead = Node(_head, "BareHead");
        var skin = Mat(new Color(0.70f, 0.54f, 0.42f), 0.7f, 0f);
        var face = Add(_bareHead, "Skull", new SphereMesh { Radius = 0.098f, Height = 0.23f, Material = skin }, new(0f, 0.12f, -0.01f));
        var hair = Add(_bareHead, "Hair", new SphereMesh { Radius = 0.103f, Height = 0.13f, IsHemisphere = true, Material = Mat(new Color(0.16f, 0.11f, 0.08f), 0.9f, 0f) }, new(0f, 0.15f, 0.005f));
        var neck = Add(_bareHead, "Neck", new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.06f, Height = 0.09f, Material = skin }, new(0f, 0.01f, 0.01f));
        _bareHead.Visible = false;
        _helmet = Node(_head, "Helmet");
        var helmet = Add(_helmet, "Helmet", new SphereMesh { Radius = 0.155f, Height = 0.31f, Material = suit }, new(0f, 0.14f, 0.01f));
        var visorMesh = Add(_helmet, "Visor", new SphereMesh { Radius = 0.13f, Height = 0.20f, Material = visor }, new(0f, 0.13f, -0.06f));
        visorMesh.Scale = new Vector3(1f, 0.8f, 0.85f);
        var ridge = Box(_helmet, "Ridge", trim, new(0.04f, 0.05f, 0.26f), new(0f, 0.28f, 0.02f));
        var lamp = Box(_helmet, "Lamp", accent, new(0.04f, 0.025f, 0.03f), new(0.12f, 0.20f, -0.08f));
        if (FirstPerson)
            foreach (var m in new[] { helmet, visorMesh, ridge, lamp, face, hair, neck }) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;

        // Arms
        (_upperArmL, _elbowL, _forearmL, _handL) = BuildArm(-1, suit, trim, rubber, accent);
        (_upperArmR, _elbowR, _forearmR, _handR) = BuildArm(1, suit, trim, rubber, accent);
        BuildFingers(_handL, _fingersL, -1, rubber, trim);
        // Back of the left forearm (palm side is local -X for the left arm): +Y out of the screen = local +X, -Z = toward the hand.
        WristMount = Node(_forearmL, "WristMount");
        WristMount.Transform = new Transform3D(new Basis(new Vector3(0f, 0f, 1f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f)),
                                               new Vector3(0.056f, -BodyMath.Forearm + 0.09f, 0f)); // on the device face
        VisorMount = Node(_head, "VisorMount");
        VisorMount.Position = EyeFromNeck + new Vector3(0f, 0f, -0.09f);
        BuildFingers(_handR, _fingersR, 1, rubber, trim);

        // Legs
        (_thighL, _kneeL, _shinL, _footL) = BuildLeg("L", suit, trim, rubber, accent);
        (_thighR, _kneeR, _shinR, _footR) = BuildLeg("R", suit, trim, rubber, accent);

        // Carried things
        _crate = Node(_rig, "CarriedCrate");
        Box(_crate, "Box", Mat(new Color(0.42f, 0.45f, 0.40f), 0.7f, 0.3f), new(0.40f, 0.30f, 0.34f), new(0f, 0f, 0f));
        Box(_crate, "Band", Mat(new Color(0.85f, 0.65f, 0.15f), 0.6f, 0.2f), new(0.41f, 0.05f, 0.35f), Vector3.Zero);
        _extinguisher = Node(_handR, "CarriedExtinguisher");
        var red = Mat(new Color(0.75f, 0.08f, 0.06f), 0.4f, 0.3f);
        Add(_extinguisher, "Bottle", new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.055f, Height = 0.40f, Material = red }, new(0.075f, -0.12f, 0f));
        Add(_extinguisher, "Valve", new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.03f, Height = 0.06f, Material = metal }, new(0.075f, 0.11f, 0f));
        Box(_extinguisher, "Horn", rubber, new(0.04f, 0.04f, 0.22f), new(0.075f, 0.13f, -0.12f));
    }

    (Node3D Upper, Node3D Elbow, Node3D Fore, Node3D Hand) BuildArm(int side, Material suit, Material trim, Material rubber, Material accent)
    {
        string s = side < 0 ? "L" : "R";
        var upper = Node(_rig, $"UpperArm{s}");
        Add(upper, "Sleeve", new CylinderMesh { TopRadius = 0.058f, BottomRadius = 0.05f, Height = BodyMath.UpperArm, Material = suit }, new(0f, -BodyMath.UpperArm / 2f, 0f));
        var elbowNode = Node(_rig, $"Elbow{s}");
        Add(elbowNode, "Joint", new SphereMesh { Radius = 0.052f, Height = 0.104f, Material = trim }, Vector3.Zero);
        var fore = Node(_rig, $"Forearm{s}");
        Add(fore, "Sleeve", new CylinderMesh { TopRadius = 0.049f, BottomRadius = 0.04f, Height = BodyMath.Forearm, Material = suit }, new(0f, -BodyMath.Forearm / 2f, 0f));
        Box(fore, "Gauntlet", trim, new(0.09f, 0.10f, 0.09f), new(0f, -BodyMath.Forearm + 0.07f, 0f));
        if (side < 0) Box(fore, "WristDevice", trim, new(0.014f, 0.105f, 0.075f), new(0.048f, -BodyMath.Forearm + 0.09f, 0f)); // carries the wrist display
        Add(fore, "Cuff", new TorusMesh { InnerRadius = 0.035f, OuterRadius = 0.05f, Rings = 12, RingSegments = 6, Material = rubber }, new(0f, -BodyMath.Forearm + 0.01f, 0f));
        var hand = Node(_rig, $"Hand{s}");
        Box(hand, "Palm", rubber, new(0.03f, 0.10f, 0.085f), new(0f, -0.05f, 0f));
        Box(hand, "Back", suit, new(0.016f, 0.075f, 0.08f), new(-side * 0.018f, -0.045f, 0f));
        return (upper, elbowNode, fore, hand);
    }

    /// <summary>Four two-segment fingers and a thumb; curling turns them toward the palm (side·X).</summary>
    void BuildFingers(Node3D hand, Node3D[] joints, int side, Material rubber, Material trim)
    {
        for (int f = 0; f < 4; f++)
        {
            float z = -0.03f + f * 0.021f;
            float len = f is 1 or 2 ? 0.05f : 0.042f;
            var k1 = Node(hand, $"Finger{f}a"); k1.Position = new Vector3(0f, -0.10f, z);
            Box(k1, "Seg", rubber, new(0.022f, len, 0.019f), new(0f, -len / 2f, 0f));
            var k2 = Node(k1, $"Finger{f}b"); k2.Position = new Vector3(0f, -len, 0f);
            Box(k2, "Seg", rubber, new(0.02f, len * 0.8f, 0.018f), new(0f, -len * 0.4f, 0f));
            joints[f * 2] = k1; joints[f * 2 + 1] = k2;
        }
        var t1 = Node(hand, "Thumb1"); t1.Position = new Vector3(side * 0.02f, -0.03f, -0.045f);
        Box(t1, "Seg", trim, new(0.022f, 0.045f, 0.022f), new(0f, -0.022f, 0f));
        var t2 = Node(t1, "Thumb2"); t2.Position = new Vector3(0f, -0.045f, 0f);
        Box(t2, "Seg", rubber, new(0.02f, 0.035f, 0.02f), new(0f, -0.017f, 0f));
        joints[8] = t1; joints[9] = t2;
    }

    (Node3D Thigh, Node3D Knee, Node3D Shin, Node3D Foot) BuildLeg(string s, Material suit, Material trim, Material rubber, Material accent)
    {
        var thigh = Node(_rig, $"Thigh{s}");
        Add(thigh, "Leg", new CylinderMesh { TopRadius = 0.085f, BottomRadius = 0.062f, Height = BodyMath.Thigh, Material = suit }, new(0f, -BodyMath.Thigh / 2f, 0f));
        Box(thigh, "Pocket", trim, new(0.03f, 0.12f, 0.09f), new(s == "L" ? -0.08f : 0.08f, -0.20f, 0f));
        var knee = Node(_rig, $"Knee{s}");
        Add(knee, "Joint", new SphereMesh { Radius = 0.064f, Height = 0.128f, Material = suit }, Vector3.Zero);
        Box(knee, "Pad", trim, new(0.11f, 0.12f, 0.05f), new(0f, -0.02f, -0.06f));
        var shin = Node(_rig, $"Shin{s}");
        Add(shin, "Leg", new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.048f, Height = BodyMath.Shin, Material = suit }, new(0f, -BodyMath.Shin / 2f, 0f));
        var foot = Node(_rig, $"Foot{s}");
        Box(foot, "Cuff", trim, new(0.12f, 0.12f, 0.13f), new(0f, 0.02f, 0.0f));
        Box(foot, "Upper", rubber, new(0.115f, 0.08f, 0.24f), new(0f, -0.035f, -0.05f));
        Box(foot, "Toe", trim, new(0.11f, 0.06f, 0.07f), new(0f, -0.05f, -0.15f));
        Box(foot, "Sole", rubber, new(0.12f, 0.025f, 0.29f), new(0f, -BodyMath.AnkleHeight + 0.0125f, -0.055f));
        Box(foot, "Strap", accent, new(0.12f, 0.015f, 0.03f), new(0f, -0.01f, -0.10f));
        return (thigh, knee, shin, foot);
    }

    static StandardMaterial3D Mat(Color color, float roughness, float metallic, float emission = 0f) => new()
    {
        AlbedoColor = color, Roughness = roughness, Metallic = metallic,
        EmissionEnabled = emission > 0f, Emission = color, EmissionEnergyMultiplier = emission,
    };

    static Node3D Node(Node3D parent, string name)
    {
        var n = new Node3D { Name = name };
        parent.AddChild(n);
        return n;
    }

    MeshInstance3D Box(Node3D parent, string name, Material material, Vector3 size, Vector3 position) =>
        Add(parent, name, new BoxMesh { Size = size, Material = material }, position);

    MeshInstance3D Add(Node3D parent, string name, Mesh mesh, Vector3 position)
    {
        var part = new MeshInstance3D { Name = name, Mesh = mesh, Position = position, Layers = _layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        parent.AddChild(part);
        return part;
    }
}
