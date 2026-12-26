using System.Linq;
using ByteNOVA.Gameplay.Interaction;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Gameplay.Ships;
using ByteNOVA.Simulation.Ships;
using Godot;

namespace ByteNOVA.Core.Diagnostics;

/// <summary>
/// In-engine check of every ship Highport's yard sells: it has a screen, is bought there and clamped on the pad, the player
/// stands on its deck and sits in its pilot seat, every component is on an access panel, it has a hatch, and its wreck
/// keeps the outer shell. Run: godot-mono --headless --path . -- --shipyard-test   (exit code 0 = pass)
/// </summary>
public partial class ShipyardProbe : Node
{
    bool _pass = true;

    void Check(bool ok, string what)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}");
        _pass &= ok;
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (System.Exception e) { Check(false, $"stopped by {e}"); }
        GD.Print(_pass ? "SHIPYARD TEST PASSED" : "SHIPYARD TEST FAILED");
        GetTree().Quit(_pass ? 0 : 1);
    }

    async System.Threading.Tasks.Task Wait(double s) => await ToSignal(GetTree().CreateTimer(s, processInPhysics: true), SceneTreeTimer.SignalName.Timeout);

    async System.Threading.Tasks.Task Run()
    {
        await Wait(0.5);
        var player = GetNode<PlayerCharacter>("../Player");
        var eco = GetNode<World.Economy.EconomyWorld>("../EconomyWorld");
        var station = GetNode<World.Stations.OrbitalAnchor>("../VeyraHighport");
        var port = station.GetNode<DockingPort>("Highport/DockingPort");
        GetNode<World.Universe.WorldOrigin>("../WorldOrigin").Recenter(station.UniversePos);
        station.Call("_PhysicsProcess", 0.0);
        player.OwnShip.GlobalTransform = port.GlobalTransform;
        player.OwnShip.LinearVelocity = port.StationVelocity;
        port.Toggle(player.OwnShip);
        port.Disembark(player);
        await Wait(0.5);
        var offers = eco.Data.Shipyard.Where(o => o.Stations.Contains(station.MarketId)).ToList();
        var screens = station.FindChildren("*", "", true, false).OfType<ShipyardKiosk>().ToList();
        foreach (var offer in offers)
        {
            var screen = screens.FirstOrDefault(k => k.ShipId == offer.Ship) ?? (offer == offers[0] ? screens.FirstOrDefault(k => k.ShipId == "") : null);
            Check(screen != null, $"{offer.Ship}: has a screen in the yard");
            if (screen == null) continue;
            eco.Account.Credits = offer.Price;
            string note = screen.Buy(player, offer);
            var ship = player.OwnShip;
            Check(ship.State.Definition.Id == offer.Ship && port.Docked == ship && eco.Account.Credits == 0, $"{offer.Ship}: bought and clamped on the pad ({note})");
            if (ship.State.Definition.Id != offer.Ship) continue;

            var hull = ship.GetNode<ShipInterior>("Hull");
            var spawn = hull.SpawnPoint?.Position ?? Vector3.Zero;
            player.MoveToGrid(hull, spawn, Vector3.Forward);
            await Wait(1.5);
            var stands = hull.ToShipLocal(player.GlobalPosition);
            Check(player.IsOnFloor() && stands.DistanceTo(spawn) < 1.5f, $"{offer.Ship}: the player stands on its deck ({stands} from {spawn})");

            var seat = ship.GetChildren().OfType<PilotSeat>().FirstOrDefault(s => s.Role == StationRole.Pilot);
            seat?.Interact(player);
            await Wait(1.0);
            Check(player.State == PlayerCharacter.Mode.Seated && seat!.Occupant != null, $"{offer.Ship}: the pilot seat takes the player");
            player.MoveToGrid(hull, spawn, Vector3.Forward);
            seat?.Vacate();

            var reachable = ship.GetChildren().OfType<RepairPanel>().SelectMany(p => p.Slots).ToHashSet();
            var missing = ship.State.Components.Select(c => c.Slot).Where(c => !reachable.Contains(c)).ToList();
            Check(missing.Count == 0, $"{offer.Ship}: access panels reach all {ship.State.Components.Count} components{(missing.Count > 0 ? ", but not " + string.Join(", ", missing) : "")}");
            Check(ship.GetChildren().OfType<Airlock>().Any(), $"{offer.Ship}: has an outer hatch");

            var wreck = Wreck.Of(ship);
            Check(wreck.GetChildren().OfType<GeometryInstance3D>().Any(g => g is MeshInstance3D or MultiMeshInstance3D), $"{offer.Ship}: its wreck keeps the outer shell");
            wreck.Free();
            port.Disembark(player);
            await Wait(0.3);
        }
    }
}
