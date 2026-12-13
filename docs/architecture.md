# Architecture

## Layers

The addon lives in `addons/dialogkit/`. Each layer may depend only on the layers to its left in this chain: `Core` <- `Serialization` / `Localization` / `Ai` <- `Mcp` <- `Godot` <- `Editor`.

| Layer | Pure C# | Contents |
| --- | --- | --- |
| `Core` | yes | Model (`DialogGraph`, nodes, `ParamBag`), runtime (`IDialogEngine`, `IDialogSession`), conditions, effects, events, standing, ports, in-memory defaults (`Core/Memory`), handler registry (`Core/Registry`), built-in handlers (`Core/Builtins`) |
| `Serialization` | yes | `DialogJsonSerializer`, `DialogDatabase`, `DialogContentLoader`, `DialogValidator` (System.Text.Json) |
| `Localization` | yes | Key scheme, CSV export, `InMemoryLocalizer` |
| `Ai` | yes | `PersonaPromptBuilder`, `AiLineSynthesizer`, `CharacterRoleplayer`, `AnthropicProvider`, `OllamaProvider`, `MockAiProvider`, `AiProviderFactory` |
| `Mcp` | yes | Tool catalog, `DialogToolService`, `IDialogWorkspace` |
| `Godot` | no | `DialogRunner` node, `GodotLocalizer`, `res://` content source, MCP bridge node |
| `Editor` | no (`#if TOOLS`) | EditorPlugin, "Dialog" main-screen tab, GraphEdit editor, inspector, validator panel, preview, undo/redo. Logic sits in the pure `GraphEditorModel` |

Pure layers have no `using Godot`. They are compiled into the xUnit tests (`tests/DialogKit.Tests`) and into the stdio MCP server (`mcp-server/DialogKit.Mcp`). `LayerGuardTests` enforces the dependency direction. `demo/` holds sample content.

## Component diagram

```mermaid
flowchart TB
    subgraph Game["Game side"]
        UI["UI scenes"]
        GQ["IQuestService adapter"]
        GS["IStandingStore adapter"]
        GV["IVariableStore adapter"]
        GE["Event subscribers"]
    end
    subgraph Editor["Editor (#if TOOLS)"]
        EP["EditorPlugin, GraphEdit, GraphEditorModel"]
    end
    subgraph GodotL["Godot adapters"]
        DR["DialogRunner node"]
        GL["GodotLocalizer"]
        MB["MCP bridge node"]
    end
    subgraph McpL["Mcp (pure)"]
        TS["DialogToolService and tool catalog"]
    end
    subgraph Side["Serialization, Localization, Ai (pure)"]
        SER["DialogJsonSerializer, DialogDatabase, DialogValidator"]
        LOC["InMemoryLocalizer, CSV export"]
        AI["PersonaPromptBuilder, AiLineSynthesizer, providers"]
    end
    subgraph Core["Core (pure)"]
        MODEL["Model: graphs, nodes, ParamBag"]
        RT["Runtime: IDialogEngine, IDialogSession"]
        PORTS["Ports: stores, services, ILocalizer, event bus, AI"]
        REG["Registry, Builtins, Memory defaults"]
    end
    UI --> DR
    DR --> RT
    EP --> TS
    EP --> DR
    MB --> TS
    TS --> SER
    TS --> AI
    SER --> MODEL
    LOC --> PORTS
    AI --> PORTS
    RT --> PORTS
    RT --> REG
    GL -.implements.-> PORTS
    GQ -.implements.-> PORTS
    GS -.implements.-> PORTS
    GV -.implements.-> PORTS
    PORTS -.events.-> GE
```

The game implements ports (dotted arrows in) and subscribes to events (dotted arrow out). It never reaches into the runtime.

## Core model

Content is immutable records. A `DialogGraph` holds nodes by id. Each node names its successor by id, so the graph can contain cycles and jumps. Editor positions live in `DialogGraph.Layout`, apart from the nodes, so moving a node never changes logic.

