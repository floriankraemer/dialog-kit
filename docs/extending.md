# Extending DialogKit

You add behavior by writing handlers and grouping them in an `IDialogExtension`. The engine, the validator and the MCP tools read them from the registry you build. You do not change DialogKit itself. The editor plugin does not load extensions yet; see below.

All examples use a fictional village game with a merchant, a guard captain and a thieves' guild faction. `IInventory` is a game interface the example extension receives in its constructor. It is not part of DialogKit.

## Handler contract

Every handler implements `IHandlerInfo`:

- `Type`: the id used in content, for example `has_item`. Use `snake_case` and keep it unique. Prefix with your game name if you ship the extension to others.
- `Description`: one sentence. The editor shows it as a note under the handler form, and MCP returns it from `dialog_list_condition_types` and friends.
- `Schema`: a `ParamSchema` listing the parameters.

Handlers receive a `ParamBag` and a `DialogContext`. The context gives access to `SessionId`, `PlayerId`, the current `Character`, `Graph`, `NodeId`, `Locale`, the `Transcript` so far and all `DialogServices` (`Standing`, `Quests`, `Variables`, `Visits`, `Events`, `Random`, `Localizer`, `Content`).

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

Register extensions on a `DialogExtensionRegistry` before you create the engine. Start from `CreateWithBuiltins()`, which already holds the built-in handlers, and add yours with `Use`. Each extension id may be registered once, and each handler type once per kind (condition, effect, node), or `Use` throws a `DialogException`.

```csharp
var registry = DialogExtensionRegistry.CreateWithBuiltins()
    .Use(new VillageExtension(inventory));

var services = DialogServicesFactory.CreateInMemory(load.Database, localizer, synthesizer, registry);
using var engine = new DialogEngine(services);   // subscribes the extension's event listeners to services.Events
```

If you build `DialogServices` yourself, set its `Registry` property to the same object. The engine subscribes the registry's event listeners in its constructor and removes them in `Dispose`.

Use the same registry wherever you validate content, so your handler types are known:

```csharp
var issues = new DialogValidator().ValidateAll(load.Database, registry);
```

The Godot editor plugin does not load extensions yet. `DialogKitPlugin` creates its registry with `DialogExtensionRegistry.CreateWithBuiltins()` and nothing else, and the stdio MCP server (`LocalBackend`) does the same. In the editor, content that uses a custom condition, effect or node type is reported as `unknown_condition`, `unknown_effect` or `unknown_node_handler`, and the inspector has no schema for it. The runtime is not affected: the game's own registry knows the types. Validate your content in a test or in the game with your own registry, as shown above. The runtime bridge `DialogMcpRuntimeBridge` takes the registry of the engine you give it, so it does know your handlers.

An extension can also contribute MCP tools by implementing `IDialogMcpToolContributor` next to `IDialogExtension`:

```csharp
public sealed class VillageExtension : IDialogExtension, IDialogMcpToolContributor
{
    // ... as above ...
    public IEnumerable<IDialogMcpTool> GetTools() => new IDialogMcpTool[] { new ListItemsTool(_inventory) };
}
```

Nothing discovers contributors automatically. You pass them to a `DialogToolHost` you create yourself: `new DialogToolHost(context, extraTools, contributors)`. The host throws a `DialogException` when two tools have the same name. The editor plugin and the stdio server build their own hosts without contributors, so such tools are only reachable through a host you run in your game or tools. See [mcp.md](mcp.md).

`IDialogMcpTool` needs `Name` (prefix `dialog_`), `Description`, `InputSchema` (a JSON Schema object as `JsonObject`), `ReadOnly` and `Invoke(JsonObject arguments, DialogToolContext context)`. Throw `DialogException` for user errors.

## How ParamSchema drives forms and schemas

A `ParamSchema` is a list of `ParamSpec(Name, Type, Description, Required)` with an optional `Default` and, for `ParamType.Enum`, `Choices`.

- **Editor.** The inspector builds a form from the schema (`ParamFormBuilder` decides the fields, `ParamForm` draws them). `Bool` becomes a check box and `Enum` a drop-down. `CharacterRef`, `FactionRef`, `DialogRef`, `NodeRef` and `TierRef` become pickers filled from the content (a text field when the list is empty). Every other type (`String`, `Number`, `Integer`, `QuestRef`, `VariableRef`, `Any`) is a text field; the text is parsed by type, and `Any` is read as JSON. Required parameters are marked, and defaults prefill new entries.
- **Validator.** `DialogValidator` reports `missing_param` for a required parameter that is absent, and `unknown_condition`, `unknown_effect` or `unknown_node_handler` for types that nobody registered. It does not check that reference values point at real content.
- **MCP.** `dialog_list_condition_types`, `dialog_list_effect_types` and `dialog_list_node_types` return each handler's type, description and schema, so an AI client knows what it may write.

Write good descriptions. They are the documentation your content authors and AI clients see.

## Testing handlers

Handlers are plain classes. Test them with in-memory services and a fixed `IRandomSource`. Check that your `Schema` matches what `Evaluate` or `Apply` reads. A mismatch is the most common bug.
