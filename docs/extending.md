# Extending DialogKit

You add behavior by writing handlers and grouping them in an `IDialogExtension`. The engine, editor and MCP layer pick them up from the registry. You do not change DialogKit itself.

All examples use a fictional village game with a merchant, a guard captain and a thieves' guild faction. `IInventory` is a game interface the example extension receives in its constructor. It is not part of DialogKit.

## Handler contract

Every handler implements `IHandlerInfo`:

- `Type`: the id used in content, for example `has_item`. Use `snake_case` and keep it unique. Prefix with your game name if you ship the extension to others.
- `Description`: one sentence. The editor shows it as a tooltip and MCP returns it from `dialog_list_condition_types` and friends.
- `Schema`: a `ParamSchema` listing the parameters.

Handlers receive a `ParamBag` and a `DialogContext`. The context gives access to `PlayerId`, the current `Character`, `Graph`, `Locale` and all `DialogServices` (standing, quests, variables, visits, events, random).

Handlers should be quick and free of side effects, except effects, which exist for them. Do not throw for ordinary "no" answers. Return false.

## A condition

```csharp
using DialogKit.Core;

public sealed class HasItemCondition : IConditionHandler
{
    private readonly IInventory _inventory;
    public HasItemCondition(IInventory inventory) => _inventory = inventory;

    public string Type => "has_item";
    public string Description => "True when the player carries at least `count` of an item.";

    public ParamSchema Schema => ParamSchema.Of(
        new ParamSpec("item", ParamType.String, "Item id from the game's item database."),
        new ParamSpec("count", ParamType.Integer, "Minimum amount.", Required: false) { Default = 1.0 });

    public bool Evaluate(ParamBag p, DialogContext context) =>
        _inventory.Count(context.PlayerId, p.GetString("item")) >= p.GetInt("count", 1);
}
```

In content:

```json
{ "type": "has_item", "item": "guild_signet", "count": 1 }
```

Use it with `all`, `any` and `not` like any built-in condition.

## An effect

```csharp
using DialogKit.Core;

public sealed class GiveItemEffect : IEffectHandler
{
    private readonly IInventory _inventory;
    public GiveItemEffect(IInventory inventory) => _inventory = inventory;

    public string Type => "give_item";
    public string Description => "Adds items to the player's inventory.";

    public ParamSchema Schema => ParamSchema.Of(
        new ParamSpec("item", ParamType.String, "Item id."),
        new ParamSpec("count", ParamType.Integer, "Amount.", Required: false) { Default = 1.0 });

    public void Apply(ParamBag p, DialogContext context) =>
        _inventory.Add(context.PlayerId, p.GetString("item"), p.GetInt("count", 1));
}
```

If the effect should tell other systems something happened, publish an event instead of reaching into them:

```csharp
context.Services.Events.Publish(new DialogEvent(
    "item.given", ParamBag.Of(("item", p.GetString("item"))), context.EventContext));
```

## A custom node handler

A `CustomNode` carries a `Type` and a `ParamBag`. The handler runs it and returns the id of the next node. Returning null ends the dialog. This sample rolls a persuasion check using standing and the random source.

```csharp
using DialogKit.Core;

public sealed class PersuasionCheckNode : INodeHandler
{
    public string Type => "persuasion_check";
    public string Description => "Rolls against a difficulty. Standing adds a bonus. Continues at `success` or `failure`.";

    public ParamSchema Schema => ParamSchema.Of(
        new ParamSpec("difficulty", ParamType.Number, "Roll needed, 0 to 1."),
        new ParamSpec("success", ParamType.NodeRef, "Node when the roll succeeds."),
        new ParamSpec("failure", ParamType.NodeRef, "Node when it fails."));

    public string? Execute(CustomNode node, DialogContext context)
    {
        var p = node.Params;
        var standing = context.Character is null
            ? 0
            : context.Services.Standing.GetEffective(context.PlayerId, context.Character);
        var bonus = Math.Clamp(standing / 100.0, -0.3, 0.3);
        var roll = context.Services.Random.NextDouble() + bonus;
        return roll >= p.GetDouble("difficulty") ? p.GetStringOrNull("success") : p.GetStringOrNull("failure");
    }
}
```

Use `context.Services.Random`, not `System.Random`. A test or a replay can then supply a fixed `IRandomSource`.

A custom node that needs the player to see something should route to normal Line or Choice nodes. Custom nodes do not produce steps themselves. For a mini game or a shop screen, publish an event and continue, or end the dialog with an outcome.

In content, a node of kind `custom` names the handler type and passes `difficulty`, `success` and `failure` as its parameters. The exact JSON field names are in [data-format.md](data-format.md).

## An extension

An extension groups handlers and registers them.

```csharp
using DialogKit.Core;

public sealed class VillageExtension : IDialogExtension
{
    private readonly IInventory _inventory;
    public VillageExtension(IInventory inventory) => _inventory = inventory;

    public string Id => "village";

    public void Register(IDialogExtensionRegistry registry)
    {
        registry.AddCondition(new HasItemCondition(_inventory));
        registry.AddEffect(new GiveItemEffect(_inventory));
        registry.AddNode(new PersuasionCheckNode());

        // Event listeners see events of every session.
        registry.AddEventListener("shop.open", e =>
            Console.WriteLine($"{e.Context.PlayerId} opens the shop of {e.Context.CharacterId}"));
    }
}
```

Register extensions when you build the handler registry, before you create the engine. Where that happens depends on your setup. In plain C#, pass the extension to the registry builder in `Core/Registry`. In Godot, add it in the autoload that creates `DialogServices`, and the editor plugin discovers extensions the same way so the inspector and validator know your types. See [integration.md](integration.md).

An extension can also add MCP tools by implementing `IDialogMcpToolContributor`:

```csharp
public sealed class VillageExtension : IDialogExtension, IDialogMcpToolContributor
{
    // ... as above ...
    public IEnumerable<IDialogMcpTool> GetTools() => new IDialogMcpTool[] { new ListItemsTool(_inventory) };
}
```

`IDialogMcpTool` needs `Name` (prefix `dialog_`), `Description`, `InputSchema` (JSON Schema object), `ReadOnly` and `Invoke`. Throw `DialogException` for user errors.

## How ParamSchema drives forms and schemas

A `ParamSchema` is a list of `ParamSpec(Name, Type, Description, Required)` with an optional `Default` and, for `ParamType.Enum`, `Choices`.

- **Editor.** The inspector builds a form from the schema. `String`, `Number`, `Integer` and `Bool` become text, spin and check controls. `Enum` becomes a drop-down. The reference types (`CharacterRef`, `FactionRef`, `QuestRef`, `DialogRef`, `NodeRef`, `VariableRef`, `TierRef`) become pickers filled from content. `Any` becomes a JSON text field. Required parameters are marked, and defaults prefill new entries.
- **Validator.** `DialogValidator` checks that required parameters exist and that reference types point at real content.
- **MCP.** `dialog_list_condition_types`, `dialog_list_effect_types` and `dialog_list_node_types` return each handler's type, description and schema, so an AI client knows what it may write. Tool input schemas for editing nodes embed the same information.

Write good descriptions. They are the documentation your content authors and AI clients see.

## Testing handlers

Handlers are plain classes. Test them with in-memory services and a fixed `IRandomSource`. Check that your `Schema` matches what `Evaluate` or `Apply` reads. A mismatch is the most common bug.
