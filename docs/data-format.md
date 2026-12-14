# Data format

DialogKit content is plain JSON, one file per character, faction or dialog graph. The files are written for version
control: keys are snake_case, output is indented, key order is fixed, and optional fields that hold their default
are left out. Reading a file and writing it again gives identical text.

The code lives in `addons/dialogkit/Serialization` (`DialogJsonSerializer`, `DialogContentLoader`, `DialogValidator`).

## Files

| Kind      | File name                 | Contains        |
|-----------|---------------------------|-----------------|
| Character | `{id}.character.json`     | `CharacterDef`  |
| Faction   | `{id}.faction.json`       | `FactionDef`    |
| Dialog    | `{id}.dialog.json`        | `DialogGraph`   |

`FileSystemContentSource(root)` reads every file with one of these suffixes below `root`, recursively. Sub folders are
free for organisation; ids must be unique per kind across all folders. `ContentFileNames.For(kind, id)` builds the file name.

Every file starts with `"format": 1`. A file with a higher format number is rejected with a `DialogFormatException`.
A missing `format` is read as the current format.

## Errors

Malformed or incomplete files throw `DialogFormatException`. Its `Path` property holds the JSON path of the bad value,
for example `nodes[3].options[1].if`; the message starts with the same path. The root is `$`. The loader turns these
exceptions into `parse_error` issues and keeps loading the other files.

## Common building blocks

### Localized text

```json
{ "key": "merchant.greet", "text": "Welcome!" }
```

