using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DialogKit.Core;

/// <summary>Result of one free-text exchange: the character's reply, the authored option it triggered (if any) and the new step.</summary>
public sealed record RoleplayTurn(string Reply, string? ChosenOptionId, DialogStep Step);

/// <summary>
/// Live improvisation on top of a session: the player types free text on a choice, an
/// <see cref="ICharacterRoleplayer"/> answers in character and may map the text onto an authored option,
/// which is then chosen through the session so its effects and events still run.
/// </summary>
public sealed class RoleplayController
{
    private readonly IDialogSession _session;
    private readonly ITranscriptWriter _transcript;
    private readonly ICharacterRoleplayer _roleplayer;

    /// <exception cref="ArgumentException">The session cannot record transcript entries (not a <see cref="ITranscriptWriter"/>).</exception>
    public RoleplayController(IDialogSession session, ICharacterRoleplayer roleplayer)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _roleplayer = roleplayer ?? throw new ArgumentNullException(nameof(roleplayer));
        _transcript = session as ITranscriptWriter ?? throw new ArgumentException("The session must implement ITranscriptWriter.", nameof(session));
    }

    /// <exception cref="InvalidOperationException">The session is not on a choice.</exception>
    public async Task<RoleplayTurn> SayAsync(string playerText, CancellationToken ct = default)
    {
        if (_session.Current is not ChoiceStep choice)
            throw new InvalidOperationException("Free text is only possible while a choice is shown.");

        var request = new RoleplayRequest(_session.Context, playerText, choice.Options);
        var reply = await _roleplayer.ReplyAsync(request, ct).ConfigureAwait(false);

        var ctx = _session.Context;
        var matched = reply.MatchedOptionId is { } id && choice.Options.Any(o => o.Id == id && o.Enabled) ? id : null;
        var step = matched is null ? choice : await _session.ChooseAsync(matched, ct).ConfigureAwait(false);

        // Only after a successful choose, so a failed choose can be retried without duplicate entries.
        _transcript.AppendTranscript(new TranscriptEntry(Speakers.Player, playerText, choice.NodeId!));
        _transcript.AppendTranscript(new TranscriptEntry(StepRenderer.Speaker(null, ctx), reply.Text, choice.NodeId!));
        return new RoleplayTurn(reply.Text, matched, step);
    }
}