```mermaid
classDiagram
    class DialogGraph {
        +string Id
        +string EntryNodeId
        +string CharacterId
        +ParamBag LocalVariables
        +FindNode(id) DialogNode
    }
    class DialogNode {
        <<abstract>>
        +string Id
        +string Kind
        +string Comment
    }
    class LineNode
    class ChoiceNode
    class BranchNode
    class ActionNode
    class JumpNode
    class AiLineNode
    class EndNode
    class CustomNode
    class DialogOption {
        +string Id
        +OptionVisibility Visibility
        +bool OnceOnly
        +string Target
    }
    class BranchRoute
    class ConditionExpr {
        <<abstract>>
    }
    class AllCondition
    class AnyCondition
    class NotCondition
    class LeafCondition
    class EffectDef
    class EventDef
    class LocalizedText
    class CharacterDef
    class FactionDef
    class Persona
    class ParamBag
    DialogGraph "1" *-- "many" DialogNode
    DialogNode <|-- LineNode
    DialogNode <|-- ChoiceNode
    DialogNode <|-- BranchNode
    DialogNode <|-- ActionNode
    DialogNode <|-- JumpNode
    DialogNode <|-- AiLineNode
    DialogNode <|-- EndNode
    DialogNode <|-- CustomNode
    ChoiceNode "1" *-- "many" DialogOption
    BranchNode "1" *-- "many" BranchRoute
    BranchRoute --> ConditionExpr
    DialogOption --> ConditionExpr
    DialogOption --> EffectDef
    DialogOption --> EventDef
    ActionNode --> EffectDef
    ActionNode --> EventDef
    ConditionExpr <|-- AllCondition
    ConditionExpr <|-- AnyCondition
    ConditionExpr <|-- NotCondition
    ConditionExpr <|-- LeafCondition
    LineNode --> LocalizedText
    DialogOption --> LocalizedText
    LeafCondition --> ParamBag
    EffectDef --> ParamBag
    CustomNode --> ParamBag
    CharacterDef --> Persona
    CharacterDef --> FactionDef : FactionId
    CharacterDef --> LocalizedText
    DialogGraph ..> CharacterDef : CharacterId
```

`ConditionExpr` is a boolean tree: `AllCondition`, `AnyCondition`, `NotCondition` and `LeafCondition`. A leaf names a registered condition handler by `Type` and carries a `ParamBag`. `ParamBag` is an immutable map that allows only null, string, double, bool, lists and nested maps. Integers become doubles, so values compare the same after a JSON round trip.

A character may have no faction (`CharacterDef.FactionId` is null). Anything the toolkit does not interpret, such as a portrait path, goes into `Attributes`.

## Ports and extension points

```mermaid
classDiagram
    class IDialogEngine {
        <<interface>>
        +CreateSession()
        +CreateSessionForCharacter()
        +Restore(snapshot)
    }
    class IDialogSession {
        <<interface>>
        +StartAsync()
        +AdvanceAsync()
        +ChooseAsync(optionId)
        +Snapshot()
    }
    class DialogServices {
        <<record>>
    }
    class IConditionEvaluator {
        <<interface>>
    }
    class IEffectRunner {
        <<interface>>
    }
    class IHandlerRegistry {
        <<interface>>
    }
    class IDialogExtensionRegistry {
        <<interface>>
    }
    class IDialogExtension {
        <<interface>>
        +Register(registry)
    }
    class IHandlerInfo {
        <<interface>>
        +Type
        +Schema
    }
    class IConditionHandler {
        <<interface>>
        +Evaluate()
    }
    class IEffectHandler {
        <<interface>>
        +Apply()
    }
    class INodeHandler {
        <<interface>>
        +Execute()
    }
    class IStandingService {
        <<interface>>
    }
    class IStandingStore {
        <<interface>>
    }
    class IStandingPolicy {
        <<interface>>
    }
    class IQuestService {
        <<interface>>
    }
    class IVariableStore {
        <<interface>>
    }
    class IVisitHistory {
        <<interface>>
    }
    class ILocalizer {
        <<interface>>
    }
    class IDialogEventBus {
        <<interface>>
    }
    class ILineSynthesizer {
        <<interface>>
    }
    class IDialogAiProvider {
        <<interface>>
    }
    class ICharacterRoleplayer {
        <<interface>>
    }
    IDialogEngine --> IDialogSession : creates
    IDialogEngine --> DialogServices
    DialogServices --> IHandlerRegistry
    DialogServices --> IStandingService
    DialogServices --> IQuestService
    DialogServices --> IVariableStore
    DialogServices --> IVisitHistory
    DialogServices --> ILocalizer
    DialogServices --> IDialogEventBus
    DialogServices --> ILineSynthesizer
    IStandingService --> IStandingStore
    IStandingService --> IStandingPolicy
    IDialogExtension --> IDialogExtensionRegistry : registers into
    IHandlerInfo <|-- IConditionHandler
    IHandlerInfo <|-- IEffectHandler
    IHandlerInfo <|-- INodeHandler
    IHandlerRegistry o-- IConditionHandler
    IHandlerRegistry o-- IEffectHandler
    IHandlerRegistry o-- INodeHandler
    IConditionEvaluator --> IHandlerRegistry
    IEffectRunner --> IHandlerRegistry
    ILineSynthesizer --> IDialogAiProvider
    ICharacterRoleplayer --> IDialogAiProvider
```

