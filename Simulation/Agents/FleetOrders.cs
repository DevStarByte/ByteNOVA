using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ByteNOVA.Simulation.Economy;
using ByteNOVA.Simulation.Universe;

namespace ByteNOVA.Simulation.Agents;

/// <summary>Orders the player can give a fleet ship from a comms console (TD-097).</summary>
public enum FleetOrderKind
{
    None,
    /// <summary>Buy at market A, sell at market B, repeat (A→B, then back empty).</summary>
    TradeRoute,
    /// <summary>Mine rocks of field A and sell the load at market B.</summary>
    MineAndSell,
    /// <summary>Stay with the player's ship.</summary>
    Escort,
    /// <summary>Fly to where the player is now and hold there.</summary>
    ComeTo,
    /// <summary>Fly to a station (or the nearest one) and dock.</summary>
    DockWait,
}

/// <summary>A parsed fleet order: kind, names of markets/field, and (for "come to my position") a target point.</summary>
public sealed record FleetOrder(FleetOrderKind Kind, string A = "", string B = "", UniversePosition? Point = null)
{
    public string Describe() => Kind switch
    {
        FleetOrderKind.TradeRoute => $"trade route {A} -> {B}",
        FleetOrderKind.MineAndSell => $"mine at field {A} and sell at {B}",
        FleetOrderKind.Escort => "escort me",
        FleetOrderKind.ComeTo => "come to my position",
        FleetOrderKind.DockWait => A == "" ? "dock and wait" : $"dock and wait at {A}",
        _ => "no order",
    };

    static string Norm(string s)
    {
        var b = new StringBuilder();
        bool gap = false;
        foreach (char ch in s.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) { if (gap && b.Length > 0) b.Append('_'); b.Append(ch); gap = false; }
            else gap = true;
        }
        return b.ToString();
    }

    static string ResolveMarket(string token, EconomyData data)
    {
        string n = Norm(token);
        foreach (var m in data.Markets)
            if (m.Id == n || Norm(m.Name) == n) return m.Id;
        return "";
    }

    static string CleanPhrase(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();

    /// <summary>
    /// Parses one console line into an order. Accepted forms (case-insensitive, "->" or "→" for the arrow):
    /// "trade route A->B", "mine at field X and sell at Y", "escort me", "come to my position", "dock and wait [at S]".
    /// Market names or ids are accepted for stations; field names or ids for asteroid fields. Null if it is not an order.
    /// </summary>
    public static FleetOrder? Parse(string? text, EconomyData data)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string line = CleanPhrase(text.Replace("→", "->").Replace("—", "-").Replace("–", "-").ToLowerInvariant());
        if (line.StartsWith("trade route"))
        {
            string rest = line["trade route".Length..].Trim();
            int arrow = rest.IndexOf("->", StringComparison.Ordinal);
            string left, right;
            if (arrow >= 0) { left = rest[..arrow]; right = rest[(arrow + 2)..]; }
            else
            {
                string[] parts = rest.Split(" to ", 2, StringSplitOptions.None);
                if (parts.Length != 2) return null;
                left = parts[0]; right = parts[1];
            }
            string a = ResolveMarket(left, data), b = ResolveMarket(right, data);
            return a != "" && b != "" && a != b ? new FleetOrder(FleetOrderKind.TradeRoute, a, b) : null;
        }
        if (line.StartsWith("mine at"))
        {
            string rest = line["mine at".Length..].Trim();
            int sell = rest.IndexOf("sell at", StringComparison.Ordinal);
            if (sell < 0) return null;
            string fieldPart = rest[..sell].Trim();
            if (fieldPart.StartsWith("field ")) fieldPart = fieldPart["field ".Length..];
            if (fieldPart.EndsWith("and")) fieldPart = fieldPart[..^3];
            fieldPart = fieldPart.Trim();
            string marketPart = rest[(sell + "sell at".Length)..];
            string market = ResolveMarket(marketPart, data);
            string field = Norm(fieldPart);
            if (field.StartsWith("field_")) field = field["field_".Length..];
            return field != "" && market != "" ? new FleetOrder(FleetOrderKind.MineAndSell, field, market) : null;
        }
        if (line == "escort me" || line == "escort") return new FleetOrder(FleetOrderKind.Escort);
        if (line.StartsWith("come to") || line == "come") return new FleetOrder(FleetOrderKind.ComeTo);
        if (line.StartsWith("dock"))
        {
            int at = line.IndexOf(" at ", StringComparison.Ordinal);
            if (at < 0) return new FleetOrder(FleetOrderKind.DockWait);
            string market = ResolveMarket(line[(at + 4)..], data);
            return market != "" ? new FleetOrder(FleetOrderKind.DockWait, market) : null;
        }
        return null;
    }
}

/// <summary>Parser entry points for fleet console lines (TD-097).</summary>
public static class FleetOrders
{
    public static FleetOrder? Parse(string? text, EconomyData data) => FleetOrder.Parse(text, data);
}
