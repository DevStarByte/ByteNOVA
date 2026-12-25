using System;
using Godot;

namespace ByteNOVA.Gameplay.Characters;

public enum BodyActivity { Stand, Walk, Work, Sit, Sleep }

public readonly record struct BodyLook(float HeightM, Color Clothing);

/// <summary>A human body others see (station NPCs). Agreed with TD-082 so its articulated body replaces the placeholder.</summary>
public interface IHumanBody
{
    /// <summary>Add as a child of the place it's in; its local transform puts the feet on the floor, facing -Z.</summary>
    Node3D Root { get; }
    /// <summary>Every frame, after the caller has set <see cref="Root"/>'s transform.</summary>
    void Animate(Vector3 localVelocity, BodyActivity activity, float dt);
    /// <summary>Plays an emote by id once (a wave, a nod; TD-094). Unknown ids are ignored.</summary>
    void PlayEmote(string id);
}

public static class HumanBodies
{
    /// <summary>The articulated suit body (TD-082), helmet off; <see cref="PlaceholderBody"/> stays for tests and fallbacks.</summary>
    public static Func<BodyLook, IHumanBody> Factory { get; set; } = look => Player.SuitBody.ForNpc(look);
    public static IHumanBody Spawn(BodyLook look) => Factory(look);
}

/// <summary>Core before art: a torso capsule and a head, which lean, sit and lie down. No collision of its own.</summary>
public sealed class PlaceholderBody : IHumanBody
{
    readonly Node3D _pose = new();
    public Node3D Root { get; } = new() { Name = "Body" };

    public PlaceholderBody(BodyLook look)
    {
        float h = look.HeightM;
        var cloth = new StandardMaterial3D { AlbedoColor = look.Clothing, Roughness = 0.85f };
        Root.AddChild(_pose);
        _pose.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.22f, Height = h * 0.82f }, MaterialOverride = cloth, Position = Vector3.Up * h * 0.41f });
        _pose.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.11f, Height = 0.24f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.56f, 0.44f), Roughness = 0.7f },
            Position = new Vector3(0f, h * 0.92f, -0.02f),
        });
    }

    public void PlayEmote(string id) { } // the placeholder has no arms to wave with

    public void Animate(Vector3 localVelocity, BodyActivity activity, float dt) => _pose.Transform = activity switch
    {
        BodyActivity.Sit => new Transform3D(Basis.Identity, new Vector3(0f, -0.45f, 0.15f)),
        BodyActivity.Sleep => new Transform3D(new Basis(Vector3.Right, -Mathf.Pi / 2), new Vector3(0f, 0.55f, 0.9f)), // lying along the bed
        BodyActivity.Work => new Transform3D(new Basis(Vector3.Right, -0.12f), Vector3.Zero),
        BodyActivity.Walk => new Transform3D(new Basis(Vector3.Right, -0.05f), Vector3.Up * 0.03f * Mathf.Abs(Mathf.Sin((float)Time.GetTicksMsec() * 0.008f))),
        _ => Transform3D.Identity,
    };
}