`DialogServices` is the single bundle of dependencies. A game builds it once and shares it between sessions. `IDialogContentProvider` (not drawn) supplies characters, factions and graphs.

Ports the game normally implements: `IQuestService`, `IStandingStore`, `IVariableStore`, `IVisitHistory`. The in-memory defaults are enough for tests and prototypes.

## How a session runs

A session runs nodes until it reaches a Line, a Choice or an End. These produce a `LineStep`, `ChoiceStep` or `EndStep`. The UI renders the step and calls `AdvanceAsync` or `ChooseAsync`.

| Node | Behavior |
| --- | --- |
| Line | Shows text, continues to `Next` on `AdvanceAsync`. |
| Choice | Presents options. Options whose condition fails are hidden or shown disabled (`OptionVisibility`). Once-only options that were chosen before are dropped. |
| Branch | Picks the first route whose condition holds, else `DefaultTarget`. No UI. |
| Action | Applies effects, publishes events, continues to `Next`. |
| Jump | Continues in another graph and/or node. |
| AiLine | Asks `ILineSynthesizer` with a timeout (`DialogServices.AiTimeout`). Uses the authored fallback on any failure. |
| End | Ends with an optional outcome id and events. |
| Custom | Runs the `INodeHandler` registered for `CustomNode.Type`, which returns the next node id. |

Lifecycle events: `dialog.started`, `node.entered`, `line.shown`, `option.chosen`, `dialog.ended`, and `ai.fallback` (payload `node`, `reason`) when an AI line used its authored text after a failure or timeout. Exceptions thrown by event listeners never affect the session; they go to `DialogServices.OnListenerError` (default: `Trace.TraceError`).

### Player chooses an option

```mermaid
sequenceDiagram
    actor P as Player
    participant UI as Game UI
    participant R as DialogRunner
    participant S as IDialogSession
    participant C as IConditionEvaluator
    participant E as IEffectRunner
    participant Q as IQuestService
    participant ST as IStandingService
    participant B as IDialogEventBus
    participant G as Game systems
    P->>UI: picks option
    UI->>R: Choose(optionId)
    R->>S: ChooseAsync(optionId)
    S->>C: Evaluate(option.Condition)
    C-->>S: true
    S->>S: record in IVisitHistory
    S->>E: Apply(option.Effects)
    E->>ST: ChangePersonal / ChangeFaction
    E->>Q: Start / Advance / Complete
    S->>B: Publish(option events)
    S->>B: Publish(option.chosen)
    B-->>G: handlers run (shop opens, reward given)
    S->>S: run target node until Line, Choice or End
    S-->>R: next DialogStep
    R-->>UI: signal LineShown, ChoicesPresented or DialogEnded
```

The session rejects an option id that is unknown, disabled or already used up. The effect runner throws `UnknownHandlerException` for an effect type nobody registered. The validator catches this before play.

### AI line with fallback

