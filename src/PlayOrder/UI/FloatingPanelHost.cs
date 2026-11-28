using Godot;

namespace PlayOrder.UI;

/// <summary>Floating host: drag the panel by its handle, resize it from any edge/corner.</summary>
public sealed class FloatingPanelHost : Control
{
    private const int MoveMode = 0;
    private const int LeftMode = 1;
    private const int RightMode = 2;
    private const int TopMode = 4;
    private const int BottomMode = 8;

    private readonly PlanEditorPanel _panel;
    private readonly List<(Control Handle, int Mode)> _handles = new();
    private int _mode = -1;
    private Vector2 _startMouse;
    private Vector2 _startPosition;
    private Vector2 _startSize;

    public FloatingPanelHost(PlanEditorPanel panel)
    {
        _panel = panel;
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(panel);
        panel.GuiInput += e =>
        {
            if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return;
            var local = panel.GetLocalMousePosition();
            const float edge = 10f;
            var mode = 0;
            if (local.X <= edge) mode |= LeftMode;
            if (local.X >= panel.Size.X - edge) mode |= RightMode;
            if (local.Y <= edge) mode |= TopMode;
            if (local.Y >= panel.Size.Y - edge) mode |= BottomMode;
            if (mode != 0) Begin(mode);
        };

        foreach (var mode in new[] { LeftMode, RightMode, TopMode, BottomMode, LeftMode | TopMode, RightMode | TopMode, LeftMode | BottomMode, RightMode | BottomMode })
        {
            var handle = new Button
            {
                Text = "",
                Flat = true,
                MouseFilter = MouseFilterEnum.Stop,
                MouseDefaultCursorShape = CursorFor(mode),
                CustomMinimumSize = new Vector2(7, 7),
            };
            handle.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            handle.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
            handle.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
            handle.ButtonDown += () => Begin(mode);
            AddChild(handle);
            _handles.Add((handle, mode));
        }
    }

    public void SetInitialRect()
    {
        var viewport = GetViewportRect().Size;
        var width = Math.Min(1180, Math.Max(1000, viewport.X - 60));
        var height = Math.Min(780, Math.Max(600, viewport.Y - 80));
        _panel.Position = new Vector2((viewport.X - width) / 2f, (viewport.Y - height) / 2f);
        _panel.Size = new Vector2(width, height);
        LayoutHandles();
    }

    public void AttachMoveHandle(Control handle)
    {
        handle.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                Begin(MoveMode);
            }
        };
    }

    public void Tick()
    {
        if (_mode < 0) return;
        if (!Input.IsMouseButtonPressed(MouseButton.Left))
        {
            _mode = -1;
            return;
        }

        var delta = GetGlobalMousePosition() - _startMouse;
        var pos = _startPosition;
        var size = _startSize;
        if (_mode == MoveMode)
        {
            pos += delta;
        }
        else
        {
            if ((_mode & LeftMode) != 0) { pos.X += delta.X; size.X -= delta.X; }
            if ((_mode & RightMode) != 0) { size.X += delta.X; }
            if ((_mode & TopMode) != 0) { pos.Y += delta.Y; size.Y -= delta.Y; }
            if ((_mode & BottomMode) != 0) { size.Y += delta.Y; }
        }

        var viewport = GetViewportRect().Size;
        const float margin = 20f;
        size.X = Math.Clamp(size.X, 840, viewport.X - margin * 2);
        size.Y = Math.Clamp(size.Y, 500, viewport.Y - margin * 2);
        pos.X = Math.Clamp(pos.X, margin, Math.Max(margin, viewport.X - size.X - margin));
        pos.Y = Math.Clamp(pos.Y, margin, Math.Max(margin, viewport.Y - size.Y - margin));
        // If a stale size/position pair still exceeds the viewport, shrink it rather than clip.
        size.X = Math.Min(size.X, viewport.X - margin - pos.X);
        size.Y = Math.Min(size.Y, viewport.Y - margin - pos.Y);

        _panel.Position = pos;
        _panel.Size = new Vector2(Math.Max(840, size.X), Math.Max(500, size.Y));
        LayoutHandles();
    }

    private void Begin(int mode)
    {
        _mode = mode;
        Log.Info($"panel drag mode={mode}");
        _startMouse = GetGlobalMousePosition();
        _startPosition = _panel.Position;
        _startSize = _panel.Size;
    }

    private void LayoutHandles()
    {
        var p = _panel.Position;
        var s = _panel.Size;
        const float t = 7f;
        foreach (var (handle, mode) in _handles)
        {
            var rect = mode switch
            {
                LeftMode => new Rect2(p.X - t / 2, p.Y + 12, t, Math.Max(1, s.Y - 24)),
                RightMode => new Rect2(p.X + s.X - t / 2, p.Y + 12, t, Math.Max(1, s.Y - 24)),
                TopMode => new Rect2(p.X + 12, p.Y - t / 2, Math.Max(1, s.X - 24), t),
                BottomMode => new Rect2(p.X + 12, p.Y + s.Y - t / 2, Math.Max(1, s.X - 24), t),
                LeftMode | TopMode => new Rect2(p.X - t / 2, p.Y - t / 2, t * 2, t * 2),
                RightMode | TopMode => new Rect2(p.X + s.X - t * 1.5f, p.Y - t / 2, t * 2, t * 2),
                LeftMode | BottomMode => new Rect2(p.X - t / 2, p.Y + s.Y - t * 1.5f, t * 2, t * 2),
                _ => new Rect2(p.X + s.X - t * 1.5f, p.Y + s.Y - t * 1.5f, t * 2, t * 2),
            };
            handle.Position = rect.Position;
            handle.Size = rect.Size;
        }
    }

    private static CursorShape CursorFor(int mode) => mode switch
    {
        LeftMode | RightMode => CursorShape.Hsize,
        TopMode | BottomMode => CursorShape.Vsize,
        LeftMode | TopMode => CursorShape.Fdiagsize,
        RightMode | BottomMode => CursorShape.Fdiagsize,
        LeftMode | BottomMode => CursorShape.Bdiagsize,
        RightMode | TopMode => CursorShape.Bdiagsize,
        LeftMode => CursorShape.Hsize,
        RightMode => CursorShape.Hsize,
        TopMode => CursorShape.Vsize,
        _ => CursorShape.Vsize,
    };
}





