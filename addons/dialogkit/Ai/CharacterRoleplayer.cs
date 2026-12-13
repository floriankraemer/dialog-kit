using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DialogKit.Core;

namespace DialogKit.Ai;

public sealed class CharacterRoleplayerOptions
{
    public string? Model { get; init; }
    public double? Temperature { get; init; }
    public int MaxTokens { get; init; } = 300;
}

/// <summary>
/// Live role-play: answers free player text in character and maps it onto one of the authored options.
/// The model is asked for JSON; parsing is forgiving and an unknown option id never leaks out.
/// </summary>
public sealed class CharacterRoleplayer : ICharacterRoleplayer
{
    private readonly IDialogAiProvider _provider;
    private readonly IPersonaPromptBuilder _prompts;
    private readonly CharacterRoleplayerOptions _options;

    public CharacterRoleplayer(IDialogAiProvider provider, IPersonaPromptBuilder prompts, CharacterRoleplayerOptions? options = null)
    {
        _provider = provider;
        _prompts = prompts;
        _options = options ?? new CharacterRoleplayerOptions();
    }

    public async Task<RoleplayReply> ReplyAsync(RoleplayRequest request, CancellationToken ct = default)
    {
        var ctx = request.Context;
        var enabled = request.AvailableOptions.Where(o => o.Enabled).ToList();
        var input = PromptInputFactory.From(ctx, RelevantQuestCollector.Collect(ctx.Graph));
        var system = _prompts.BuildSystemPrompt(input) + "\n\n" + ResponseFormat(enabled);

        var ai = new AiRequest(system, TranscriptMessages.Build(ctx, request.PlayerText))
        {
            MaxTokens = _options.MaxTokens,
            Temperature = _options.Temperature,
            Model = _options.Model,
        };
        var response = await _provider.CompleteAsync(ai, ct).ConfigureAwait(false);
        var reply = Parse(response.Text, enabled.Select(o => o.Id).ToHashSet(StringComparer.Ordinal));
        if (string.IsNullOrWhiteSpace(reply.Text)) throw new DialogAiException("The AI returned an empty reply.");
        return reply;
    }

    private static string ResponseFormat(IReadOnlyList<PresentedOption> enabled)
    {
        var sb = new StringBuilder("# Response format\n");
        sb.Append("Answer with a single JSON object and nothing else: {\"reply\":\"<your spoken line>\",\"option\":\"<option id or null>\"}\n");
        if (enabled.Count == 0)
        {
            sb.Append("There are no options; \"option\" must be null.");
            return sb.ToString();
        }
        sb.Append("\"option\" is the id of the option below that best matches what the player meant, or null if none fits.\nOptions:");
        foreach (var o in enabled) sb.Append("\n- ").Append(o.Id).Append(": ").Append(o.Text);
        return sb.ToString();
    }

    internal static RoleplayReply Parse(string? raw, ISet<string> validOptions)
    {
        var text = (raw ?? "").Trim();
        var json = ExtractJson(text);
        if (json != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty("reply", out var replyEl) && replyEl.ValueKind == JsonValueKind.String)
                {
                    string? option = null;
                    if (doc.RootElement.TryGetProperty("option", out var optEl) && optEl.ValueKind == JsonValueKind.String)
                    {
                        var id = optEl.GetString();
                        if (id != null && validOptions.Contains(id)) option = id;
                    }
                    return new RoleplayReply((replyEl.GetString() ?? "").Trim(), option);
                }
            }
            catch (JsonException) { /* fall through: treat everything as the reply */ }
        }
        return new RoleplayReply(text, null);
    }

    private static string? ExtractJson(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        return start >= 0 && end > start ? text[start..(end + 1)] : null;
    }
}
