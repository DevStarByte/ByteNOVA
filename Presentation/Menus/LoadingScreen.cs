using System.Threading.Tasks;
using ByteNOVA.Networking;
using ByteNOVA.Networking.Replication;
using Godot;

namespace ByteNOVA.Presentation.Menus;

/// <summary>
/// The screen between the menu and the world (TD-099): the boot splash's art and a progress bar. The scene is read and
/// instantiated on worker threads while the window keeps drawing; it enters the tree once <see cref="Enter"/> was called
/// (at once in single player, once hosting or connected in co-op). The screen leaves after the world has drawn its first
/// frames and, on a client, the host's first snapshot is applied. Only menu starts use it: travel in the world never does.
/// </summary>
public partial class LoadingScreen : CanvasLayer
{
    enum Stage { Load, Build, Built, Entering, Settle, Fade }

    static readonly Color Space = new("04060e"); // the art's edge colour, also boot_splash/bg_color
    const int SettleFrames = 5; // the first frames compile pipelines: keep them covered

    static LoadingScreen? _current;

    Stage _stage;
    bool _enter;
    string _waiting = "";
    PackedScene? _scene;
    Task<Node>? _build;
    Node? _world;
    int _frames;
    double _target;
    readonly Godot.Collections.Array _progress = new();
    Control _root = null!;
    Label _status = null!;
    ProgressBar _bar = null!;

    /// <summary>Shows the screen and starts preparing the world. <paramref name="waiting"/>: what co-op waits for before <see cref="Enter"/>.</summary>
    public static void Open(SceneTree tree, string waiting = "")
    {
        Close();
        _current = new LoadingScreen { Name = "LoadingScreen", Layer = 120, ProcessMode = ProcessModeEnum.Always, _waiting = waiting };
        tree.Root.CallDeferred(Node.MethodName.AddChild, _current);
    }

    /// <summary>The world may start as soon as it is prepared.</summary>
    public static void Enter()
    {
        if (_current != null) _current._enter = true;
    }

    /// <summary>Drops the screen and a world that hasn't started (the session failed or ended).</summary>
    public static void Close()
    {
        if (_current is not { } screen) return;
        _current = null;
        if (screen._stage < Stage.Settle) screen._build?.ContinueWith(t => t.Result.CallDeferred(GodotObject.MethodName.Free), TaskContinuationOptions.OnlyOnRanToCompletion);
        screen.CallDeferred(Node.MethodName.QueueFree);
    }

    public override void _Ready()
    {
        _root = new ColorRect { Color = Space, MouseFilter = Control.MouseFilterEnum.Stop, FocusMode = Control.FocusModeEnum.All, Theme = MenuTheme.Shared };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var art = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://Assets/Branding/splash.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        art.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(art);

        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 10);
        column.AnchorLeft = column.AnchorRight = 0.5f;
        column.AnchorTop = column.AnchorBottom = 1f;
        column.OffsetLeft = -240;
        column.OffsetRight = 240;
        column.OffsetTop = -96;
        column.OffsetBottom = -48;
        _root.AddChild(column);
        _status = new Label { ThemeTypeVariation = "Caption", HorizontalAlignment = HorizontalAlignment.Center };
        column.AddChild(_status);
        _bar = new ProgressBar { MaxValue = 1, Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(480, 3) };
        _bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = MenuTheme.Hairline });
        _bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = MenuTheme.Sunlight });
        column.AddChild(_bar);

        _root.GrabFocus(); // the menu below must not take keys any more
        if (ResourceLoader.LoadThreadedRequest(NetSession.GameScene, useSubThreads: true) != Error.Ok) Fail();
    }

    public override void _Process(double delta)
    {
        if (_current != this) return;
        switch (_stage)
        {
            case Stage.Load:
                var status = ResourceLoader.LoadThreadedGetStatus(NetSession.GameScene, _progress);
                if (status == ResourceLoader.ThreadLoadStatus.InProgress) { Show("Reading the star charts", 0.3 * _progress[0].AsDouble()); break; }
                if (status != ResourceLoader.ThreadLoadStatus.Loaded) { Fail(); return; }
                _scene = (PackedScene)ResourceLoader.LoadThreadedGet(NetSession.GameScene);
                _build = Task.Run(() => _scene.Instantiate());
                _stage = Stage.Build;
                Show("Assembling ships and stations", 0.3);
                break;
            case Stage.Build:
                if (!_build!.IsCompleted) break;
                if (!_build.IsCompletedSuccessfully) { GD.PushError($"[loading] {_build.Exception}"); Fail(); return; }
                _world = _build.Result;
                _stage = Stage.Built;
                Show(_enter ? _status.Text : _waiting, 0.6);
                break;
            case Stage.Built:
                if (!_enter) break;
                Show("Entering the Halden system", 0.7);
                _stage = Stage.Entering;
                break;
            case Stage.Entering:
                if (++_frames < 3) break; // let the line above reach the screen: starting the world holds the main thread
                _frames = 0;
                GetTree().ChangeSceneToNode(_world!);
                _stage = Stage.Settle;
                break;
            case Stage.Settle:
                if (GetTree().CurrentScene != _world) break;
                if (_root.HasFocus()) _root.ReleaseFocus();
                bool synced = !NetSession.IsClient || _world!.GetNodeOrNull<NetSync>("NetSync")?.Latest != null;
                Show(synced ? "Entering the Halden system" : "Waiting for the host", synced ? 1 : 0.9);
                if (synced && ++_frames >= SettleFrames) Fade();
                break;
        }
        _bar.Value = Mathf.MoveToward(_bar.Value, _target, delta * 2);
    }

    void Show(string status, double progress)
    {
        _status.Text = status;
        _target = progress;
    }

    void Fade()
    {
        _stage = Stage.Fade;
        _root.MouseFilter = Control.MouseFilterEnum.Ignore;
        var tween = CreateTween();
        tween.TweenProperty(_root, "modulate:a", 0f, 0.4f);
        tween.TweenCallback(Callable.From(() => { if (_current == this) Close(); }));
    }

    void Fail()
    {
        const string message = "The game world could not be loaded. The log has the details.";
        if (NetSession.Current is { } session) { session.End(message); return; }
        NetSession.PendingMessage = message;
        var tree = GetTree();
        Close();
        tree.ChangeSceneToFile(NetSession.MenuScene);
    }
}
