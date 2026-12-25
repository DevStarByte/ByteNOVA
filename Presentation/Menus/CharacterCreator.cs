using System;
using ByteNOVA.Gameplay.Player;
using ByteNOVA.Simulation.Crew;
using Godot;

namespace ByteNOVA.Presentation.Menus;

/// <summary>
/// The character creator (TD-088), a page of the main menu for a new game: a live 3D preview of the body in the starter suit
/// (drag to turn it, helmet off to see the face) beside the choices: name, height, build, head shape, skin tone, hair and
/// hair colour. The starter suit's real figures are shown for this body (oxygen and walking depend on size). Start keeps the
/// character (<see cref="PlayerProfile"/>) and goes into the game, where the world save carries it from then on.
/// </summary>
public partial class CharacterCreator : HBoxContainer
{
    public static readonly string[] HeadNames = { "Round", "Long", "Broad", "Angular" };
    public static readonly string[] HairNames = { "Shaved", "Buzz cut", "Short", "Tied back", "Long" };
    public static readonly string[] HairColorNames = { "Black", "Dark brown", "Brown", "Light brown", "Blond", "Auburn", "Grey", "White" };

    public event Action? Back;
    public event Action? Started;

    CharacterProfile _who = new();
    SuitBody _preview = null!;
    Node3D _turntable = null!;
    SubViewport _viewport = null!;
    Label _heightValue = null!, _suitCard = null!;
    LineEdit _name = null!;
    bool _dragging;
    float _yaw = 0.35f;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 48);
        _who = PlayerProfile.Current.Sanitized(SuitLibrary.Catalog);
        AddChild(BuildPreview());
        AddChild(BuildChoices());
        Refresh(reshape: true);
    }

    public Button FirstFocus { get; private set; } = null!;

    /// <summary>The preview as an image (diagnostics: <c>--creator</c> render).</summary>
    public Image Snapshot() => _viewport.GetTexture().GetImage();

    Control BuildPreview()
    {
        var container = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(520, 640), SizeFlagsVertical = SizeFlags.ExpandFill };
        _viewport = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X };
        container.AddChild(_viewport);
        var world = new Node3D();
        _viewport.AddChild(world);
        world.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.35f, 0.4f, 0.48f), AmbientLightEnergy = 0.6f, TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });
        var key = new DirectionalLight3D { LightEnergy = 1.6f, ShadowEnabled = true, LightColor = MenuTheme.Sunlight };
        world.AddChild(key);
        key.LookAtFromPosition(new Vector3(2f, 3f, -2.5f), new Vector3(0f, 1f, 0f), Vector3.Up);
        var rim = new DirectionalLight3D { LightEnergy = 0.7f, LightColor = MenuTheme.Veyra };
        world.AddChild(rim);
        rim.LookAtFromPosition(new Vector3(-2f, 2f, 2.5f), new Vector3(0f, 1f, 0f), Vector3.Up);
        world.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.65f, Height = 0.05f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.19f), Metallic = 0.5f, Roughness = 0.5f },
            Position = new Vector3(0f, -0.025f, 0f),
        });
        _turntable = new Node3D();
        world.AddChild(_turntable);
        _preview = new SuitBody(SuitLibrary.Get(SuitCatalog.StarterSuit), _who) { Name = "Preview", Helmet = false };
        _turntable.AddChild(_preview);
        var camera = new Camera3D { Fov = 32f };
        world.AddChild(camera);
        camera.LookAtFromPosition(new Vector3(0f, 1.3f, -4.6f), new Vector3(0f, 1.0f, 0f), Vector3.Up);
        container.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b) _dragging = b.Pressed;
            else if (e is InputEventMouseMotion m && _dragging) _yaw += m.Relative.X * 0.01f;
        };
        return container;
    }

    Control BuildChoices()
    {
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0) };
        box.AddThemeConstantOverride("separation", 10);
        box.AddChild(new Label { Text = "Your character", ThemeTypeVariation = "Heading" });
        box.AddChild(new Label { Text = "Drag the figure to turn it.", ThemeTypeVariation = "Caption" });

        _name = new LineEdit { Text = _who.Name, MaxLength = CharacterProfile.MaxNameLength, PlaceholderText = "Name" };
        _name.TextChanged += t => _who.Name = t;
        box.AddChild(Row("Name", _name));

        var height = new HSlider { MinValue = CharacterProfile.MinHeightM, MaxValue = CharacterProfile.MaxHeightM, Step = 0.01, Value = _who.HeightM, CustomMinimumSize = new Vector2(220, 0) };
        _heightValue = new Label { CustomMinimumSize = new Vector2(70, 0) };
        height.ValueChanged += v => { _who.HeightM = (float)v; Refresh(reshape: true); };
        var heightRow = new HBoxContainer();
        heightRow.AddChild(height);
        heightRow.AddChild(_heightValue);
        box.AddChild(Row("Height", heightRow));

        var build = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.01, Value = _who.Build, CustomMinimumSize = new Vector2(220, 0) };
        build.ValueChanged += v => { _who.Build = (float)v; Refresh(reshape: true); };
        box.AddChild(Row("Build", build));

        box.AddChild(Row("Head", Picker(HeadNames, _who.HeadShape, i => _who.HeadShape = i)));
        box.AddChild(Row("Skin tone", Swatches(SuitBody.SkinPalette, _who.SkinTone, i => _who.SkinTone = i)));
        box.AddChild(Row("Hair", Picker(HairNames, _who.HairStyle, i => _who.HairStyle = i)));
        box.AddChild(Row("Hair colour", Swatches(SuitBody.HairPalette, _who.HairColor, i => _who.HairColor = i)));

        var helmet = new CheckButton { Text = "Helmet on", ButtonPressed = false };
        helmet.Toggled += on => _preview.Helmet = on;
        box.AddChild(helmet);

        _suitCard = new Label { ThemeTypeVariation = "Caption", AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(440, 0) };
        box.AddChild(_suitCard);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 24);
        FirstFocus = new Button { Text = "Start", ThemeTypeVariation = "MenuItem" };
        FirstFocus.Pressed += Start;
        var back = new Button { Text = "Back", ThemeTypeVariation = "MenuItem" };
        back.Pressed += () => Back?.Invoke();
        buttons.AddChild(FirstFocus);
        buttons.AddChild(back);
        box.AddChild(buttons);
        return box;
    }

    static Control Row(string label, Control field)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        row.AddChild(new Label { Text = label, CustomMinimumSize = new Vector2(130, 0) });
        field.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(field);
        return row;
    }

    Control Picker(string[] names, int selected, Action<int> set)
    {
        var option = new OptionButton();
        foreach (var n in names) option.AddItem(n);
        option.Selected = selected;
        option.ItemSelected += i => { set((int)i); Refresh(reshape: true); };
        return option;
    }

    Control Swatches(Color[] palette, int selected, Action<int> set)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var group = new ButtonGroup();
        for (int i = 0; i < palette.Length; i++)
        {
            int index = i;
            var swatch = new Button { ToggleMode = true, ButtonGroup = group, ButtonPressed = i == selected, CustomMinimumSize = new Vector2(30, 30),
                                      TooltipText = $"{i + 1}" };
            var face = new StyleBoxFlat { BgColor = palette[i], CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
            var chosen = (StyleBoxFlat)face.Duplicate();
            chosen.BorderColor = MenuTheme.Sunlight; chosen.SetBorderWidthAll(3);
            swatch.AddThemeStyleboxOverride("normal", face);
            swatch.AddThemeStyleboxOverride("hover", chosen);
            swatch.AddThemeStyleboxOverride("pressed", chosen);
            swatch.AddThemeStyleboxOverride("focus", chosen);
            swatch.Pressed += () => { set(index); Refresh(reshape: true); };
            row.AddChild(swatch);
        }
        return row;
    }

    void Refresh(bool reshape)
    {
        if (reshape) _preview.Shape(_who);
        _heightValue.Text = $"{_who.HeightM:F2} m";
        var suit = SuitLibrary.Get(_who.SuitId);
        float kg = _who.BodyMassKg;
        var pack = suit.PackFor(kg);
        _suitCard.Text = $"Starting suit: {suit.Name}. {suit.Description}\n"
                         + $"For you ({kg:F0} kg): oxygen {suit.OxygenSecondsFor(kg) / 60f:F0} min, pack Δv {pack.DeltaVCapacityMps:F0} m/s at {pack.AccelerationMps2:F1} m/s², "
                         + $"walking {suit.WalkSpeedFactorFor(kg):P0}. Other suits are sold at station outfitters.";
    }

    public override void _Process(double delta)
    {
        if (!_dragging) _yaw += (float)delta * 0.25f; // a slow turn until you take hold of it
        _turntable.Rotation = new Vector3(0f, Mathf.Pi + _yaw, 0f); // the body faces -Z; turn it to face the camera
        _preview.Animate((float)delta, Vector3.Zero);
    }

    void Start()
    {
        PlayerProfile.Current = _who;
        PlayerProfile.Save();
        Started?.Invoke();
    }
}
