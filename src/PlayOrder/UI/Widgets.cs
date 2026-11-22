using Godot;

namespace PlayOrder.UI;

public static class Ui
{
    public static SystemFont MakeFont(string family)
    {
        return new SystemFont
        {
            FontNames = new[]
            {
                string.IsNullOrWhiteSpace(family) ? "Microsoft YaHei UI" : family,
                "Microsoft YaHei UI",
                "Microsoft YaHei",
                "SimHei",
                "Noto Sans CJK SC",
                "Segoe UI",
            },
            AllowSystemFallback = true,
        };
    }

    public static Theme MakeTheme(string family)
    {
        return new Theme
        {
            DefaultFont = MakeFont(family),
            DefaultFontSize = 15,
        };
    }

    public static StyleBoxFlat Box(Color color, int radius = 8, int border = 0, Color? borderColor = null)
    {
        var box = new StyleBoxFlat
        {
            BgColor = color,
            CornerRadiusTopLeft = radius,
            CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius,
            CornerRadiusBottomRight = radius,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        };
        if (border > 0)
        {
            box.BorderWidthLeft = border;
            box.BorderWidthRight = border;
            box.BorderWidthTop = border;
            box.BorderWidthBottom = border;
            box.BorderColor = borderColor ?? new Color(0.5f, 0.5f, 0.6f, 0.8f);
        }
        return box;
    }

    public static Button Btn(string text, Action onPressed, int minHeight = 30)
    {
        var button = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, minHeight),
        };
        button.Pressed += onPressed;
        return button;
    }

    public static Label Lbl(string text, int size = 15, Color? color = null)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        if (color.HasValue) label.AddThemeColorOverride("font_color", color.Value);
        return label;
    }

    public static Color PoolColor(Color raw)
    {
        return new Color(
            Math.Clamp(raw.R * 1.15f, 0f, 1f),
            Math.Clamp(raw.G * 1.15f, 0f, 1f),
            Math.Clamp(raw.B * 1.15f, 0f, 1f),
            raw.A);
    }
}
