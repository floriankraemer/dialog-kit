using Godot;

namespace DemoGame;

/// <summary>Game-side reaction to the "quest.reward" event: a short-lived banner.</summary>
public partial class RewardToast : Label
{
    public override void _Ready()
    {
        Visible = false;
        HorizontalAlignment = HorizontalAlignment.Center;
        AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.4f));
    }

    public void ShowReward(double gold, string item)
    {
        Text = $"Reward: {gold:0} gold" + (item.Length > 0 ? $" and {item}" : "");
        Visible = true;
        var tween = CreateTween();
        tween.TweenInterval(3.0);
        tween.TweenCallback(Callable.From(() => Visible = false));
    }
}
