using System;
using Godot;

namespace ByteNOVA.Presentation.Cockpit;

/// <summary>Drawing surface inside an MFD's SubViewport; the owning display supplies the painter.</summary>
public partial class MfdCanvas : Control
{
    public Action<MfdCanvas>? Paint { get; set; }
    public override void _Draw() => Paint?.Invoke(this);
}
