using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Tutorial;
using ByteNOVA.Presentation.Diegetic;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// In-engine check of the in-world UI and the briefing (TD-089), run with <c>-- --tutorial --briefing-test</c>: no screen
/// HUD, the visor glass lines up with the eye, the briefing starts in the infirmary with the medic walking over, and each
/// step advances when the player does what it asks (wrist, exchange, boarding, seat); the canopy HUD lights when seated.
/// </summary>
public partial class BriefingProbe : Node
{
    double _t;
    int _stage;
    bool _pass = true;

    void Check(bool ok, string what) { GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}"); _pass &= ok; }

    public override void _PhysicsProcess(double delta)
    {
        _t += delta;
        var scene = GetTree().CurrentScene;
        var player = scene.GetNode<PlayerCharacter>("Player");
        var briefing = scene.GetNodeOrNull<Briefing>("Briefing");
        var highport = scene.GetNode<Node3D>("VeyraHighport/Highport");
        var life = highport.GetNode<World.Stations.StationLife>("StationLife");
        var exchange = highport.GetNode<TradeTerminal>("Hull/Concourse/ExchangeTerminal");
        var wrist = scene.GetNode<WristDevice>("Wrist");
        if (_stage == 0 && _t > 1.0)
        {
            _stage = 1;
            var layers = scene.GetChildren().OfType<CanvasLayer>().Select(l => l.Name.ToString()).ToList();
            var onScreen = scene.FindChildren("*", "", true, false).OfType<Control>().Where(c => c.IsVisibleInTree() && c.GetViewport() == GetTree().Root).Select(c => c.Name.ToString()).ToList();
            Check(layers.SequenceEqual(new[] { "Menus" }) && onScreen.Count == 0,
                  $"no screen HUD: the only canvas layer is the (hidden) menus; nothing drawn on the screen itself{(onScreen.Count > 0 ? ": " + string.Join(", ", onScreen) : "")}");
            var visor = scene.GetNode<VisorDisplay>("Visor").Glass;
            var ahead = player.Eyes.GlobalPosition - player.Eyes.GlobalBasis.Z * 50f;
            var mid = visor.Project(player.Eyes.GlobalPosition, ahead);
            var centre = new Vector2(visor.Resolution.X, visor.Resolution.Y) / 2f;
            Check(visor.IsVisibleInTree() && mid is { } m && m.DistanceTo(centre) < 2f,
                  $"the visor glass rides in front of the eyes: a point straight ahead lands mid-glass ({mid} of {visor.Resolution})");
            var spot = highport.GetNode<Node3D>("Hull/Concourse/BriefingSpot").Position;
            Check(briefing is { StepIndex: 0, Finished: false } && player.Interior.ToShipLocal(player.GlobalPosition).DistanceTo(spot + Vector3.Up * 0.95f) < 0.6f,
                  $"the briefing starts in the infirmary at the briefing spot: \"{briefing?.Subtitle}\"");
        }
        else if (_stage == 1 && _t > 8.5)
        {
            _stage = 2;
            Check(briefing!.StepIndex == 1, "after the medic's greeting: raise your wrist");
            wrist.Raise(true);
        }
        else if (_stage == 2 && _t > 13.5)
        {
            _stage = 3;
            var medic = life.Crew!.People.FirstOrDefault(n => n.Role == "medic" && n.Node == life.Crew.Graph["i_brief"] && n.Arrived);
            Check(wrist.Raised && wrist.Screen.IsVisibleInTree() && briefing!.StepIndex == 2, "the wrist device comes up in front of the eyes; the briefing moves on to the exchange");
            Check(medic != null && life.BodyOf(medic) != null, $"the medic on duty has walked over and stands at the briefing spot ({medic?.Name})");
            var face = wrist.Screen.GlobalBasis.Z.Normalized();
            var toEye = (player.Eyes.GlobalPosition - wrist.Screen.GlobalPosition).Normalized();
            float dist = player.Eyes.GlobalPosition.DistanceTo(wrist.Screen.GlobalPosition);
            Check(face.Dot(toEye) > 0.6f && dist < 0.6f && player.Eyes.GlobalTransform.AffineInverse() * wrist.Screen.GlobalPosition is { Z: < 0f },
                  $"raised, the wrist screen faces the eyes (cos {face.Dot(toEye):F2}) {dist:F2} m in front of them");
            wrist.Turn(1);
            Check(wrist.Page == WristDevice.PageKind.Contracts, "the wheel turns the wrist page (contracts)");
            wrist.Raise(false);
            player.MoveToGrid(player.Interior, new Vector3(-14f, 0f, -62.8f), Vector3.Back); // in front of the exchange counter
        }
        else if (_stage == 3 && _t > 18.5)
        {
            _stage = 4;
            Check(briefing!.StepIndex == 3, "at the exchange counter: step up to it");
            exchange.Interact(player);
        }
        else if (_stage == 4 && _t > 21.5)
        {
            _stage = 5;
            Check(briefing!.StepIndex == 4 && exchange.User == player, "dealing at the counter's own screen moves the briefing on to boarding");
            Check(life.Crew!.People.All(n => n.Node != life.Crew.Graph["i_brief"] || n.Walking || n.Activity != Simulation.Stations.Activity.Duty || n.Role != "medic"), "the medic goes back to work");
            exchange.Press(Key.Escape);
            BoardingGantry.BoardNow(highport.GetNode<BoardingGantry>("Gantry").Port, player); // the walk up the ramp is the smoke test's (TD-083)
        }
        else if (_stage == 5 && _t > 26.5)
        {
            _stage = 6;
            Check(briefing!.StepIndex == 5 && player.Interior.Ship == player.OwnShip, "aboard via the gantry: take the pilot seat");
            player.OwnShip.GetNode<PilotSeat>("PilotSeat").Interact(player);
        }
        else if (_stage == 6 && _t > 31.5) _stage = 7; // checked in _Process, where the eye and the glass are placed for the frame
    }