`key` is the localization key, `text` the authored fallback (the source language). Both are optional when reading. Text may contain `{name}` placeholders (`{character}`, `{player}`, dialog variables, game-provided values); see [localization](localization.md#placeholders).
Reading also accepts a plain string, which is read as key `""` and that string as fallback. Writing always uses
the object form.

### Parameter objects

`params`, `payload`, `variables` and `attributes` are free JSON objects (a `ParamBag`). Values may be strings,
booleans, `null`, numbers, nested objects and arrays. All numbers are read as doubles, so `3` and `3.0` are the same value.

### Conditions

A condition is one of:

```json
{ "all": [ <condition>, ... ] }
{ "any": [ <condition>, ... ] }
{ "not": <condition> }
{ "type": "quest_state", "params": { "quest": "lost_caravan", "state": "active" } }
```

Exactly one of `all`, `any`, `not` or `type` selects the form. A leaf `type` is the id of a registered condition handler;
`params` is omitted when empty.

### Effects and events

```json
{ "type": "set_flag", "params": { "name": "met_merchant" } }
{ "name": "shop.open", "payload": { "shop": "main" } }
```

An effect `type` is the id of a registered effect handler. An event `name` is free text; other systems subscribe to it.

## Dialog graph

| Key         | Type    | Notes |
|-------------|---------|-------|
| `format`    | integer | Always first. |
| `id`        | string  | Required. |
| `character` | string  | Default speaker. Omitted when null. |
| `entry`     | string  | Required. Id of the first node. |
| `nodes`     | array   | Node objects, in authoring order. |
| `variables` | object  | Initial dialog-scoped variables. Omitted when empty. |
| `layout`    | object  | `{ "nodeId": [x, y] }` editor positions, sorted by id. Omitted when empty. |

### Nodes

Every node has `id` and `type`, plus `comment` (author note, omitted when empty). `type` is one of the values below;
an unknown type is an error. All `next`, `to` and `default` values are node ids in the same graph; they are omitted when null.

| `type`    | Fields |
|-----------|--------|
| `line`    | `speaker` (character id, `player` or `narrator`; omitted = graph character), `text`, `voice` (optional audio path), `next` |
| `choice`  | `prompt` (optional text), `prompt_voice` (optional audio path), `options` (array of options) |
| `branch`  | `routes`: array of `{ "if": <condition>, "to": id }`, evaluated in order; `default`: id used when no route matches |
| `action`  | `effects`, `events`, `next` |
| `jump`    | `graph` (omitted = this graph), `node` (omitted = entry node of the target graph) |
| `ai_line` | `speaker`, `instruction`, `fallback` (text), `voice` (optional audio path of the fallback), `max_tokens` (omitted when 200), `next` |
| `end`     | `outcome` (free string), `events` |
| `custom`  | `handler` (id of a registered node handler), `params`, `next` |

`effects` and `events` are omitted when empty. A `choice` always writes `options`.

### Options

| Key               | Notes |
|-------------------|-------|
| `id`              | Required. Unique within the graph; once-only history and AI option matching use it. |
| `text`            | Text shown to the player. |
| `voice`           | Optional audio path of the option text. Omitted when null. |
| `if`              | Condition. Omitted = always available. |
| `visibility`      | `"hide"` (default, omitted) or `"show_disabled"`. Decides what happens when `if` fails. |
| `disabled_reason` | Text shown for a disabled option. |
| `effects`         | Applied when chosen. |
| `events`          | Published when chosen. |
| `to`              | Next node. Omitted ends the dialog. |
| `once`            | `true` hides the option after the player chose it once. Omitted when false. |

### Voice-over

`voice` (line, `ai_line`, option) and `prompt_voice` (choice) are optional explicit audio paths for the text next to them; they may contain `{locale}`. They are omitted when null. Without them the audio file is found by convention from the text's localization key: `res://voice/{locale}/{key}` plus `.ogg`, `.wav` or `.mp3`. The pattern can use `{locale}`, `{key}`, `{speaker}`, `{graph}`, `{node}` and `{option}` and is set on the `ConventionVoiceResolver` that the game puts into `DialogServices.Voice`. Locales are tried as `de_AT`, `de`, then the fallback locale. Steps carry the result as `VoicePath`, `PromptVoicePath` and `PresentedOption.VoicePath` (null when there is no resolver or file). An `ai_line` is only voiced while its authored fallback is shown, never for generated text. Texts without a key can only be voiced through an explicit path.

## Character

| Key              | Notes |
|------------------|-------|
| `id`             | Required. |
| `name`           | Localized text. |
| `faction`        | Faction id. Omitted when unaffiliated. |
| `tags`           | Array of strings. |
| `default_dialog` | Graph id started when the player talks to the character. |
| `persona`        | Object briefing the AI. All keys optional: `description`, `personality`, `speech_style`, `knowledge`, `secrets`, `goals`, `boundaries`, `example_lines` (array of strings). |
| `attributes`     | Game-specific data the toolkit does not interpret. |

## Faction

| Key          | Notes |
|--------------|-------|
| `id`         | Required. |
| `name`       | Localized text. |
| `relations`  | `{ "otherFactionId": weight }` with weights in [-1, 1]; allies positive, rivals negative. Sorted by id. |
| `attributes` | Game-specific data. |

## Example

`guild.faction.json`:

```json
{
  "format": 1,
  "id": "guild",
  "name": { "key": "guild.name", "text": "Merchant Guild" },
  "relations": { "crown": 0.25, "thieves": -0.5 },
  "attributes": { "color": "gold" }
}
```

`merchant.character.json`:

```json
{
  "format": 1,
  "id": "merchant",
  "name": { "key": "merchant.name", "text": "Mira" },
  "faction": "guild",
  "tags": [ "trader", "human" ],
  "default_dialog": "merchant_intro",
  "persona": {
    "description": "A travelling trader who sells tools and maps.",
    "personality": "Shrewd, friendly, never in a hurry.",
    "speech_style": "Short sentences, trade slang.",
    "knowledge": "Knows the roads and prices in every town.",
    "secrets": "Smuggles goods past the toll gates.",
    "goals": "Sell stock and keep customers coming back.",
    "boundaries": "Never talks about politics.",
    "example_lines": [ "Fresh stock, just in!", "Mind the price, friend." ]
  },
  "attributes": { "portrait": "res://art/mira.png" }
}
```

`merchant_intro.dialog.json`:

```json
{
  "format": 1,
  "id": "merchant_intro",
  "character": "merchant",
  "entry": "greet",
  "nodes": [
    {
      "id": "greet",
      "type": "line",
      "text": { "key": "merchant_intro.greet", "text": "Welcome, traveller!" },
      "next": "ask"
    },
    {
      "id": "ask",
      "type": "choice",
      "prompt": { "key": "merchant_intro.ask", "text": "What can I do for you?" },
      "options": [
        {
          "id": "buy",
          "text": { "key": "merchant_intro.buy", "text": "Show me your wares." },
          "events": [ { "name": "shop.open", "payload": { "shop": "main" } } ],
          "to": "farewell"
        },
        {
          "id": "caravan",
          "text": { "key": "merchant_intro.caravan", "text": "Have you seen the missing caravan?" },
          "if": { "all": [ { "type": "quest_state", "params": { "quest": "lost_caravan", "state": "active" } } ] },
          "visibility": "show_disabled",
          "disabled_reason": { "key": "merchant_intro.caravan_off", "text": "I have no reason to ask." },
          "effects": [ { "type": "set_flag", "params": { "name": "asked_about_caravan" } } ],
          "to": "caravan_answer",
          "once": true
        },
        {
          "id": "leave",
          "text": { "key": "merchant_intro.leave", "text": "Goodbye." }
        }
      ]
    },
    {
      "id": "caravan_answer",
      "type": "ai_line",
      "instruction": "Say you saw wagon tracks near the north bridge, and ask for payment in information.",
      "fallback": { "key": "merchant_intro.caravan_answer", "text": "Wagon tracks at the north bridge. That is all I know." },
      "max_tokens": 120,
      "next": "farewell"
    },
    {
      "id": "farewell",
      "type": "end",
      "outcome": "finished"
    }
  ],
  "variables": { "asked": false },
  "layout": { "ask": [ 300, 0 ], "greet": [ 0, 0 ] }
}
```

The files written by the serializer use the same content with its own indentation; the example above is shortened for readability
(arrays and small objects on one line).

## Validator issue codes

`DialogValidator.ValidateAll` checks every graph, character and faction; `ValidateGraph` checks one graph.
Each issue has a severity, a stable code and a message, plus the ids that locate it (`GraphId`, `NodeId`, `OptionId`, `CharacterId`, `FactionId`).
The loader adds `parse_error` (also used for files larger than 4 MiB), `duplicate_id` and `id_mismatch`.

| Code                       | Severity | Meaning |
|----------------------------|----------|---------|
| `parse_error`              | Error    | A content file is malformed, incomplete or from a newer format. The message starts with the file path and JSON path. |
| `duplicate_id`             | Error    | A second file defines an id that already exists for its kind. The first file is kept. |
| `id_mismatch`              | Error    | The id in a file name (`{id}.dialog.json`) differs from the `id` inside the JSON. The file is skipped. |
| `missing_entry`            | Error    | The entry node does not exist in the graph. |
| `duplicate_node_id`        | Error    | Two nodes share an id. |
| `dangling_target`          | Error    | A `next`, `to`, route target or `default` names a node that does not exist. |
| `unreachable_node`         | Warning  | No path from the entry node leads here. Paths follow `next`, option targets, branch routes and `default`, and jumps inside the same graph. A jump into another graph does not make that graph's nodes reachable. |
| `implicit_end`             | Info     | A `line`, `action`, `ai_line` or `custom` node has no `next`, so the dialog ends there. |
| `empty_choice`             | Error    | A choice node has no options. |
| `duplicate_option_id`      | Error    | An option id is used twice in the same graph. |
| `unknown_condition`        | Error    | A condition `type` is not registered. |
| `unknown_effect`           | Error    | An effect `type` is not registered. |
| `unknown_node_handler`     | Error    | A custom node `handler` is not registered. |
| `missing_param`            | Error    | A required parameter of a condition, effect or custom node is absent. |
| `unknown_character`        | Error    | The graph `character` or a line/AI line `speaker` does not exist. `player` and `narrator` are always valid. |
| `unknown_faction`          | Error    | A character's `faction`, or a faction `relations` key, names a faction that does not exist. |
| `missing_default_dialog`   | Error    | A character's `default_dialog` names a graph that does not exist. |
| `jump_target_missing`      | Error    | A jump names a graph or node that does not exist. |
| `ai_line_without_fallback` | Warning  | An `ai_line` has no authored fallback text. |
| `missing_key`              | Info     | A text has a fallback but an empty localization key. |
| `missing_translation`      | Warning  | A text key has no translation for one of `ValidationOptions.Locales`. Only reported when `ValidationOptions` has a `Localizer` and at least one locale. |
