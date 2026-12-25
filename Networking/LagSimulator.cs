using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ByteNOVA.Networking;

/// <summary>
/// A bad line for tests (TD-092): <c>--net-lag=ms[,jitter ms[,loss %]]</c> delays what this peer sends (one way), and drops
/// some of what is sent unreliably. Reliable messages arrive late but all, and in order. Without the argument it passes everything straight on.
/// </summary>
public sealed class LagSimulator
{
    readonly double _delayMs, _jitterMs, _loss;
    readonly Random _random = new(92);
    readonly PriorityQueue<Action, (double Due, long Order)> _waiting = new();
    double _lastReliable;
    long _order;

    public LagSimulator()
    {
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--net-lag="))?["--net-lag=".Length..].Split(',') is not { } parts) return;
        double Part(int i) => i < parts.Length && double.TryParse(parts[i], System.Globalization.CultureInfo.InvariantCulture, out double v) ? Math.Max(0, v) : 0;
        (_delayMs, _jitterMs, _loss) = (Part(0), Part(1), Part(2) / 100);
        GD.Print($"[net] simulating a bad line: {_delayMs} ms ± {_jitterMs} ms one way, {_loss:P0} loss");
    }

    public void Send(bool reliable, Action send)
    {
        if (_delayMs <= 0 && _jitterMs <= 0 && _loss <= 0) { send(); return; }
        if (!reliable && _random.NextDouble() < _loss) return;
        double due = Time.GetTicksMsec() + Math.Max(0, _delayMs + (_random.NextDouble() * 2 - 1) * _jitterMs);
        if (reliable) due = _lastReliable = Math.Max(due, _lastReliable);
        _waiting.Enqueue(send, (due, _order++));
    }

    /// <summary>Sends what is due.</summary>
    public void Flush()
    {
        while (_waiting.TryPeek(out var send, out var at) && at.Due <= Time.GetTicksMsec()) { _waiting.Dequeue(); send(); }
    }
}
