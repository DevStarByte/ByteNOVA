using System;
using System.Collections.Generic;
using ByteNOVA.Simulation.Crew;
using Godot;
using V3 = System.Numerics.Vector3;

namespace ByteNOVA.Gameplay.Player;

/// <summary>
/// A whole articulated human in a spacesuit (TD-082), the one body used everywhere: the local player's first-person body,
/// co-op crew seen by others, and station NPCs. Spawnable on its own: <c>new SuitBody(suit, who)</c>, add it anywhere,
/// set its transform (feet on the floor, facing -Z), set the pose inputs, call <see cref="Animate"/> every frame.
/// Two layers (TD-088): the body (<see cref="CharacterProfile"/>: height, build, head, skin, hair) and the suit over it
/// (<see cref="SuitDefinition"/>), swapped with <see cref="Shape"/> and <see cref="Dress"/>.
/// Bones are a hand-built set of joint nodes solved each frame: two-bone IK for arms and legs (<see cref="BodyMath"/>),
/// a distance-driven gait so feet plant, and procedural poses for standing, crouching, seated and floating.
/// Plain materials (core first, art later).
/// </summary>
public sealed partial class SuitBody : Node3D, Characters.IHumanBody
{
    public enum Stance : byte { Stand, Crouch, Seated, Float, Lie }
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
        set { _helmetWanted = value; _helmet.Visible = value && Suit.Helmet; _bareHead.Visible = !_helmet.Visible; }
    }
    bool _helmetWanted = true;
    // ---------------------------------------------------------------- emotes (TD-094)
    EmoteDefinition? _emote;
    float _emoteT, _emoteW, _stopW, _eyeDrop, _headNod, _headYaw;
    bool _emoteStopping;

    /// <summary>The emote playing or blending out, if any.</summary>
    public EmoteDefinition? Emote => _emote;
    /// <summary>Seconds since the emote started.</summary>
    public float EmoteElapsed => _emoteT;
    /// <summary>Playing and not yet ending (a one-shot that has played out, or a stopped one blending out, is not).</summary>
    public bool EmotePlaying => _emote != null && !_emoteStopping && !EmoteRules.Finished(_emote, _emoteT);
    /// <summary>How far an emote lowers the eye right now, m (sitting down): the camera follows in first person.</summary>
    public float EmoteEyeDrop => _eyeDrop * HeightScale;
    /// <summary>Body-local point the emote refers to: where to point, the wall contact to lean on.</summary>
    public Vector3? EmoteTarget { get; set; }
    /// <summary>Body-local height to sit at (a seat edge's top); null sits on the floor.</summary>
    public float? EmoteSeatY { get; set; }

    /// <summary>Starts an emote, <paramref name="elapsed"/> s in (peers join one already playing in sync).</summary>
    public void PlayEmote(EmoteDefinition emote, float elapsed = 0f)
    {
        _emote = emote;
        _emoteT = MathF.Max(0f, elapsed);
        _emoteStopping = false;
    }

    /// <summary>Ends the emote, blending out from wherever it is.</summary>
    public void StopEmote()
    {
        if (_emote == null || _emoteStopping) return;
        _emoteStopping = true;
        _stopW = _emoteW;
    }

    /// <summary>How high the arms can lift above the shoulder line in this suit: hard armour and a big EVA rig limit it.</summary>
    float MaxHandRise => Suit.Build switch { "armored" => 0.16f, "heavy" => 0.22f, _ => 0.42f };

    /// <summary>Overall size: 1 = 1.80 m.</summary>
    public float HeightScale { get => _heightScale; set { _heightScale = value; _rig.Scale = Vector3.One * value; } }
    float _heightScale = 1f;

    /// <summary>The (smoothed) eye point for the current stance, body-local, before height scaling.</summary>
    public Vector3 Eye => EyeRig * HeightScale;
    /// <summary>The eye in the rig's own (1.80 m) frame; everything is posed in this frame, then scaled.</summary>
    Vector3 EyeRig => (Pose == Stance.Seated ? EyeSeated : EyeStand.Lerp(EyeCrouch, _crouch)) - Vector3.Up * _eyeDrop;
    /// <summary>A point given in the body's frame (world-sized, e.g. a grip or a panel) in the rig's 1.80 m frame.</summary>
    Vector3 ToRig(Vector3 bodyLocal) => bodyLocal / HeightScale;

    public readonly bool FirstPerson;
    /// <summary>The suit worn (the outer layer).</summary>
    public SuitDefinition Suit { get; private set; }
    /// <summary>Who is inside (the body layer).</summary>
    public CharacterProfile Who { get; private set; } = new();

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

    public SuitBody() : this(SuitLibrary.Get(SuitCatalog.StarterSuit)) { }

    public SuitBody(SuitDefinition suit, CharacterProfile? who = null, bool firstPerson = false, uint layers = 1)
    {
        Suit = suit;
        FirstPerson = firstPerson;
        _layers = layers;
        Name = "SuitBody";
        AddChild(_rig);
        _thrusterMat = Mat(new Color(0.25f, 0.7f, 0.95f), 0.3f, 0.1f, 0.15f);
        BuildBones();
        Shape(who ?? new CharacterProfile());
    }

    // ---------------------------------------------------------------- NPC body (TD-085's IHumanBody)

    /// <summary>A station person: the station coverall in their role's colour, their height, a face of their own.</summary>
    public static SuitBody ForNpc(Characters.BodyLook look)
    {
        var basis = SuitLibrary.Get(SuitCatalog.StationClothing);
        float[] Rgb(Color c) => new[] { c.R, c.G, c.B };
        var coverall = new SuitDefinition
        {
            Id = basis.Id, Name = basis.Name, MassKg = basis.MassKg, Helmet = false, VisorDisplay = false, WristDevice = false, Build = "none",
            SuitColor = Rgb(look.Clothing), TrimColor = Rgb(look.Clothing.Darkened(0.5f)), AccentColor = Rgb(look.Clothing.Lightened(0.4f)),
            VisorColor = basis.VisorColor, NpcOnly = true,
        };
        // Faces vary with the person (height and clothing are what the station passes): a stable mix, not random each spawn.
        int seed = (int)(look.HeightM * 1000f) * 31 + (int)(look.Clothing.R * 97f);
        var who = new CharacterProfile
        {
            HeightM = look.HeightM, Build = seed % 7 / 6f, HeadShape = seed % CharacterProfile.HeadShapes,
            SkinTone = seed / 3 % CharacterProfile.SkinTones, HairStyle = seed / 5 % CharacterProfile.HairStyles, HairColor = seed / 7 % CharacterProfile.HairColors,
        };
        return new SuitBody(coverall, who) { Name = "Body" };
    }

    Node3D Characters.IHumanBody.Root => this;

    void Characters.IHumanBody.PlayEmote(string id)
    {
        if (EmoteLibrary.Catalog.Find(id) is { } e) PlayEmote(e);
    }

    void Characters.IHumanBody.Animate(Vector3 localVelocity, Characters.BodyActivity activity, float dt)
    {
        Pose = activity switch { Characters.BodyActivity.Sit => Stance.Seated, Characters.BodyActivity.Sleep => Stance.Lie, _ => Stance.Stand };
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
        AdvanceEmote(dt);

        var j = Pose == Stance.Seated ? Seated() : Standing(localVelocity, speed);
        if (_emote != null && _emoteW > 0f && Pose != Stance.Lie) j = EmotePose(j, _emoteW);
        // Lying (asleep in a bunk): the standing pose at rest, laid on its back along +Z (head toward +Z), on a mattress 0.6 m up.
        _rig.Transform = Pose == Stance.Lie
            ? new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2f).Scaled(Vector3.One * HeightScale), new Vector3(0f, 0.6f, -0.85f * HeightScale))
            : new Transform3D(Basis.Identity.Scaled(Vector3.One * HeightScale), Vector3.Zero);
        Apply(j);
    }

    /// <summary>Joint positions in body-local space, plus palm directions and finger grip.</summary>
    struct Joints
    {
        public Vector3 Pelvis, Chest, ShoulderL, ShoulderR, HipL, HipR, HandL, HandR, AnkleL, AnkleR;
        public Vector3 ElbowPoleL, ElbowPoleR, KneePole;
        public float GripL, GripR, ToeL, ToeR;
        public float IndexOutR, ThumbOutR; // a pointing index finger, a thumb up (0..1)
    }

    Joints Standing(Vector3 velocity, float speed)
    {
        var eye = EyeRig;
        float lean = BodyMath.WaistLean(Pitch) * (1f - _float);
        // The head pitches on the neck, so looking down puts the eyes ahead of the chest; the waist bends a little more.
        var chest = NeckFor(eye, Pitch) + new Vector3(0f, -0.07f, 0.6f * lean + 0.04f * _crouch);
        // Standing, the knees are nearly straight (hip joint 0.955 m over the ankle's 0.09); walking drops the hips 5 cm so
        // the stride's planted feet stay within the legs' reach (BodyMath tests this).
        var pelvis = new Vector3(0f, Mathf.Lerp(StandingPelvisY, 0.50f, _crouch), lean + 0.10f * _crouch);

        // Gait: feet planted for the stance part of the cycle (they slide back exactly as the body moves on).
        var dir = speed > 0.05f ? new Vector3(velocity.X, 0f, velocity.Z) / speed : Vector3.Forward;
        float stride = BodyMath.StrideLength(speed), stance = BodyMath.StanceFraction(stride);
        float lift = 0.10f + 0.06f * Mathf.Clamp(speed / 5f, 0f, 1f);
        var (alongL, liftL) = BodyMath.Foot(_gait.Phase, stride, stance, lift);
        var (alongR, liftR) = BodyMath.Foot(_gait.Phase + 0.5f, stride, stance, lift);
        float b = _gait.Blend * (1f - _float);
        pelvis.Y -= b * (WalkingPelvisDrop + 0.03f * (0.5f + 0.5f * MathF.Cos(_gait.Phase * Mathf.Tau * 2f))); // lowest at double support
        float restZ = -0.04f * _crouch;
        var ankleL = new Vector3(-0.12f - 0.04f * _crouch, BodyMath.AnkleHeight, restZ) + dir * (alongL * b) + Vector3.Up * (liftL * b);
        var ankleR = new Vector3(0.12f + 0.04f * _crouch, BodyMath.AnkleHeight, restZ) + dir * (alongR * b) + Vector3.Up * (liftR * b);

        // Arms swing with the opposite leg.
        var shoulderL = chest + new Vector3(-0.20f * _width, 0f, 0f);
        var shoulderR = chest + new Vector3(0.20f * _width, 0f, 0f);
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
            HipL = pelvis + new Vector3(-0.10f * _width, -0.06f, 0f), HipR = pelvis + new Vector3(0.10f * _width, -0.06f, 0f),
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
            ShoulderL = chest + new Vector3(-0.20f * _width, 0f, 0f), ShoulderR = chest + new Vector3(0.20f * _width, 0f, 0f),
            HipL = pelvis + new Vector3(-0.10f * _width, -0.06f, 0f), HipR = pelvis + new Vector3(0.10f * _width, -0.06f, 0f),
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
            j.HandL = j.HandL.Lerp(EyeRig + new Vector3(0.04f, -0.14f, -0.31f), lift); // ~25° below the eye line, readable without looking down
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
        _head.Transform = new Transform3D(Basis.FromEuler(new Vector3(Pitch + _headNod, _headYaw, 0f)), NeckFor(EyeRig, Pitch));

        // Raising the wrist twists the left forearm so the display on its back turns to face the eyes.
        Arm(j.ShoulderL, j.HandL, j.ElbowPoleL, j.GripL, -1f, EyeRig, _wrist * _wrist * (3f - 2f * _wrist), _upperArmL, _elbowL, _forearmL, _handL, _fingersL, 0f, 0f);
        Arm(j.ShoulderR, j.HandR, j.ElbowPoleR, j.GripR, 1f, EyeRig, 0f, _upperArmR, _elbowR, _forearmR, _handR, _fingersR, j.IndexOutR, j.ThumbOutR);
        Leg(j.HipL, j.AnkleL, j.KneePole, j.ToeL, _thighL, _kneeL, _shinL, _footL);
        Leg(j.HipR, j.AnkleR, j.KneePole, j.ToeR, _thighR, _kneeR, _shinR, _footR);

        _crate.Visible = Carry == CarryKind.Crate;
        _crate.Position = (_handL.Position + _handR.Position) * 0.5f;
        _extinguisher.Visible = Carry == CarryKind.Extinguisher;
        _thrusterMat.EmissionEnergyMultiplier = Thrusting ? 3f : 0.15f;
    }

    static void Arm(Vector3 shoulder, Vector3 hand, Vector3 pole, float grip, float side, Vector3 faceToward, float face,
                    Node3D upper, Node3D elbowNode, Node3D fore, Node3D handNode, Node3D[] fingers, float indexOut, float thumbOut)
    {
        var wrist = ToGodot(BodyMath.Reachable(ToNum(shoulder), ToNum(hand), BodyMath.UpperArm, BodyMath.Forearm));
        var elbow = ToGodot(BodyMath.SolveJoint(ToNum(shoulder), ToNum(wrist), BodyMath.UpperArm, BodyMath.Forearm, ToNum(pole)));
        upper.Transform = new Transform3D(Bone(shoulder, elbow, Vector3.Back), shoulder);
        elbowNode.Position = elbow;
        // The forearm's back (local +X, where the wrist device sits) turns toward faceToward by `face`: with local
        // y = elbow - wrist, choosing +Z = d × y makes +X = y × z point along d (the eye direction) square to the arm.
        var twist = Vector3.Forward;
        if (face > 0f)
        {
            var toEye = d(faceToward - wrist).Cross((elbow - wrist).Normalized());
            if (toEye.LengthSquared() > 1e-6f) twist = Vector3.Forward.Lerp(toEye.Normalized(), face).Normalized();
            static Vector3 d(Vector3 v) => v.Normalized();
        }
        var foreBasis = Bone(elbow, wrist, twist);
        fore.Transform = new Transform3D(foreBasis, elbow);
        // The hand continues the forearm: fingers down local -Y, index toward local -Z, palm facing side·X (the midline).
        handNode.Transform = new Transform3D(foreBasis, wrist);
        float curl = Mathf.Lerp(0.15f, 1.35f, grip);
        for (int i = 0; i < 8; i++)
            fingers[i].Rotation = new Vector3(0f, 0f, side * curl * (i % 2 == 0 ? 0.8f : 1.1f) * (i < 2 ? 1f - indexOut : 1f)); // 0,1: the index
        fingers[8].Rotation = new Vector3((-0.5f - curl * 0.3f) * (1f - thumbOut) - 1.2f * thumbOut, 0f, side * curl * 0.4f * (1f - thumbOut));
        fingers[9].Rotation = new Vector3(0f, 0f, side * curl * 0.6f * (1f - thumbOut));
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

    public const float StandingPelvisY = 1.015f, WalkingPelvisDrop = 0.05f;

    /// <summary>The eye point in the head's frame (the head pivots at the top of the neck).</summary>
    static readonly Vector3 EyeFromNeck = new(0f, 0.13f, -0.10f);

    /// <summary>Top of the neck for an eye point and head pitch: the eye is where the camera is, the neck follows.</summary>
    static Vector3 NeckFor(Vector3 eye, float pitch) => eye - Basis.FromEuler(new Vector3(pitch, 0f, 0f)) * EyeFromNeck;

    // ---------------------------------------------------------------- emote motions (TD-094)

    void AdvanceEmote(float dt)
    {
        if (_emote is not { } e) { _emoteW = _eyeDrop = _headNod = _headYaw = 0f; return; }
        _emoteT += dt;
        if (_emoteStopping) _emoteW = _stopW = MathF.Max(0f, _stopW - dt / e.BlendS);
        else _emoteW = EmoteRules.Weight(e, _emoteT);
        if ((_emoteStopping && _emoteW <= 0f) || EmoteRules.Finished(e, _emoteT)) { _emote = null; _emoteW = _eyeDrop = _headNod = _headYaw = 0f; return; }
        // Sitting lowers the whole body: the eye drops by as much as the hips do (the camera follows in first person).
        _eyeDrop = e.Motion == "sit" ? _emoteW * (StandingPelvisY - SitPelvisY) : 0f;
        _headNod = e.Motion == "nod" ? -0.24f * MathF.Max(0f, MathF.Sin(_emoteT * 7f)) * _emoteW : 0f;
        _headYaw = e.Motion == "head_shake" ? 0.38f * MathF.Sin(_emoteT * 8f) * _emoteW : 0f;
    }

    /// <summary>Hips on the floor (0.20 m) or on a seat edge.</summary>
    float SitPelvisY => EmoteSeatY is { } y ? Math.Clamp(ToRig(new Vector3(0f, y, 0f)).Y + 0.10f, 0.20f, 0.75f) : 0.20f;

    /// <summary>
    /// Blends the emote's targets over the base pose by <paramref name="w"/>. Positions are in the rig's 1.80 m frame, relative
    /// to the chest and shoulders, so they follow crouching, height and walking; hands can't rise above what the suit allows.
    /// </summary>
    Joints EmotePose(Joints j, float w)
    {
        var e = _emote!;
        float t = _emoteT;
        var c = j.Chest;
        float top = c.Y + MaxHandRise;
        Vector3 Cap(Vector3 v) => v with { Y = MathF.Min(v.Y, top) };
        void HandR(Vector3 at, Vector3 pole, float grip) { j.HandR = j.HandR.Lerp(Cap(at), w); j.ElbowPoleR = j.ElbowPoleR.Lerp(pole, w); j.GripR = Mathf.Lerp(j.GripR, grip, w); }
        void HandL(Vector3 at, Vector3 pole, float grip) { j.HandL = j.HandL.Lerp(Cap(at), w); j.ElbowPoleL = j.ElbowPoleL.Lerp(pole, w); j.GripL = Mathf.Lerp(j.GripL, grip, w); }
        var target = EmoteTarget is { } p ? ToRig(p) : c + new Vector3(0f, 0f, -3f);
        switch (e.Motion)
        {
            case "wave":
                HandR(c + new Vector3(0.26f + 0.07f * MathF.Sin(t * 9f), 0.30f, -0.34f), new Vector3(1f, -0.5f, 0.4f), 0.05f); // forward enough to see at the edge of your view
                break;
            case "point":
                var dir = (target - j.ShoulderR).Normalized();
                HandR(j.ShoulderR + dir * 0.56f, new Vector3(1f, -1f, 0.3f), 1f);
                j.IndexOutR = w;
                break;
            case "salute":
                HandR(EyeRig + new Vector3(0.14f, 0.04f, -0.07f), new Vector3(1f, 0f, 0.2f), 0f);
                break;
            case "thumbs_up":
                HandR(c + new Vector3(0.16f, -0.12f, -0.40f), new Vector3(1f, -1f, 0.2f), 1f);
                j.ThumbOutR = w;
                break;
            case "shrug":
                j.ShoulderL += new Vector3(0f, 0.05f * w, 0f);
                j.ShoulderR += new Vector3(0f, 0.05f * w, 0f);
                HandL(j.ShoulderL + new Vector3(-0.22f, -0.38f, -0.22f), new Vector3(-1f, -0.6f, 0.2f), 0.05f);
                HandR(j.ShoulderR + new Vector3(0.22f, -0.38f, -0.22f), new Vector3(1f, -0.6f, 0.2f), 0.05f);
                break;
            case "beckon":
                HandR(c + new Vector3(0.14f, -0.12f, -0.42f), new Vector3(1f, -1f, 0.2f), 0.3f + 0.5f * (0.5f + 0.5f * MathF.Sin(t * 8f)));
                break;
            case "clap":
                float gap = 0.025f + 0.06f * MathF.Abs(MathF.Sin(t * 6.5f));
                HandL(c + new Vector3(-gap, -0.16f, -0.36f), new Vector3(-1f, -1f, 0.3f), 0.05f);
                HandR(c + new Vector3(gap, -0.16f, -0.36f), new Vector3(1f, -1f, 0.3f), 0.05f);
                break;
            case "cross_arms":
                HandL(c + new Vector3(0.13f, -0.20f, -0.15f), new Vector3(-1f, -1f, 0f), 0.6f);
                HandR(c + new Vector3(-0.13f, -0.16f, -0.17f), new Vector3(1f, -1f, 0f), 0.6f);
                break;
            case "sit":
            {
                bool edge = EmoteSeatY != null;
                var pelvis = new Vector3(0f, SitPelvisY, 0.05f);
                j.Pelvis = j.Pelvis.Lerp(pelvis, w);
                j.HipL = j.Pelvis + new Vector3(-0.10f * _width, -0.06f, 0f);
                j.HipR = j.Pelvis + new Vector3(0.10f * _width, -0.06f, 0f);
                float footZ = edge ? -0.32f : -0.46f;
                j.AnkleL = j.AnkleL.Lerp(new Vector3(-0.15f, BodyMath.AnkleHeight, footZ), w);
                j.AnkleR = j.AnkleR.Lerp(new Vector3(0.15f, BodyMath.AnkleHeight, footZ), w);
                j.KneePole = j.KneePole.Lerp(new Vector3(0f, 1f, -1f), w);
                var knee = pelvis.Y + (edge ? 0.06f : 0.32f);
                HandL(new Vector3(-0.17f, knee, footZ + 0.14f), new Vector3(-1f, -0.3f, 0.6f), 0.4f);
                HandR(new Vector3(0.17f, knee, footZ + 0.14f), new Vector3(1f, -0.3f, 0.6f), 0.4f);
                break;
            }
            case "lean":
            {
                float side = target.X >= 0f ? 1f : -1f;
                var wall = target with { Y = Math.Clamp(target.Y, c.Y - 0.35f, c.Y) };
                if (side > 0f) HandR(wall, new Vector3(1f, -1f, 0.5f), 0.1f);
                else HandL(wall, new Vector3(-1f, -1f, 0.5f), 0.1f);
                j.Pelvis += new Vector3(-side * 0.06f * w, 0f, 0f); // hips out, away from the wall
                j.HipL = j.Pelvis + new Vector3(-0.10f * _width, -0.06f, 0f);
                j.HipR = j.Pelvis + new Vector3(0.10f * _width, -0.06f, 0f);
                j.AnkleL = j.AnkleL.Lerp(new Vector3(0.05f, BodyMath.AnkleHeight, -0.10f), w); // ankles crossed
                j.AnkleR = j.AnkleR.Lerp(new Vector3(0.02f, BodyMath.AnkleHeight, 0.05f), w);
                break;
            }
        }
        return j;
    }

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
    // Bones (joint nodes, mounts, carried props) are built once. Two layers hang on them and are rebuilt on change:
    // the body (head shape, skin, hair; bare hands under clothing) and the suit (everything worn, from its data).

    /// <summary>Skin tones and hair colours by <see cref="CharacterProfile.SkinTone"/> / <see cref="CharacterProfile.HairColor"/>.</summary>
    public static readonly Color[] SkinPalette =
    {
        new(0.96f, 0.84f, 0.74f), new(0.91f, 0.74f, 0.60f), new(0.82f, 0.64f, 0.50f), new(0.70f, 0.54f, 0.42f),
        new(0.60f, 0.43f, 0.31f), new(0.48f, 0.33f, 0.23f), new(0.37f, 0.25f, 0.17f), new(0.26f, 0.18f, 0.13f),
    };
    public static readonly Color[] HairPalette =
    {
        new(0.06f, 0.05f, 0.05f), new(0.20f, 0.13f, 0.08f), new(0.38f, 0.24f, 0.13f), new(0.62f, 0.42f, 0.22f),
        new(0.85f, 0.70f, 0.42f), new(0.55f, 0.20f, 0.10f), new(0.60f, 0.60f, 0.60f), new(0.92f, 0.92f, 0.90f),
    };
    static readonly Vector3[] HeadScale = { new(1f, 1f, 1f), new(0.93f, 1.12f, 0.98f), new(1.10f, 0.95f, 1.04f), new(0.96f, 1.04f, 0.94f) };

    readonly List<Node> _layerParts = new();
    List<Node>? _collect;
    float _width = 1f, _thick = 1f; // frame width and limb girth from the build

    void BuildBones()
    {
        _torso = Node(_rig, "Torso");
        _pelvis = Node(_rig, "Pelvis");
        _head = Node(_rig, "Head");
        (_upperArmL, _elbowL, _forearmL, _handL) = (Node(_rig, "UpperArmL"), Node(_rig, "ElbowL"), Node(_rig, "ForearmL"), Node(_rig, "HandL"));
        (_upperArmR, _elbowR, _forearmR, _handR) = (Node(_rig, "UpperArmR"), Node(_rig, "ElbowR"), Node(_rig, "ForearmR"), Node(_rig, "HandR"));
        (_thighL, _kneeL, _shinL, _footL) = (Node(_rig, "ThighL"), Node(_rig, "KneeL"), Node(_rig, "ShinL"), Node(_rig, "FootL"));
        (_thighR, _kneeR, _shinR, _footR) = (Node(_rig, "ThighR"), Node(_rig, "KneeR"), Node(_rig, "ShinR"), Node(_rig, "FootR"));
        // Back of the left forearm (palm side is local -X for the left arm): +Y out of the screen = local +X, -Z = toward the hand.
        WristMount = Node(_forearmL, "WristMount");
        WristMount.Transform = new Transform3D(new Basis(new Vector3(0f, 0f, 1f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f)),
                                               new Vector3(0.056f, -BodyMath.Forearm + 0.09f, 0f)); // on the device face
        VisorMount = Node(_head, "VisorMount");
        VisorMount.Position = EyeFromNeck + new Vector3(0f, 0f, -0.09f);

        var metal = Mat(new Color(0.48f, 0.5f, 0.54f), 0.35f, 0.8f);
        var rubber = Mat(new Color(0.08f, 0.09f, 0.11f), 0.9f, 0f);
        _crate = Node(_rig, "CarriedCrate");
        Box(_crate, "Box", Mat(new Color(0.42f, 0.45f, 0.40f), 0.7f, 0.3f), new(0.40f, 0.30f, 0.34f), new(0f, 0f, 0f));
        Box(_crate, "Band", Mat(new Color(0.85f, 0.65f, 0.15f), 0.6f, 0.2f), new(0.41f, 0.05f, 0.35f), Vector3.Zero);
        _extinguisher = Node(_handR, "CarriedExtinguisher");
        var red = Mat(new Color(0.75f, 0.08f, 0.06f), 0.4f, 0.3f);
        Add(_extinguisher, "Bottle", new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.055f, Height = 0.40f, Material = red }, new(0.075f, -0.12f, 0f));
        Add(_extinguisher, "Valve", new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.03f, Height = 0.06f, Material = metal }, new(0.075f, 0.11f, 0f));
        Box(_extinguisher, "Horn", rubber, new(0.04f, 0.04f, 0.22f), new(0.075f, 0.13f, -0.12f));
    }

    /// <summary>Puts on another suit (the body stays).</summary>
    public void Dress(SuitDefinition suit)
    {
        Suit = suit;
        RebuildLayers();
    }

    /// <summary>Changes who is inside: height, build, head, skin, hair.</summary>
    public void Shape(CharacterProfile who)
    {
        Who = who.Sanitized();
        HeightScale = Who.HeightM / 1.80f;
        RebuildLayers();
    }

    void RebuildLayers()
    {
        foreach (var n in _layerParts)
            if (IsInstanceValid(n)) { n.GetParent()?.RemoveChild(n); n.Free(); } // parents come first and take their children with them
        _layerParts.Clear();
        _collect = _layerParts;
        _width = 0.92f + 0.2f * Who.Build;
        _thick = 0.90f + 0.25f * Who.Build;
        BuildBodyLayer();
        BuildSuitLayer();
        _collect = null;
        Helmet = _helmetWanted;
    }

    void BuildBodyLayer()
    {
        var skin = Mat(SkinPalette[Who.SkinTone], 0.7f, 0f);
        var hairMat = Mat(HairPalette[Who.HairColor], 0.9f, 0f);
        _bareHead = Node(_head, "BareHead");
        var scale = HeadScale[Who.HeadShape];
        var parts = new List<MeshInstance3D>
        {
            Add(_bareHead, "Skull", new SphereMesh { Radius = 0.098f, Height = 0.23f, Material = skin }, new(0f, 0.12f, -0.01f)),
            Add(_bareHead, "Neck", new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.06f, Height = 0.09f, Material = skin }, new(0f, 0.01f, 0.01f)),
            Add(_bareHead, "Nose", new BoxMesh { Size = new Vector3(0.022f, 0.04f, 0.03f), Material = skin }, new(0f, 0.115f, -0.105f)),
        };
        parts[0].Scale = scale;
        if (Who.HeadShape == 3) parts.Add(Box(_bareHead, "Jaw", skin, new(0.12f, 0.05f, 0.10f), new(0f, 0.05f, -0.03f)));
        if (Who.HairStyle > 0)
        {
            float r = Who.HairStyle == 1 ? 0.100f : 0.106f;
            var cap = Add(_bareHead, "Hair", new SphereMesh { Radius = r, Height = r * 1.3f, IsHemisphere = true, Material = hairMat }, new(0f, 0.145f, 0.005f));
            cap.Scale = scale;
            parts.Add(cap);
            if (Who.HairStyle == 3) parts.Add(Add(_bareHead, "Bun", new SphereMesh { Radius = 0.04f, Height = 0.08f, Material = hairMat }, new(0f, 0.15f, 0.11f)));
            if (Who.HairStyle == 4) parts.Add(Box(_bareHead, "Long", hairMat, new(0.17f, 0.20f, 0.05f), new(0f, 0.06f, 0.08f)));
        }
        if (FirstPerson) foreach (var m in parts) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
    }

    void BuildSuitLayer()
    {
        var def = Suit;
        Color C(float[] c) => new(c[0], c[1], c[2]);
        bool clothing = def.Build == "none", heavy = def.Build == "heavy", armored = def.Build == "armored";
        var suit = Mat(C(def.SuitColor), clothing ? 0.85f : 0.6f, 0.1f);
        var trim = Mat(C(def.TrimColor), 0.65f, 0.25f);
        var accent = Mat(C(def.AccentColor), 0.45f, 0.1f, 0.3f);
        var rubber = Mat(new Color(0.08f, 0.09f, 0.11f), 0.9f, 0f);
        var metal = Mat(new Color(0.48f, 0.5f, 0.54f), 0.35f, 0.8f);
        var glove = clothing ? Mat(SkinPalette[Who.SkinTone], 0.7f, 0f) : rubber;
        float w = _width, t = _thick * (heavy ? 1.18f : armored ? 1.08f : clothing ? 0.92f : 1f);
        float chestD = heavy ? 0.28f : clothing ? 0.21f : 0.24f;

        // Torso: bone origin at the shoulder line, -Y down the spine to the pelvis.
        Box(_torso, "Chest", suit, new(0.40f * w * (heavy ? 1.08f : 1f), 0.30f, chestD * w), new(0f, -0.14f, 0f));
        Box(_torso, "Abdomen", suit, new(0.32f * w, 0.20f, (chestD - 0.03f) * w), new(0f, -0.36f, 0f));
        if (clothing)
        {
            Box(_torso, "Collar", trim, new(0.16f, 0.04f, 0.12f), new(0f, 0.0f, -0.02f));
            Box(_torso, "Zip", accent, new(0.015f, 0.42f, 0.01f), new(0f, -0.22f, -chestD * w / 2f - 0.003f));
            Box(_torso, "Pocket", trim, new(0.09f, 0.08f, 0.012f), new(-0.10f * w, -0.12f, -chestD * w / 2f - 0.004f));
        }
        else
        {
            Box(_torso, "ChestPlate", armored ? trim : trim, new(0.30f * w, armored ? 0.30f : 0.20f, armored ? 0.07f : 0.04f), new(0f, armored ? -0.15f : -0.10f, -chestD * w / 2f - (armored ? 0.02f : 0f)));
            Box(_torso, "ChestStatus", accent, new(0.09f, 0.03f, 0.012f), new(-0.08f, -0.05f, -chestD * w / 2f - (armored ? 0.06f : 0.035f)));
            Box(_torso, "Harness", rubber, new(0.05f, 0.34f, 0.02f), new(-0.10f * w, -0.17f, -chestD * w / 2f - 0.005f));
            Box(_torso, "Harness2", rubber, new(0.05f, 0.34f, 0.02f), new(0.10f * w, -0.17f, -chestD * w / 2f - 0.005f));
            var collar = Add(_torso, "Collar", new TorusMesh { InnerRadius = 0.085f, OuterRadius = heavy ? 0.14f : 0.125f, Rings = 16, RingSegments = 8, Material = heavy ? metal : rubber }, new(0f, 0.02f, 0f));
            collar.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            // Pack: a cold-gas thruster pack and life support on the back; bigger for long EVA.
            var pack = heavy ? new Vector3(0.40f, 0.52f, 0.22f) : armored ? new Vector3(0.32f, 0.40f, 0.15f) : new Vector3(0.32f, 0.42f, 0.15f);
            float packZ = chestD * w / 2f + pack.Z / 2f + 0.01f;
            Box(_torso, "Pack", trim, pack, new(0f, -0.18f, packZ));
            Box(_torso, "PackStripe", accent, new(0.04f, pack.Y * 0.75f, 0.01f), new(0f, -0.18f, packZ + pack.Z / 2f + 0.005f));
            if (heavy)
                for (int side = -1; side <= 1; side += 2)
                    Add(_torso, $"Tank{side}", new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.06f, Height = 0.46f, Material = metal }, new(side * 0.23f, -0.18f, packZ));
            if (def.PackThrustN > 0f)
                for (int side = -1; side <= 1; side += 2)
                    Add(_torso, $"PackNozzle{side}", new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.045f, Height = 0.07f, Material = _thrusterMat }, new(side * 0.10f, -0.18f - pack.Y / 2f - 0.03f, packZ));
            _thrusterMat.AlbedoColor = _thrusterMat.Emission = C(def.VisorColor);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            if (armored) Box(_torso, $"Pauldron{side}", trim, new(0.16f, 0.07f, 0.20f), new(side * 0.22f * w, 0.02f, 0f));
            else if (!clothing) Add(_torso, $"Pauldron{side}", new SphereMesh { Radius = 0.085f * t, Height = 0.15f * t, Material = trim }, new(side * 0.20f * w, -0.01f, 0f));
            else Add(_torso, $"Shoulder{side}", new SphereMesh { Radius = 0.065f * t, Height = 0.12f * t, Material = suit }, new(side * 0.20f * w, -0.01f, 0f));
            if (!clothing) Box(_torso, $"PauldronStripe{side}", accent, new(0.015f, 0.08f, 0.12f), new(side * (armored ? 0.30f : 0.285f) * w, -0.02f, 0f));
        }

        // Pelvis
        Box(_pelvis, "Hips", suit, new(0.34f * w, 0.18f, 0.22f * w), new(0f, -0.04f, 0f));
        Box(_pelvis, "Belt", trim, new(0.37f * w, clothing ? 0.04f : 0.06f, 0.25f * w), new(0f, 0.05f, 0f));
        Box(_pelvis, "Buckle", metal, new(0.07f, 0.045f, 0.02f), new(0f, 0.05f, -0.125f * w - 0.01f));
        if (!clothing)
            for (int side = -1; side <= 1; side += 2)
                Box(_pelvis, $"Pouch{side}", trim, new(0.07f, 0.10f, 0.08f), new(side * 0.20f * w, -0.02f, 0.0f));

        // Helmet: in first person only its shadow shows (the camera sits inside it; the visor rim is drawn by the camera).
        _helmet = Node(_head, "Helmet");
        if (def.Helmet)
        {
            // Dark glass with a faint tint of its display; a bright glowing visor read as "a circle, no helmet" in a dark cabin.
            var visorMat = Mat(new Color(0.04f, 0.06f, 0.08f), 0.05f, 0.7f);
            visorMat.EmissionEnabled = true; visorMat.Emission = C(def.VisorColor); visorMat.EmissionEnergyMultiplier = 0.06f;
            // The shell keeps a touch of self-light so the helmet's outline reads in a dim cabin, like the suit's own colours.
            var shellMat = (StandardMaterial3D)(armored ? trim : suit).Duplicate();
            shellMat.EmissionEnabled = true; shellMat.Emission = shellMat.AlbedoColor; shellMat.EmissionEnergyMultiplier = 0.12f;
            float hr = heavy ? 0.17f : 0.155f;
            var parts = new List<MeshInstance3D>
            {
                Add(_helmet, "Shell", new SphereMesh { Radius = hr, Height = hr * 2f, Material = shellMat }, new(0f, 0.14f, 0.01f)),
                Add(_helmet, "Visor", new SphereMesh { Radius = hr - 0.025f, Height = 0.20f, Material = visorMat }, new(0f, 0.13f, -0.06f)),
                Box(_helmet, "Ridge", trim, new(0.04f, 0.05f, hr * 1.7f), new(0f, 0.14f + hr - 0.01f, 0.02f)),
                Box(_helmet, "Lamp", accent, new(0.04f, 0.025f, 0.03f), new(hr * 0.78f, 0.20f, -0.08f)),
            };
            parts[1].Scale = new Vector3(1.04f, armored ? 0.5f : 0.68f, 0.9f); // a face band set into the shell; an armoured helmet has a slit
            if (armored) parts.Add(Box(_helmet, "Brow", trim, new(0.26f, 0.04f, 0.06f), new(0f, 0.21f, -0.12f)));
            if (FirstPerson) foreach (var m in parts) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        }

        // Arms
        for (int side = -1; side <= 1; side += 2)
        {
            var (upper, elbow, fore, hand, fingers) = side < 0 ? (_upperArmL, _elbowL, _forearmL, _handL, _fingersL) : (_upperArmR, _elbowR, _forearmR, _handR, _fingersR);
            Add(upper, "Sleeve", new CylinderMesh { TopRadius = 0.058f * t, BottomRadius = 0.05f * t, Height = BodyMath.UpperArm, Material = suit }, new(0f, -BodyMath.UpperArm / 2f, 0f));
            Add(elbow, "Joint", new SphereMesh { Radius = 0.052f * t, Height = 0.104f * t, Material = clothing ? suit : trim }, Vector3.Zero);
            Add(fore, "Sleeve", new CylinderMesh { TopRadius = 0.049f * t, BottomRadius = 0.04f * t, Height = BodyMath.Forearm, Material = suit }, new(0f, -BodyMath.Forearm / 2f, 0f));
            if (!clothing)
            {
                Box(fore, "Gauntlet", trim, new(0.09f * t, 0.10f, 0.09f * t), new(0f, -BodyMath.Forearm + 0.07f, 0f));
                Add(fore, "Cuff", new TorusMesh { InnerRadius = 0.035f, OuterRadius = 0.05f, Rings = 12, RingSegments = 6, Material = rubber }, new(0f, -BodyMath.Forearm + 0.01f, 0f));
            }
            if (armored) Box(fore, "Guard", trim, new(0.10f * t, 0.16f, 0.06f), new(-side * 0.0f, -BodyMath.Forearm * 0.45f, -0.03f));
            if (side < 0 && def.WristDevice) Box(fore, "WristDevice", trim, new(0.014f, 0.08f, 0.10f), new(0.048f, -BodyMath.Forearm + 0.09f, 0f)); // carries the 0.09 × 0.06 m wrist display
            Box(hand, "Palm", glove, new(0.03f, 0.10f, 0.085f), new(0f, -0.05f, 0f));
            Box(hand, "Back", clothing ? glove : suit, new(0.016f, 0.075f, 0.08f), new(-side * 0.018f, -0.045f, 0f));
            BuildFingers(hand, fingers, side, glove, clothing ? glove : trim);
        }

        // Legs
        for (int side = -1; side <= 1; side += 2)
        {
            var (thigh, knee, shin, foot) = side < 0 ? (_thighL, _kneeL, _shinL, _footL) : (_thighR, _kneeR, _shinR, _footR);
            Add(thigh, "Leg", new CylinderMesh { TopRadius = 0.085f * t, BottomRadius = 0.062f * t, Height = BodyMath.Thigh, Material = suit }, new(0f, -BodyMath.Thigh / 2f, 0f));
            Box(thigh, "Pocket", trim, new(0.03f, 0.12f, 0.09f), new(side * 0.08f * t, -0.20f, 0f));
            if (armored) Box(thigh, "ThighPlate", trim, new(0.12f * t, 0.22f, 0.05f), new(0f, -0.22f, -0.07f * t));
            Add(knee, "Joint", new SphereMesh { Radius = 0.064f * t, Height = 0.128f * t, Material = suit }, Vector3.Zero);
            if (!clothing) Box(knee, "Pad", trim, new(0.11f * t, 0.12f, 0.05f), new(0f, -0.02f, -0.06f * t));
            Add(shin, "Leg", new CylinderMesh { TopRadius = 0.06f * t, BottomRadius = 0.048f * t, Height = BodyMath.Shin, Material = suit }, new(0f, -BodyMath.Shin / 2f, 0f));
            if (armored) Box(shin, "ShinGuard", trim, new(0.10f * t, 0.26f, 0.05f), new(0f, -0.20f, -0.055f * t));
            if (clothing)
            {
                // Work shoes rather than suit boots.
                Box(foot, "Shoe", rubber, new(0.10f, 0.07f, 0.25f), new(0f, -0.05f, -0.05f));
                Box(foot, "Sole", trim, new(0.105f, 0.02f, 0.26f), new(0f, -BodyMath.AnkleHeight + 0.01f, -0.05f));
            }
            else
            {
                float b = heavy ? 1.12f : 1f;
                Box(foot, "Cuff", trim, new(0.12f * b, 0.12f, 0.13f * b), new(0f, 0.02f, 0.0f));
                Box(foot, "Upper", rubber, new(0.115f * b, 0.08f, 0.24f * b), new(0f, -0.035f, -0.05f));
                Box(foot, "Toe", trim, new(0.11f * b, 0.06f, 0.07f), new(0f, -0.05f, -0.15f * b));
                Box(foot, "Sole", rubber, new(0.12f * b, 0.025f, 0.29f * b), new(0f, -BodyMath.AnkleHeight + 0.0125f, -0.055f));
                Box(foot, "Strap", accent, new(0.12f * b, 0.015f, 0.03f), new(0f, -0.01f, -0.10f));
            }
        }
    }

    /// <summary>Four two-segment fingers and a thumb; curling turns them toward the palm (side·X).</summary>
    void BuildFingers(Node3D hand, Node3D[] joints, int side, Material skin, Material thumb)
    {
        for (int f = 0; f < 4; f++)
        {
            float z = -0.03f + f * 0.021f;
            float len = f is 1 or 2 ? 0.05f : 0.042f;
            var k1 = Node(hand, $"Finger{f}a"); k1.Position = new Vector3(0f, -0.10f, z);
            Box(k1, "Seg", skin, new(0.022f, len, 0.019f), new(0f, -len / 2f, 0f));
            var k2 = Node(k1, $"Finger{f}b"); k2.Position = new Vector3(0f, -len, 0f);
            Box(k2, "Seg", skin, new(0.02f, len * 0.8f, 0.018f), new(0f, -len * 0.4f, 0f));
            joints[f * 2] = k1; joints[f * 2 + 1] = k2;
        }
        var t1 = Node(hand, "Thumb1"); t1.Position = new Vector3(side * 0.02f, -0.03f, -0.045f);
        Box(t1, "Seg", thumb, new(0.022f, 0.045f, 0.022f), new(0f, -0.022f, 0f));
        var t2 = Node(t1, "Thumb2"); t2.Position = new Vector3(0f, -0.045f, 0f);
        Box(t2, "Seg", skin, new(0.02f, 0.035f, 0.02f), new(0f, -0.017f, 0f));
        joints[8] = t1; joints[9] = t2;
    }

    static StandardMaterial3D Mat(Color color, float roughness, float metallic, float emission = 0f) => new()
    {
        AlbedoColor = color, Roughness = roughness, Metallic = metallic,
        EmissionEnabled = emission > 0f, Emission = color, EmissionEnergyMultiplier = emission,
    };

    Node3D Node(Node3D parent, string name)
    {
        var n = new Node3D { Name = name };
        parent.AddChild(n);
        _collect?.Add(n);
        return n;
    }

    MeshInstance3D Box(Node3D parent, string name, Material material, Vector3 size, Vector3 position) =>
        Add(parent, name, new BoxMesh { Size = size, Material = material }, position);

    MeshInstance3D Add(Node3D parent, string name, Mesh mesh, Vector3 position)
    {
        var part = new MeshInstance3D { Name = name, Mesh = mesh, Position = position, Layers = _layers, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        parent.AddChild(part);
        _collect?.Add(part);
        return part;
    }
}