```mermaid
sequenceDiagram
    participant S as IDialogSession
    participant Y as ILineSynthesizer
    participant PB as PersonaPromptBuilder
    participant A as IDialogAiProvider
    S->>S: enter AiLineNode
    alt no synthesizer configured
        S->>S: use node.Fallback
    else synthesizer present
        S->>Y: SynthesizeAsync(node, context, ct with AiTimeout)
        Y->>PB: build system prompt (persona, standing, transcript)
        Y->>A: CompleteAsync(request)
        alt reply in time
            A-->>Y: AiResponse
            Y-->>S: generated text
            S->>S: LineStep(IsAiGenerated = true)
        else timeout or exception
            A--xY: error or cancelled
            Y--xS: failure
            S->>S: use node.Fallback
            S->>S: LineStep(IsAiGenerated = false)
        end
    end
```

A dialog never blocks on an AI backend that is down or slow. See [ai.md](ai.md).

## Standing

Standing has two values per player. Personal standing is player to character. Faction standing is player to faction. Both are unbounded doubles in `IStandingStore`.

`IStandingPolicy` turns them into the effective value that conditions check. The default `WeightedStandingPolicy` is `1.0 * personal + 0.5 * faction`. A character without a faction uses personal standing only. Tiers (hostile, unfriendly, neutral, friendly, honored, exalted) are bands of this value, each a `StandingTier` with a minimum.

`IStandingService.ChangeFaction` can spill over. A change of `delta` with a faction changes every related faction by `delta * relation weight`. Weights come from `FactionDef.Relations` and range from -1 (rival) to 1 (ally). In the example village, helping the town guard might raise the merchants' guild a little and lower the thieves' guild.

## Quests

The toolkit never owns quest data. `IQuestService` is a bridge to the game's quest system. Conditions `quest_state` and `quest_objective` read through it. Effects `quest_start`, `quest_advance`, `quest_complete` and `quest_fail` write through it.

## Extensions

`IDialogExtension.Register(IDialogExtensionRegistry)` adds condition, effect and node handlers and event listeners. Each handler declares a `ParamSchema`, which the editor and the MCP layer use to build forms and JSON schemas. An extension may also implement `IDialogMcpToolContributor` to add MCP tools. See [extending.md](extending.md).

Built-in conditions: `standing`, `standing_tier`, `faction_member`, `quest_state`, `quest_objective`, `var`, `flag`, `visited`, `option_chosen`, `random`. Built-in effects: `change_standing`, `set_var`, `quest_start`, `quest_advance`, `quest_complete`, `quest_fail`, `emit_event`.

## SOLID

| Principle | Where it shows |
| --- | --- |
| Single responsibility | `IConditionEvaluator` evaluates, `IEffectRunner` applies, `IStandingPolicy` combines values, `IStandingStore` stores. `GraphEditorModel` holds editor logic and the GraphEdit controls only draw. |
| Open/closed | New conditions, effects and node kinds arrive as `IConditionHandler`, `IEffectHandler` and `INodeHandler` through `IDialogExtension`. The engine is not edited. `CustomNode` is the escape hatch in the model. |
| Liskov | Any `IDialogAiProvider` (`AnthropicProvider`, `OllamaProvider`, `MockAiProvider`) can stand in for another. Any `IStandingStore` (in-memory or game-backed) behaves the same for the service. |
| Interface segregation | Small ports: `IQuestService` knows only quests, `IVisitHistory` only visits, `IDialogEventBus` only publish and subscribe. `IHandlerRegistry` (read) is split from `IDialogExtensionRegistry` (write). |
| Dependency inversion | The runtime depends on ports in `Core/Ports.cs`. The game and the in-memory defaults implement them. `DialogServices` is the composition point. |

Other patterns used: strategy (`IStandingPolicy`), observer (`IDialogEventBus`), factory (`IDialogEngine`, `AiProviderFactory`), composite (`ConditionExpr`).

## Threading

A session is single-threaded. Call its methods from one thread, in Godot the main thread. `IDialogSession` is not thread-safe.

`StartAsync`, `AdvanceAsync` and `ChooseAsync` are async because AI calls can take seconds. Only `AiLine` nodes and live role-play await the network. Everything else completes synchronously. AI providers accept a `CancellationToken`, and the session cancels the call when `AiTimeout` elapses. In Godot, await the session calls from a signal handler and continue on the main thread.

Shared services (`DialogServices`) are shared by reference. The in-memory stores are not synchronized, so in a multi-threaded host guard them yourself or keep everything on one thread.
