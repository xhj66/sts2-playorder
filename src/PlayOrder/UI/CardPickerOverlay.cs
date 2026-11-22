using Godot;
using MegaCrit.Sts2.Core.Models;
using PlayOrder.Core;

namespace PlayOrder.UI;

/// <summary>Searchable all-card picker (includes status/curse cards such as Wither).</summary>
public sealed class CardPickerOverlay : Control
{
    private readonly Action<string> _onPick;
    private readonly ItemList _list = new();
    private readonly LineEdit _search = new();
    private readonly List<CardModel> _cards = new();

    public CardPickerOverlay(Action<string> onPick)
    {
        _onPick = onPick;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        var bg = new ColorRect { Color = new Color(0, 0, 0, 0.7f) };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var frame = new PanelContainer { CustomMinimumSize = new Vector2(720, 640) };
        frame.AddThemeStyleboxOverride("panel", Ui.Box(new Color(0.07f, 0.08f, 0.10f, 0.98f), 8, 1, new Color(0.35f, 0.4f, 0.5f, 0.7f)));
        center.AddChild(frame);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 6);
        frame.AddChild(box);
        box.AddChild(Ui.Lbl("选择卡牌（含状态/诅咒）", 18));
        _search.PlaceholderText = "搜索卡名 / id";
        _search.TextChanged += _ => Refresh();
        box.AddChild(_search);
        _list.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _list.CustomMinimumSize = new Vector2(0, 520);
        _list.ItemActivated += index =>
        {
            if (index < 0 || index >= _cards.Count) return;
            _onPick(_cards[(int)index].Id.Entry);
            QueueFree();
        };
        box.AddChild(_list);
        var row = new HBoxContainer();
        row.AddChild(Ui.Btn("取消", QueueFree));
        box.AddChild(row);

        Refresh();
    }

    private void Refresh()
    {
        _list.Clear();
        _cards.Clear();
        IEnumerable<CardModel> all;
        try
        {
            all = ModelDb.AllCards;
        }
        catch
        {
            return;
        }

        var query = _search.Text.Trim();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in all)
        {
            var id = card.Id.Entry;
            if (!seen.Add(id)) continue;
            if (query.Length > 0 && !card.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !id.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            _cards.Add(card);
            var index = _list.AddItem($"{card.Title}  ·  {id}  ·  {card.Type}");
            _list.SetItemCustomFgColor(index, Ui.PoolColor(SafeColor(card)));
        }
    }

    private static Color SafeColor(CardModel card)
    {
        try { return card.Pool.DeckEntryCardColor; }
        catch { return new Color(0.85f, 0.85f, 0.9f); }
    }
}