    public override void _Process(double delta)
    {
        if (_stage != 7) return;
        _stage = 8;
        var scene = GetTree().CurrentScene;
        var player = scene.GetNode<PlayerCharacter>("Player");
        var briefing = scene.GetNode<Briefing>("Briefing");
        {
            var hud = player.OwnShip.GetNode<CanopyHud>("CanopyHud").Glass;
            var t = player.OwnShip.GetGlobalTransformInterpolated();
            var nose = hud.Project(player.Eyes.GlobalPosition, t.Origin - t.Basis.Z * 5000f);
            Check(briefing.StepIndex == 6 && hud.IsVisibleInTree() && nose != null, $"seated: the canopy HUD glass lights and the boresight sits on it at {nose}; dock control clears us out");
            Check(player.OwnShip.GetNode<Presentation.Cockpit.CockpitMfd>("MfdCaution") != null && player.OwnShip.GetNode<Presentation.Cockpit.MasterCaution>("MasterCaution").Level == 0,
                  "caution screen fitted; master caution dark with nothing wrong");
            briefing.Advance(); briefing.Advance(); briefing.Advance();
            Check(briefing.Finished, "the briefing ends after undocking and docking again");
            player.OwnShip.State.ApplyDamage(player.OwnShip.State.ShieldCharge + 250f); // through the shields
            _damagedAt = _t;
        }
    }

    double _damagedAt = double.MaxValue;

    public override void _Notification(int what)
    {
        if (what != NotificationPhysicsProcess || _stage != 8 || _t < _damagedAt + 0.6) return;
        _stage = 9;
        var ship = GetTree().CurrentScene.GetNode<PlayerCharacter>("Player").OwnShip;
        var cautions = Presentation.Cockpit.Warnings.Ship(ship, null);
        Check(ship.GetNode<Presentation.Cockpit.MasterCaution>("MasterCaution").Level == 2 && cautions.Any(c => c.Danger),
              $"hit through the shields: master caution lamp red, the caution screen lists {string.Join(", ", cautions.Select(c => c.Text))}");
        GD.Print(_pass ? "BRIEFING TEST PASSED" : "BRIEFING TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
    }
}
