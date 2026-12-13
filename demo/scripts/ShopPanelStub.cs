using Godot;

namespace DemoGame;

/// <summary>Game-side reaction to the "shop.open" event: a placeholder for a real shop UI.</summary>
public partial class ShopPanelStub : PanelContainer
{
    private Label _label = null!;

    public string ShopId { get; private set; } = "";
    public double Discount { get; private set; }

    public override void _Ready()
    {
        var box = new VBoxContainer();
        AddChild(box);
        _label = new Label();
        box.AddChild(_label);
        var close = new Button { Text = "Close shop" };
        close.Pressed += Hide;
        box.AddChild(close);
        Hide();
    }

    public void Open(string shopId, double discount)
    {
        ShopId = shopId;
        Discount = discount;
        _label.Text = $"[Shop stub] '{shopId}' is open" + (discount > 0 ? $" with {discount * 100:0}% discount" : "");
        Show();
    }
}
