# AI support

AI is optional. A game without any AI configuration plays the authored text. AI adds two things: generated lines inside authored dialogs, and live role-play where the player types free text.

The rule behind both: the AI writes words, the content decides outcomes. The AI cannot invent quests, effects or events. It can only select outcomes the authors already wrote.

## Persona

Each `CharacterDef` has a `Persona`. All fields are free text and optional. In JSON the keys are `description`, `personality`, `speech_style`, `knowledge`, `secrets`, `goals`, `boundaries` and `example_lines`. See [data-format.md](data-format.md).

| Field | Use |
| --- | --- |
| `Description` | Who the character is: role, age, look, place in the village |
| `Personality` | Temperament and attitude |
| `SpeechStyle` | Vocabulary, rhythm, dialect, verbal habits |
| `Knowledge` | What the character knows and may talk about |
| `Secrets` | What the character hides. The prompt tells the AI never to reveal these directly |
| `Goals` | What the character wants from the player |
| `Boundaries` | What the character never says or does. Use this for lore and content limits |
| `ExampleLines` | Sample lines that show the voice |

Example for a guard captain:

```json
{
  "description": "Captain of the village guard, 50, scarred, tired.",
  "personality": "Blunt, fair, distrusts the thieves' guild.",
  "speech_style": "Short sentences. Military slang. Never uses contractions.",
  "knowledge": "Patrol routes, the missing caravan, rumors about the guild.",
  "secrets": "Takes a small weekly payment from the merchant.",
  "goals": "Wants the player to find the caravan.",
  "boundaries": "Never leaves the village in dialog. No modern words.",
  "example_lines": ["State your business.", "The road is closed. Ask me why."]
}
```

## How the prompt is built

`PersonaPromptBuilder` (an `IPersonaPromptBuilder`) turns a `PromptInput` into the system prompt. `PromptInputFactory.From(context, questIds)` fills the `PromptInput` from the live `DialogContext`, translating names through the session's `ILocalizer`. The builder writes these sections and skips empty ones:

1. `Character`: the character's name, the faction name if there is one, and the persona description.
2. `Personality`, `Speech style` (with the example lines), `Knowledge`, `Goals`, `Secrets (never reveal directly)` and `Boundaries`.
3. `Relationship to the player`: the standing tier name and the effective standing value.
4. `Quest context`: the state of every quest the current graph mentions in a condition or effect (`RelevantQuestCollector`).
5. `Language`: reply in the session locale. Known language codes get the language name, others the raw code.
6. `Output rules`: stay in character, one short spoken line, no stage directions, no markdown, never mention being an AI.
7. `Additional instructions`, when the caller passes some.

The transcript is not part of the system prompt. `DialogContext.Transcript` becomes the chat messages: the character's own lines are assistant turns, the player's lines and other speakers are user turns (other speakers are tagged with their id), and the conversation always starts with a user turn. The task goes last: for AI lines "Say your next line. Goal: {instruction}", for role-play the player's text.

You can inspect the system prompt without paying for a model call. The MCP tool `dialog_build_persona_prompt` returns it, and `PersonaPromptBuilder.BuildSystemPrompt` is a pure function over `PromptInput`.

Names in the prompt come from the authored `LocalizedText` or its translation for the session locale. The built-in standing tier names have translations in `addons/dialogkit/i18n/dialogkit.csv`. See [localization.md](localization.md).

## AI line nodes

An `AiLineNode` has:

- `Speaker`: speaker id (null means the graph's character).
- `Instruction`: what the line should do, for example "Greet the player and mention the missing caravan."
- `Fallback`: authored `LocalizedText` used when the AI is off or fails. Validation warns (`ai_line_without_fallback`) when it is empty.
- `MaxTokens`: output limit (default 200).
- `Next`: node after the line.

At runtime the session calls `ILineSynthesizer.SynthesizeAsync(node, context, ct)` on `DialogServices.Synthesizer`. `AiLineSynthesizer` builds the prompt, calls the provider, keeps the first paragraph of the answer and strips quotes around it. The session uses `Fallback` when:

- there is no synthesizer,
- the call throws, or the provider returns an empty line,
- `DialogServices.AiTimeout` (default 15 seconds) passes.

Only the cancellation of the caller's own token escapes the session. The resulting `LineStep.IsAiGenerated` tells your UI which path was taken, and `DialogRunner.LineShown` passes it as `aiGenerated`. The generated text goes into the transcript and into `DialogSnapshot.CurrentGeneratedText`, so a restored session shows the same line.

When an AI line uses its fallback, the session publishes the lifecycle event `ai.fallback` with the payload keys `node` (the AI line node id) and `reason`. The reason is `timeout`, `empty` (blank answer), or the name of the exception that stopped the call (with its message for DialogKit's own exceptions, which never contain secrets). Subscribe to it to log AI failures or to show a hint in your UI. No event is published when there is no synthesizer, since no attempt was made.

Wire it like this:

```csharp
var provider = AiProviderFactory.FromEnvironment();          // null when AI is not configured
ILineSynthesizer? synthesizer = provider is null ? null : new AiLineSynthesizer(provider, new PersonaPromptBuilder());
var services = DialogServicesFactory.CreateInMemory(load.Database, localizer, synthesizer);
```

`AiLineSynthesizerOptions` (`Model`, `Temperature`) is an optional third argument of the `AiLineSynthesizer` constructor. To change `AiTimeout`, build `DialogServices` with `services with { AiTimeout = TimeSpan.FromSeconds(30) }`.

Write the fallback so the dialog makes sense alone. Treat the AI line as a variation, not as a plot carrier.

## Live role-play

For free-text conversation, use `RoleplayController`. It wraps a session and an `ICharacterRoleplayer`:

```csharp
var roleplayer = new CharacterRoleplayer(provider, new PersonaPromptBuilder());
var talk = new RoleplayController(session, roleplayer);

// The session must be on a ChoiceStep.
RoleplayTurn turn = await talk.SayAsync("Do you know anything about the missing caravan?");
// turn.Reply: what the character says. turn.ChosenOptionId: the authored option it triggered, or null.
// turn.Step: the step to show next (the same choice when nothing matched).
```

`CharacterRoleplayer` asks the model for a JSON object with `reply` and `option`. The prompt lists the enabled options by id and text and asks for the id that best matches what the player meant, or null. The parser is forgiving: if the answer is not that JSON, the whole text becomes the reply and nothing matches.

`SayAsync` then does the following:

1. Checks the matched id against the options the session actually offers. An id the model made up, or an option that is disabled, counts as no match.
2. With a match, calls `session.ChooseAsync(id)`. The normal path runs: conditions, effects, events, quest changes.
3. Without a match, the session stays on the choice and the player can keep talking.
4. Adds the player's text and the reply to the transcript, after the choice succeeded, so a failed choice can be retried without duplicate entries.

So the AI cannot grant a reward or start a quest that the author did not attach to an option the player could pick. `SayAsync` throws `InvalidOperationException` when the session is not on a choice. `DialogRunner` has no role-play method: call `RoleplayController` from your own code and show `Reply` and `Step` yourself. `CharacterRoleplayerOptions` has `Model`, `Temperature` and `MaxTokens` (default 300).

## Providers

| Provider | Class | Configuration |
| --- | --- | --- |
| Anthropic API | `AnthropicProvider` | `ANTHROPIC_API_KEY` (required), `DIALOGKIT_ANTHROPIC_MODEL` (default `claude-sonnet-5-5`) |
| Ollama (local) | `OllamaProvider` | `DIALOGKIT_OLLAMA_URL` (default `http://localhost:11434`), `DIALOGKIT_OLLAMA_MODEL` (default `llama3.2`) |
| Offline mock | `MockAiProvider` | None. Answers with a fixed text |

`AiProviderFactory.FromEnvironment()` reads `DIALOGKIT_AI_PROVIDER` and returns the provider: `anthropic`, `ollama` or `mock` (case does not matter). It returns null, so AI lines use their fallbacks, when the variable is unset, empty, `none` or unknown, and when it is `anthropic` without an API key. The mock created this way always answers "This is a mock reply.". In tests, build a `MockAiProvider` yourself with scripted answers (`new MockAiProvider("Hello.", "Welcome back.")`) or a responder function. It records every `AiRequest`.

`AiProviderFactory.Create(getEnv, http)` does the same with an injectable environment lookup and `HttpClient`. The classes work without the factory too: `new AnthropicProvider(options)`, `new OllamaProvider(options)`.

`AiRequest.Model` overrides the provider's default model for one call. `MaxTokens` (default 300) and `Temperature` are set per request. `AnthropicProvider` sends a temperature only when the request sets one, because some models reject explicit values. Provider HTTP timeouts are 60 seconds for Anthropic and 120 seconds for Ollama. They are separate from `AiTimeout`, which is the limit a session waits for one line.

## Safety and cost

- API keys come only from environment variables. DialogKit does not write them to content, logs or MCP results, and `AnthropicOptions.ToString()` hides the key.
- Put content limits into `Persona.Boundaries`. The model can still stray, so do not rely on prompts for anything that must never happen. Keep consequences in authored options.
- AI text reaches players unreviewed. Decide whether that is acceptable for your game and rating.
- Every AI line and role-play turn costs a call. Limit `MaxTokens`, keep personas short, and use AI lines on a few key nodes. Nothing is cached: the same node can yield different text each time.
- Local models (Ollama) cost no API fees but are slower on weak hardware. Raise `AiTimeout` to match, or lines will fall back.
- Player free text goes to the provider. Tell players if you send it to a cloud service.
- The `dialog_ai_generate_line` MCP tool spends tokens in the authoring session. Without `apply_to` it only returns the text.

## Offline and tests

`MockAiProvider` needs no network. Use it in unit tests, in CI and while developing the UI. Set `DIALOGKIT_AI_PROVIDER=mock` to run a whole game with it. The text is fixed, so tests can assert on the generated line and on `IsAiGenerated`.

To test the fallback path, leave `DialogServices.Synthesizer` unset or give a synthesizer or provider that throws.
